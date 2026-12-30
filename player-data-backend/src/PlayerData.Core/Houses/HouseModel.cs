using System.IO.Compression;
using System.Text.Json;
using fNbt;

namespace PlayerData.Core;

public readonly record struct BlockPos(int X, int Y, int Z)
{
    public static BlockPos operator +(BlockPos a, BlockPos b) => new(checked(a.X + b.X), checked(a.Y + b.Y), checked(a.Z + b.Z));
    public static BlockPos operator -(BlockPos a, BlockPos b) => new(checked(a.X - b.X), checked(a.Y - b.Y), checked(a.Z - b.Z));
    public NbtList ToNbt(string name) => new(name, new NbtTag[] { new NbtInt(X), new NbtInt(Y), new NbtInt(Z) });
    public static BlockPos FromNbt(NbtTag? tag)
    {
        if (tag is not NbtList { Count: 3 } list) throw new BackendException("invalid_position", "坐标必须包含三个数值。");
        int Value(NbtTag t) => checked((int)Math.Floor(t switch { NbtFloat f => f.Value, NbtDouble d => d.Value, _ => NbtData.Number(t) ?? throw new BackendException("invalid_position", "无效坐标类型。") }));
        return new(Value(list[0]), Value(list[1]), Value(list[2]));
    }
}

public record BlockBox(BlockPos Min, BlockPos Max)
{
    public BlockPos Size => new(checked(Max.X - Min.X + 1), checked(Max.Y - Min.Y + 1), checked(Max.Z - Min.Z + 1));
    public int Volume { get { var s = Size; return checked(s.X * s.Y * s.Z); } }
    public bool Contains(BlockPos p) => p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y && p.Z >= Min.Z && p.Z <= Max.Z;
    // Java stores sparse templates, but the viewer and the in-game undo snapshot cover
    // the entire box. Keep those bounded independently of the longest wall.
    public const int JavaVolume = 2_097_152;
    public static BlockPos Limit(Edition edition) => edition == Edition.Bedrock ? new(64, 256, 64) : new(256, 384, 256);
    public void Validate(Edition edition = Edition.Java)
    {
        if (Min.X > Max.X || Min.Y > Max.Y || Min.Z > Max.Z || Min.X < -30000000 || Max.X > 30000000 ||
            Min.Z < -30000000 || Max.Z > 30000000 || Min.Y < -2048 || Max.Y > 2047)
            throw new BackendException("invalid_bounds", "选区坐标超出支持范围。");
        var s = Size;
        var limit = Limit(edition);
        if (s.X > limit.X || s.Y > limit.Y || s.Z > limit.Z || (long)s.X * s.Y * s.Z > JavaVolume)
            throw new BackendException("selection_too_large", $"当前范围 {s.X}×{s.Y}×{s.Z} 格。" +
                (edition == Edition.Bedrock ? "基岩版附加包单栋最大 64×256×64 格。" :
                "Java 单栋各边最多 256×384×256 格，包围体积最多 2,097,152 格。") + "请缩小范围，未截断或拆分房屋。");
    }
    public int Index(BlockPos p) { var r = p - Min; var s = Size; return (r.X * s.Y + r.Y) * s.Z + r.Z; }
    public BlockPos Position(int index) { var s = Size; return Min + new BlockPos(index / (s.Y * s.Z), index / s.Z % s.Y, index % s.Z); }
}

public record HouseManifest(int SchemaVersion, string Id, string Name, WorldInfo Source, string Dimension, BlockBox Bounds, string SelectionMode, bool IncludesAir, DateTimeOffset CreatedAt, string[] Warnings, ItemFile[]? ItemFiles = null, int? StandingOffset = null, HouseLink[]? Houses = null);
public record HousePackage(HouseManifest Manifest, NbtCompound Structure, Dictionary<string, NbtCompound>? ItemData = null,
    Dictionary<string, NbtCompound>? Structures = null);

public static class HouseStore
{
    internal const int MaxStructureBytes = 128 * 1024 * 1024;

    internal static HousePackage CaptureItems(WorldSnapshot world, HousePackage house)
    {
        var problems = new List<string>();
        var (items, links, structures) = PortableHouses.CaptureAttachments(world, JavaItemData.StructureRoots(house.Structure), problems);
        if (problems.Count > 0) throw new BackendException("missing_house", string.Join(" ", problems));
        if (links.Length == 0 && items.Files.Count == 0 && items.Problems.Count == 0) return house;
        var manifest = house.Manifest with { SchemaVersion = links.Length > 0 ? 3 : items.Files.Count > 0 ? 2 : 1,
            ItemFiles = items.Index, Houses = links.Length > 0 ? links : null,
            Warnings = [.. house.Manifest.Warnings, .. items.Problems.Distinct()] };
        return house with { Manifest = manifest, ItemData = items.Files, Structures = structures };
    }

    public static void Save(HousePackage house, string output)
    {
        Validate(house);
        output = Path.GetFullPath(output); WorldSnapshot.EnsureNewOutput(output);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var temporary = output + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                using (var stream = zip.CreateEntry("manifest.json").Open()) JsonSerializer.Serialize(stream, house.Manifest, Json.Options);
                JavaItemData.WriteArchive(zip, house.ItemData);
                PackageStore.WriteStructures(zip, house.Manifest.Source, house.Manifest.Houses, house.Structures);
                using var data = zip.CreateEntry("structure.nbt").Open();
                data.Write(NbtData.Write(house.Structure, house.Manifest.Source.Edition));
            }
            var verified = Load(temporary);
            if (!NbtData.Equal(verified.Structure, house.Structure)) throw new BackendException("verification_failed", "房屋包回读不一致。");
            File.Move(temporary, output);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public static HousePackage Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }
    internal static HousePackage Load(Stream archive)
    {
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        byte[] Read(string name, int maximum)
        {
            var entries = zip.Entries.Where(e => e.FullName == name).ToArray();
            if (entries.Length != 1) throw new BackendException("invalid_house", "房屋包缺少有效的 " + name);
            if (entries[0].Length > maximum)
                throw new BackendException("invalid_house", name == "structure.nbt"
                    ? "单栋房屋的结构数据超过 128 MiB（未压缩）。请缩小范围或减少容器内容。"
                    : "房屋包的清单超过 1 MiB。");
            using var stream = entries[0].Open(); using var buffer = new MemoryStream(); stream.CopyTo(buffer); return buffer.ToArray();
        }
        var manifest = JsonSerializer.Deserialize<HouseManifest>(Read("manifest.json", 1024 * 1024), Json.Options) ?? throw new BackendException("invalid_house", "缺少房屋信息。");
        var house = new HousePackage(manifest, NbtData.Read(Read("structure.nbt", MaxStructureBytes), manifest.Source.Edition, NbtCompression.None));
        Validate(house);
        var files = JavaItemData.ReadArchive(zip, manifest.Source, manifest.ItemFiles,
            manifest.SchemaVersion == 2 || manifest.SchemaVersion == 3 && manifest.ItemFiles is { Length: > 0 });
        var structures = PackageStore.ReadStructures(zip, manifest.Source, manifest.Houses);
        PortableHouses.RequireNested(JavaItemData.StructureRoots(house.Structure), manifest.Source, structures, files);
        return house with { ItemData = files, Structures = structures };
    }
    public static void Validate(HousePackage house)
    {
        var m = house.Manifest;
        if (m.SchemaVersion is not (1 or 2 or 3) || (m.SchemaVersion == 3) != (m.Houses is { Length: > 0 }) ||
            m.Houses?.Any(h => h is null || h.Key == "h" + m.Id) == true ||
            !Guid.TryParseExact(m.Id, "N", out _) || m.Source is null || !Enum.IsDefined(m.Source.Edition) || m.Bounds is null || string.IsNullOrWhiteSpace(m.Dimension))
            throw new BackendException("invalid_house", "房屋包格式或版本无效。");
        m.Bounds.Validate(m.Source.Edition);
        if (m.StandingOffset is int offset && (offset < 0 || offset > m.Bounds.Size.Y))
            throw new BackendException("invalid_foundation", "地基平面超出房屋高度。");
        if (BlockPos.FromNbt(house.Structure["size"]) != m.Bounds.Size) throw new BackendException("invalid_house", "结构尺寸与房屋包不一致。");
        if (m.Source.Edition == Edition.Bedrock) BedrockStructures.Validate(house.Structure);
        else JavaStructures.Validate(house.Structure);
    }
}
