using System.IO.Compression;
using System.Text.Json;

namespace PlayerData.Core;

public static class PackageStore
{
    public static void Save(PlayerPackage package, string path)
    {
        path = Path.GetFullPath(path);
        WorldSnapshot.EnsureNewOutput(path);
        if (package.Structures is { Count: > 0 } houses)
            PortableHouses.RequireNested(houses.Values.SelectMany(JavaItemData.StructureRoots), package.Manifest.Source, houses, package.ItemData);
        var payload = NbtData.Write(package.Player, package.Manifest.Source.Edition);
        if (!NbtData.Equal(package.Player, NbtData.Read(payload, package.Manifest.Source.Edition)))
            throw new BackendException("verification_failed", "角色包序列化未保持原始数据。");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                using (var stream = zip.CreateEntry("manifest.json").Open()) JsonSerializer.Serialize(stream, package.Manifest, Json.Options);
                using (var stream = zip.CreateEntry("player.nbt").Open()) stream.Write(payload);
                JavaItemData.WriteArchive(zip, package.ItemData);
                WriteStructures(zip, package.Manifest.Source, package.Manifest.Houses, package.Structures);
            }
            _ = Load(temporary);
            File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static PlayerPackage Load(string path) => Read(path, preview: false);

    // A portrait only needs the player, even when the package includes a large building.
    internal static PlayerPackage ReadAppearance(string path) => Read(path, preview: true);

    private static PlayerPackage Read(string path, bool preview)
    {
        using var zip = ZipFile.OpenRead(path);
        var manifestEntry = zip.GetEntry("manifest.json") ?? throw new BackendException("invalid_package", "角色包缺少 manifest.json。");
        var playerEntry = zip.GetEntry("player.nbt") ?? throw new BackendException("invalid_package", "角色包缺少 player.nbt。");
        if (manifestEntry.Length > 1024 * 1024 || playerEntry.Length > 64 * 1024 * 1024)
            throw new BackendException("package_too_large", "角色包超过 64 MiB 数据限制。");
        using var manifestStream = manifestEntry.Open();
        var manifest = JsonSerializer.Deserialize<PackageManifest>(manifestStream, Json.Options)
            ?? throw new BackendException("invalid_package", "角色包元数据无效。");
        if (manifest.SchemaVersion is not (1 or 2 or 3) || manifest.Source is null || !Enum.IsDefined(manifest.Source.Edition))
            throw new BackendException("unsupported_package", "不支持此角色包版本或游戏类型。");
        using var source = playerEntry.Open();
        using var memory = new MemoryStream(); source.CopyTo(memory);
        var player = NbtData.Read(memory.ToArray(), manifest.Source.Edition, fNbt.NbtCompression.None);
        if (preview) return new PlayerPackage(manifest, player);
        var files = JavaItemData.ReadArchive(zip, manifest.Source, manifest.ItemFiles, manifest.SchemaVersion == 3);
        if (manifest.SchemaVersion < 2 && manifest.Houses is { Length: > 0 })
            throw new BackendException("invalid_package", "角色包版本不支持房屋。");
        var structures = ReadStructures(zip, manifest.Source, manifest.Houses);
        var package = new PlayerPackage(manifest, player, structures, files);
        return PortableHouses.Filter(package, player);
    }

    internal static void WriteStructures(ZipArchive zip, WorldInfo source, HouseLink[]? links, Dictionary<string, fNbt.NbtCompound>? structures)
    {
        foreach (var link in links ?? [])
        {
            using var house = zip.CreateEntry($"houses/{link.Key}.nbt").Open();
            house.Write(NbtData.Write(structures![link.Key], source.Edition));
        }
    }

    internal static Dictionary<string, fNbt.NbtCompound> ReadStructures(ZipArchive zip, WorldInfo source, HouseLink[]? links)
    {
        Dictionary<string, fNbt.NbtCompound> structures = new();
        long total = 0;
        foreach (var link in links ?? [])
        {
            if (link is null || !PortableHouses.Valid(link.Key, source.Edition) || structures.ContainsKey(link.Key))
                throw new BackendException("invalid_package", "角色包内的房屋编号无效或重复。");
            var entries = zip.Entries.Where(e => e.FullName == $"houses/{link.Key}.nbt").ToArray();
            if (entries.Length != 1)
                throw new BackendException("invalid_package", "角色包的房屋结构缺失或重复。");
            if (entries[0].Length > HouseStore.MaxStructureBytes || (total += entries[0].Length) > 512 * 1024 * 1024)
                throw new BackendException("invalid_package", "角色包内的房屋结构数据超限。每栋最多 128 MiB，全部房屋合计最多 512 MiB，均按未压缩大小计算。");
            using var data = entries[0].Open();
            using var buffer = new MemoryStream();
            data.CopyTo(buffer);
            var structure = NbtData.Read(buffer.ToArray(), source.Edition, fNbt.NbtCompression.None);
            PortableHouses.Validate(structure, source);
            if (link.StandingOffset is int offset && (offset < 0 || offset > BlockPos.FromNbt(structure["size"]).Y))
                throw new BackendException("invalid_foundation", "角色包内的地基平面超出房屋高度。");
            structures.Add(link.Key, structure);
        }
        return structures;
    }
}
