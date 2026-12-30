using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PlayerData.Core;

// world-map normally needs only heightmaps. For the interactive map, also sample
// the block at the top of each visible column when the grid is detailed enough.
// Grid cell (col, row) covers blocks [minX + col * scale, +scale) x [minZ + row * scale, +scale); index = row * width + col.
// land: int16 LE average top leaf-free block y (Unexplored where no column was read); water: uint8 average depth over the wet
// columns when most read columns are wet, else 0.
public static class WorldMap
{
    public const short Unexplored = short.MinValue;
    private const int MaxSide = 4096;
    private const string Overworld = "minecraft:overworld";
    private const byte Data3D = 43, Data2D = 45;
    private static readonly Regex RegionName = new(@"^r\.(-?\d{1,7})\.(-?\d{1,7})\.mca$", RegexOptions.CultureInvariant);

    // Columns in heightmap order (index = z * 16 + x). Land is the top leaf-free block y or Unexplored; Water is the depth above the floor.
    private sealed record Chunk(int X, int Z, short[] Land, byte[] Water, string?[]? Tops = null);
    private readonly record struct Bounds(long MinX, long MinZ, long MaxX, long MaxZ)
    {
        public bool Touches(long x, long z, int size) => x * size + size - 1 >= MinX && x * size <= MaxX && z * size + size - 1 >= MinZ && z * size <= MaxZ;
    }
    private readonly record struct Grid(int Scale, int MinX, int MinZ, int Width, int Height)
    {
        public Bounds Covered => new(MinX, MinZ, MinX + (long)Width * Scale - 1, MinZ + (long)Height * Scale - 1);
    }
    private sealed class Tally
    {
        public readonly List<Chunk> Chunks = [];
        public int Read, Skipped, Incomplete, BadRegions;
        public void Add(Tally other) { Chunks.AddRange(other.Chunks); Read += other.Read; Skipped += other.Skipped; Incomplete += other.Incomplete; BadRegions += other.BadRegions; }
    }

    public static object Build(WorldSnapshot world, JsonElement request)
    {
        bool Has(JsonElement parent, string key) => parent.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null;
        string? Text(string key) => request.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString() : null;
        int Number(JsonElement parent, string key, long min, long max)
        {
            if (!parent.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.Number) throw new BackendException("missing_argument", "缺少参数：" + key);
            var n = Math.Floor(v.GetDouble());
            return n >= min && n <= max ? (int)n : throw new BackendException("invalid_argument", $"{key} 超出范围（{min}～{max}）。");
        }

        var playerId = Text("player");
        var player = playerId is null ? null : world.ReadPlayer(playerId);
        BlockPos? position = player is null ? null : BlockPos.FromNbt(player["Pos"]);
        string? playerDimension = null;
        if (player is not null) try { playerDimension = HouseService.Dimension(world.Info.Edition, player); } catch (BackendException) { }
        var dimension = Text("dimension") ?? (player is null ? Overworld : playerDimension ?? throw new BackendException("missing_dimension", "玩家数据缺少维度，请明确指定 dimension。"));
        var maxPixels = Has(request, "maxPixels") ? Number(request, "maxPixels", 1, MaxSide) : 1024;
        Grid? grid = null;
        if (Has(request, "radius"))
        {
            var radius = Number(request, "radius", 1, 1_000_000);
            int x, z;
            if (Has(request, "center"))
            {
                var center = request.GetProperty("center");
                if (center.ValueKind != JsonValueKind.Object) throw new BackendException("invalid_argument", "center 应为 {x, z}。");
                x = Number(center, "x", -30_000_000, 30_000_000); z = Number(center, "z", -30_000_000, 30_000_000);
            }
            else if (position is { } p) (x, z) = (p.X, p.Z);
            else throw new BackendException("missing_argument", "缺少参数：center");
            grid = Fit(new(x - (long)radius, z - (long)radius, x + (long)radius - 1, z + (long)radius - 1), maxPixels); // 2 * radius blocks per side
        }
        else if (Has(request, "center")) throw new BackendException("invalid_argument", "center 需要同时给出 radius。");

        var java = world.Info.Edition == Edition.Java;
        var visible = java && request.TryGetProperty("surface", out var surface) && surface.ValueKind == JsonValueKind.True;
        int? slice = Has(request, "sliceY") ? Number(request, "sliceY", -2048, 2047) : null;
        var materials = (visible || slice.HasValue) && grid is { Width: <= 1024, Height: <= 1024 };
        var tally = java ? ReadJava(world, dimension, grid?.Covered, visible, materials, slice)
                         : ReadBedrock(world, dimension, grid?.Covered, slice);
        if (grid is null && tally.Chunks.Count > 0)
            grid = Fit(new(tally.Chunks.Min(c => c.X) * 16L, tally.Chunks.Min(c => c.Z) * 16L, tally.Chunks.Max(c => c.X) * 16L + 15, tally.Chunks.Max(c => c.Z) * 16L + 15), maxPixels);
        var g = grid ?? new Grid(1, 0, 0, 0, 0);

        var cells = g.Width * g.Height; var shift = BitOperations.Log2((uint)g.Scale);
        var landSum = new int[cells]; var count = new int[cells]; var wet = new int[cells]; var depthSum = new int[cells];
        var ids = materials ? new byte[cells*2] : null;
        var palette = new Dictionary<string, ushort>();
        foreach (var chunk in tally.Chunks)
            for (var k = 0; k < 256; k++)
            {
                if (chunk.Land[k] == Unexplored) continue;
                var col = (chunk.X * 16 + (k & 15) - g.MinX) >> shift; var row = (chunk.Z * 16 + (k >> 4) - g.MinZ) >> shift;
                if ((uint)col >= (uint)g.Width || (uint)row >= (uint)g.Height) continue;
                var i = row * g.Width + col;
                landSum[i] += chunk.Land[k]; count[i]++;
                if (ids is not null && chunk.Tops?[k] is { } block &&
                    chunk.X*16+(k&15)-g.MinX == col*g.Scale+g.Scale/2 &&
                    chunk.Z*16+(k>>4)-g.MinZ == row*g.Scale+g.Scale/2)
                {
                    if (!palette.TryGetValue(block, out var id) && palette.Count < ushort.MaxValue)
                    {
                        id = (ushort)(palette.Count+1);
                        palette.Add(block,id);
                    }
                    BinaryPrimitives.WriteUInt16LittleEndian(ids.AsSpan(i*2), id);
                }
                if (chunk.Water[k] > 0) { wet[i]++; depthSum[i] += chunk.Water[k]; }
            }
        var land = new byte[cells * 2]; var water = new byte[cells];
        for (var i = 0; i < cells; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(land.AsSpan(i * 2), count[i] == 0 ? Unexplored : (short)Math.Round(landSum[i] / (double)count[i], MidpointRounding.AwayFromZero));
            if (wet[i] * 2 > count[i]) water[i] = (byte)Math.Min(255, Math.Round(depthSum[i] / (double)wet[i], MidpointRounding.AwayFromZero));
        }

        var notes = new List<string> { java ? "高度取自区块自带的高度图（不含树叶）；水深为流体顶面与水底的高度差（草、花、薄雪不算水）。" : "基岩版暂不区分水面" };
        if (visible) notes[0] = "按存档地表高度预览，包含树冠。缺少方块名时按高度着色。";
        if (slice.HasValue) notes[0] = $"按 Y={slice} 及以下的方块预览。";
        if (tally.Incomplete > 0) notes.Add($"{tally.Incomplete} 个区块还没生成完整（没有高度图），图上留空。");
        if (tally.Skipped > 0) notes.Add($"{tally.Skipped} 个区块数据损坏或使用不支持的压缩方式，已跳过。");
        if (tally.BadRegions > 0) notes.Add($"{tally.BadRegions} 个区域文件无法读取或文件头不完整，已跳过。");
        if (tally.Read == 0) notes.Add(grid is null ? "此维度没有已探索的区块。" : "所选范围内没有已探索的区块。");
        if (Math.Max(g.Width, g.Height) > maxPixels) notes.Add("范围过大，已按每格 64 方块输出，网格边长超过 maxPixels。");
        if (player is not null && Canonical(playerDimension) != Canonical(dimension)) notes.Add("玩家当前不在这个维度，player 坐标只作参考。");
        return new
        {
            world = world.Info, dimension, minX = g.MinX, minZ = g.MinZ, scale = g.Scale, width = g.Width, height = g.Height,
            land = Convert.ToBase64String(land), water = Convert.ToBase64String(water), chunks = tally.Read, skippedChunks = tally.Skipped,
            player = position is { } at ? new { x = at.X, y = at.Y, z = at.Z } : null, playerDimension,
            surfacePalette = ids is null ? null : palette.OrderBy(p => p.Value).Select(p => p.Key).ToArray(),
            surfaceIds = ids is null ? null : Convert.ToBase64String(ids),
            respawn = world.Respawn(player), notes
        };
    }
    private static string? Canonical(string? dimension) => dimension == "minecraft:nether" ? "minecraft:the_nether" : dimension;

    // Smallest power-of-two scale (1..64) whose grid, starting at the bounds' corner, fits maxPixels on the longer side.
    private static Grid Fit(Bounds b, int maxPixels)
    {
        for (var shift = 0; ; shift++)
        {
            long width = (b.MaxX - b.MinX + (1L << shift)) >> shift, height = (b.MaxZ - b.MinZ + (1L << shift)) >> shift;
            if (Math.Max(width, height) > maxPixels && shift < 6) continue;
            if (Math.Max(width, height) > MaxSide) throw new BackendException("map_too_large", "地图范围过大，请用 center 和 radius 缩小范围。");
            return new(1 << shift, (int)b.MinX, (int)b.MinZ, (int)width, (int)height);
        }
    }

    internal static string JavaFolder(string root, string dimension) => dimension switch
    {
        Overworld => root,
        "minecraft:the_nether" => Path.Combine(root, "DIM-1"),
        "minecraft:the_end" => Path.Combine(root, "DIM1"),
        _ => Regex.IsMatch(dimension, "^[a-z0-9_.-]+:[a-z0-9_./-]+$") && dimension.Split(':')[1].Split('/').All(p => p is not ("." or ".." or ""))
            ? WorldSnapshot.SafeChild(root, "dimensions/" + dimension.Replace(':', '/'))
            : throw new BackendException("invalid_dimension", "无效的 Java 维度标识。")
    };

    private static Tally ReadJava(WorldSnapshot world, string dimension, Bounds? filter, bool visible, bool materials, int? slice)
    {
        var tally = new Tally();
        var folder = Path.Combine(JavaFolder(world.Root, dimension), "region");
        if (!Directory.Exists(folder)) return tally;
        var regions = new List<(string Path, int X, int Z)>();
        foreach (var path in Directory.EnumerateFiles(folder, "r.*.mca"))
        {
            var match = RegionName.Match(Path.GetFileName(path));
            if (!match.Success) continue;
            int x = int.Parse(match.Groups[1].Value), z = int.Parse(match.Groups[2].Value);
            if (filter is not { } f || f.Touches(x, z, 512)) regions.Add((path, x, z));
        }
        var parts = new Tally[regions.Count];
        Parallel.For(0, regions.Count, i => parts[i] = ReadRegion(folder, regions[i].Path, regions[i].X, regions[i].Z, filter, world.Info.DataVersion, dimension == Overworld, visible, materials, slice));
        foreach (var part in parts) tally.Add(part);
        return tally;
    }

    private static Tally ReadRegion(string folder, string path, int rx, int rz, Bounds? filter, int? levelVersion, bool overworld, bool visible, bool materials, int? slice)
    {
        var tally = new Tally();
        byte[] data;
        try { data = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { tally.BadRegions = 1; return tally; }
        if (data.Length < 8192) { tally.BadRegions = data.Length == 0 ? 0 : 1; return tally; }
        using var buffer = new MemoryStream();
        for (var i = 0; i < 1024; i++)
        {
            var offset = data[i * 4] << 16 | data[i * 4 + 1] << 8 | data[i * 4 + 2]; var sectors = data[i * 4 + 3];
            if (offset == 0) continue;
            int cx = rx * 32 + (i & 31), cz = rz * 32 + (i >> 5);
            if (filter is { } f && !f.Touches(cx, cz, 16)) continue;
            try
            {
                if (offset < 2 || sectors == 0 || (long)(offset + sectors) * 4096 > data.Length) throw new InvalidDataException();
                var start = offset * 4096; var length = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(start)); var type = data[start + 4];
                if (length < 1 || length > sectors * 4096 - 4) throw new InvalidDataException();
                var input = (type & 128) != 0 ? new MemoryStream(File.ReadAllBytes(Path.Combine(folder, $"c.{cx}.{cz}.mcc")), false) : new MemoryStream(data, start + 5, length - 1, false);
                Stream source = (type & 127) switch { 1 => new GZipStream(input, CompressionMode.Decompress), 2 => new ZLibStream(input, CompressionMode.Decompress), 3 => input, _ => throw new InvalidDataException() };
                buffer.SetLength(0);
                using (source) source.CopyTo(buffer);
                var chunk = ParseChunk(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), cx, cz, levelVersion, overworld, visible, materials, slice);
                if (chunk is null) { tally.Incomplete++; continue; }
                tally.Read++;
                if (chunk.Land.Any(h => h != Unexplored)) tally.Chunks.Add(chunk);
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or IndexOutOfRangeException or ArgumentException or OverflowException) { tally.Skipped++; }
        }
        return tally;
    }

    // Heightmap values are top block y + 1 - minY, 0 for an empty column. Returns null when the chunk has no WORLD_SURFACE heightmap yet.
    private static Chunk? ParseChunk(ReadOnlySpan<byte> nbt, int cx, int cz, int? levelVersion, bool overworld, bool visible, bool materials, int? slice)
    {
        if (nbt[0] != 10) throw new InvalidDataException();
        var tags = new ChunkTags { Offsets = materials || slice.HasValue ? [] : null }; var p = 3 + BinaryPrimitives.ReadUInt16BigEndian(nbt[1..]);
        Fields(nbt, ref p, Scope.Root, tags, 0);
        if (tags.X != cx || tags.Z != cz) throw new InvalidDataException();
        if (slice.HasValue)
        {
            var heights = new short[256];
            Array.Fill(heights, Unexplored);
            var tops = TopBlocks(nbt, heights, tags.Offsets, slice);
            return new(cx, cz, heights, new byte[256], materials ? tops : null);
        }
        if (tags.Surface is null) return null;
        var version = tags.DataVersion ?? levelVersion ?? 0;
        // yPos (1.18+) is the chunk's own lowest section; older chunks fall back to the level rule (-64 for a 1.18+ overworld).
        var minY = tags.YPos is int y ? y * 16 : overworld && version >= 2860 ? -64 : 0;
        var spanning = version < 2529; // before 20w17a heightmap entries were packed across long boundaries
        int? bits = tags.Sections is int n and > 0 ? (int)Math.Ceiling(Math.Log2(n * 16 + 1)) : null;   // 1.18+ saves every block section of the column
        var surface = Unpack(tags.Surface, spanning, bits); var floor = tags.Floor is null ? surface : Unpack(tags.Floor, spanning, bits);
        var noLeaves = tags.NoLeaves is null ? floor : Unpack(tags.NoLeaves, spanning, bits);
        // MOTION_BLOCKING counts fluids but not grass, flowers or thin snow, which WORLD_SURFACE does; so only fluid lies between it and the floor.
        var motion = tags.Motion is null ? surface : Unpack(tags.Motion, spanning, bits);
        var land = new short[256]; var water = new byte[256];
        for (var k = 0; k < 256; k++)
        {
            if (surface[k] == 0) { land[k] = Unexplored; continue; }
            var top = visible ? (motion[k] == 0 ? surface[k] : motion[k]) : noLeaves[k];
            land[k] = (short)(top - 1 + minY);
            water[k] = (byte)Math.Clamp(motion[k] - floor[k], 0, 255);
        }
        return new(cx, cz, land, water, TopBlocks(nbt, land, tags.Offsets));
    }

    // Read names only for sections crossed by the surface. The first pass has
    // already walked these tags. A missing palette never hides a valid height.
    private static string?[]? TopBlocks(ReadOnlySpan<byte> nbt, short[] land, Dictionary<int, int>? sections, int? slice = null)
    {
        if (sections is not { Count: > 0 }) return null;
        var result = new string?[256];
        var palette = new List<string?>();
        // Below one screen pixel per block the overview still needs the actual
        // cut, not the roofs above it. Stop as soon as every column is filled.
        int remaining = 256;
        foreach (var sy in sections.Keys.OrderDescending())
        {
            if (slice.HasValue && (sy << 4) > slice.Value) continue;
            if (!slice.HasValue && !land.Any(h => (h >> 4) == sy)) continue;
            var p = sections[sy];
            palette.Clear();
            ReadOnlySpan<byte> packed = default;
            while (nbt[p++] is var type && type != 0)
            {
                var field = TextBytes(nbt, ref p);
                if (type == 12 && field.SequenceEqual("data"u8))
                {
                    var n = Count(nbt, p); p += 4;
                    packed = nbt.Slice(p, n * 8); p += packed.Length;
                }
                else if (type == 9 && field.SequenceEqual("palette"u8) && nbt[p] == 10)
                {
                    var n = Count(nbt, p+1); p += 5;
                    for (var i = 0; i < n; i++)
                    {
                        string? name = null;
                        while (nbt[p++] is var tag && tag != 0)
                        {
                            var key = TextBytes(nbt, ref p);
                            if (tag == 8 && key.SequenceEqual("Name"u8))
                                name = System.Text.Encoding.UTF8.GetString(TextBytes(nbt, ref p));
                            else Skip(nbt, ref p, tag, 0);
                        }
                        palette.Add(name);
                    }
                }
                else Skip(nbt, ref p, type, 0);
            }
            if (palette.Count is 0 or > 4096) continue;
            var bits = Math.Max(4, BitOperations.Log2((uint)palette.Count-1)+1);
            var per = 64/bits;
            if (palette.Count>1 && packed.Length != ((4096+per-1)/per)*8) continue;
            for (var k = 0; k < 256; k++)
            {
                if (slice.HasValue ? result[k] != null : (land[k] >> 4) != sy) continue;
                var high = slice.HasValue ? Math.Min(15, slice.Value - sy*16) : land[k] & 15;
                for (var y = high; y >= (slice.HasValue ? 0 : high); y--)
                {
                    var slot = y*256+k;
                    var index = palette.Count==1 ? 0 : (int)(BinaryPrimitives.ReadUInt64BigEndian(packed[(slot/per*8)..])
                        >> (slot%per*bits) & ((1u<<bits)-1));
                    if (index >= palette.Count) break;
                    var name = palette[index];
                    if (slice.HasValue && name is null or "minecraft:air" or "minecraft:cave_air" or "minecraft:void_air") continue;
                    result[k] = name;
                    if (slice.HasValue) land[k] = (short)(sy*16+y);
                    if (--remaining == 0) return result;
                    break;
                }
            }
        }
        return result;
    }

    private static ReadOnlySpan<byte> TextBytes(ReadOnlySpan<byte> b, ref int p)
    {
        var length = BinaryPrimitives.ReadUInt16BigEndian(b[p..]);
        var text = b.Slice(p+2, length); p += 2+length;
        return text;
    }

    // Modern packing never spans longs. The width is ceil(log2(world height + 1)), taken from the chunk's section count when it
    // fits the long count; 64 / ceil(256 / longCount) alone cannot tell 11 bits from 12 (both 52 longs, e.g. ReTerraForged's 1088-high world).
    private static int[] Unpack(long[] longs, bool spanning, int? heightBits)
    {
        if (longs.Length is 0 or > 256) throw new InvalidDataException();
        var fits = heightBits is int h and >= 1 and <= 16 && longs.Length == (256 + 64 / h - 1) / (64 / h);
        var bits = spanning ? longs.Length * 64 / 256 : fits ? heightBits!.Value : 64 / ((256 + longs.Length - 1) / longs.Length);
        if (bits is < 1 or > 16 || spanning && longs.Length * 64 != bits * 256) throw new InvalidDataException();
        var values = new int[256]; var mask = (1UL << bits) - 1; var perLong = 64 / bits;
        for (var k = 0; k < 256; k++)
        {
            ulong v;
            if (!spanning) v = (ulong)longs[k / perLong] >> (k % perLong * bits);
            else
            {
                var bit = k * bits; v = (ulong)longs[bit >> 6] >> (bit & 63);
                if ((bit & 63) + bits > 64) v |= (ulong)longs[(bit >> 6) + 1] << (64 - (bit & 63));
            }
            values[k] = (int)(v & mask);
            if (values[k] > 4096) throw new InvalidDataException();
        }
        return values;
    }

    // Minimal big-endian NBT walk: decodes only the root fields the map needs and skips everything else (sections, entities) without building tags.
    private enum Scope { Root, Level, Heightmaps }
    private sealed class ChunkTags { public int? DataVersion, X, Z, YPos, Sections; public long[]? Surface, Floor, NoLeaves, Motion; public Dictionary<int,int>? Offsets; }
    private static void Fields(ReadOnlySpan<byte> b, ref int p, Scope scope, ChunkTags tags, int depth)
    {
        while (true)
        {
            var type = b[p++];
            if (type == 0) return;
            var length = BinaryPrimitives.ReadUInt16BigEndian(b[p..]); var name = b.Slice(p + 2, length); p += 2 + length;
            if (scope == Scope.Heightmaps && type == 12 && name.SequenceEqual("WORLD_SURFACE"u8)) tags.Surface = Longs(b, ref p);
            else if (scope == Scope.Heightmaps && type == 12 && name.SequenceEqual("OCEAN_FLOOR"u8)) tags.Floor = Longs(b, ref p);
            else if (scope == Scope.Heightmaps && type == 12 && name.SequenceEqual("MOTION_BLOCKING_NO_LEAVES"u8)) tags.NoLeaves = Longs(b, ref p);
            else if (scope == Scope.Heightmaps && type == 12 && name.SequenceEqual("MOTION_BLOCKING"u8)) tags.Motion = Longs(b, ref p);
            else if (scope != Scope.Heightmaps && type == 3 && name.SequenceEqual("DataVersion"u8)) tags.DataVersion = Int(b, ref p);
            else if (scope != Scope.Heightmaps && type == 3 && name.SequenceEqual("xPos"u8)) tags.X = Int(b, ref p);
            else if (scope != Scope.Heightmaps && type == 3 && name.SequenceEqual("zPos"u8)) tags.Z = Int(b, ref p);
            else if (scope != Scope.Heightmaps && type == 3 && name.SequenceEqual("yPos"u8)) tags.YPos = Int(b, ref p);
            else if (scope == Scope.Root && type == 9 && name.SequenceEqual("sections"u8)) tags.Sections = CountBlockSections(b, ref p, depth + 1, tags.Offsets);
            else if (scope == Scope.Root && type == 10 && name.SequenceEqual("Level"u8)) Fields(b, ref p, Scope.Level, tags, depth + 1);
            else if (scope != Scope.Heightmaps && type == 10 && name.SequenceEqual("Heightmaps"u8)) Fields(b, ref p, Scope.Heightmaps, tags, depth + 1);
            else Skip(b, ref p, type, depth + 1);
        }
    }
    private static int Int(ReadOnlySpan<byte> b, ref int p) { var v = BinaryPrimitives.ReadInt32BigEndian(b[p..]); p += 4; return v; }
    // Only sections holding block_states span the build range; the game also saves light-only sections just below and above it.
    private static int CountBlockSections(ReadOnlySpan<byte> b, ref int p, int depth, Dictionary<int,int>? offsets)
    {
        if (b[p] != 10) { Skip(b, ref p, 9, depth); return 0; }
        var count = BinaryPrimitives.ReadInt32BigEndian(b[(p + 1)..]); p += 5;
        var blocks = 0;
        for (var i = 0; i < count; i++)
        {
            int? y = null, states = null;
            while (b[p++] is var child && child != 0)
            {
                var name = TextBytes(b, ref p);
                if (child == 10 && name.SequenceEqual("block_states"u8)) states = p;
                if (child == 1 && name.SequenceEqual("Y"u8)) y = unchecked((sbyte)b[p]);
                Skip(b, ref p, child, depth + 1);
            }
            if (states is int offset)
            {
                blocks++;
                if (y is int sy) offsets?.TryAdd(sy, offset);
            }
        }
        return blocks;
    }
    private static int Count(ReadOnlySpan<byte> b, int p) => BinaryPrimitives.ReadInt32BigEndian(b[p..]) is var n and >= 0 ? n : throw new InvalidDataException();
    private static long[] Longs(ReadOnlySpan<byte> b, ref int p)
    {
        var n = Count(b, p); p += 4;
        if (n > 256) throw new InvalidDataException();
        var values = new long[n];
        for (var i = 0; i < n; i++) values[i] = BinaryPrimitives.ReadInt64BigEndian(b[(p + i * 8)..]);
        p += n * 8; return values;
    }
    private static void Skip(ReadOnlySpan<byte> b, ref int p, byte type, int depth)
    {
        if (depth > 512) throw new InvalidDataException();
        switch (type)
        {
            case 1: p += 1; break;
            case 2: p += 2; break;
            case 3 or 5: p += 4; break;
            case 4 or 6: p += 8; break;
            case 7: p = checked(p + 4 + Count(b, p)); break;
            case 8: p += 2 + BinaryPrimitives.ReadUInt16BigEndian(b[p..]); break;
            case 9:
                var element = b[p]; var count = Count(b, p + 1); p += 5;
                var size = element switch { 0 => 0, 1 => 1, 2 => 2, 3 or 5 => 4, 4 or 6 => 8, _ => -1 };
                if (size >= 0) p = checked(p + count * size);
                else for (var i = 0; i < count; i++) Skip(b, ref p, element, depth + 1);
                break;
            case 10:
                while (b[p++] is var child && child != 0) { p += 2 + BinaryPrimitives.ReadUInt16BigEndian(b[p..]); Skip(b, ref p, child, depth + 1); }
                break;
            case 11: p = checked(p + 4 + Count(b, p) * 4); break;
            case 12: p = checked(p + 4 + Count(b, p) * 8); break;
            default: throw new InvalidDataException();
        }
        if (p > b.Length) throw new InvalidDataException();
    }

    // Bedrock Data3D (1.18+) / Data2D (legacy) records start with 256 little-endian int16 heights, index = z * 16 + x.
    // Data3D overworld heights count from y = -64; a value is the top block y + 1 - minY, 0 for an empty column.
    private static Tally ReadBedrock(WorldSnapshot world, string dimension, Bounds? filter, int? slice)
    {
        var id = dimension switch
        {
            Overworld => 0, "minecraft:nether" or "minecraft:the_nether" => 1, "minecraft:the_end" => 2,
            _ => throw new BackendException("unsupported_dimension", "基岩版当前支持主世界、下界和末地。")
        };
        var tagAt = id == 0 ? 8 : 12; // see BedrockBlocks.Key: overworld keys omit the dimension int
        var records = new Dictionary<(int, int), (byte Tag, byte[] Value)>();
        var reader = slice.HasValue ? new BedrockBlocks(world, id) : null;
        foreach (var (key, value) in world.Database.Records())
        {
            if (key.Length != tagAt + 1 || id != 0 && BinaryPrimitives.ReadInt32LittleEndian(key.AsSpan(8)) != id) continue;
            if (slice.HasValue ? key[tagAt] is not (44 or 118) : key[tagAt] is not (Data3D or Data2D)) continue;
            int x = BinaryPrimitives.ReadInt32LittleEndian(key), z = BinaryPrimitives.ReadInt32LittleEndian(key.AsSpan(4));
            if (filter is { } f && !f.Touches(x, z, 16)) continue;
            if (!records.TryGetValue((x, z), out var known) || known.Tag != Data3D) records[(x, z)] = (key[tagAt], value);
        }
        var tally = new Tally();
        foreach (var ((x, z), (tag, value)) in records)
        {
            if (slice is int level)
            {
                var heights = new short[256]; Array.Fill(heights, Unexplored);
                var tops = new string?[256];
                var remaining = 256;
                foreach (var (sy,names,indices) in reader!.MapSections(x,z,-128,level >> 4))
                {
                    for (int k=0;k<256;k++)
                    {
                        if (tops[k] != null) continue;
                        for (int y=Math.Min(15,level-sy*16);y>=0;y--)
                        {
                            var name = names[indices[(k&15)*256+(k&240)+y]];
                            if (name is "minecraft:air" or "minecraft:cave_air" or "minecraft:void_air") continue;
                            heights[k]=(short)(sy*16+y);
                            tops[k]=name;
                            remaining--;
                            break;
                        }
                    }
                    if (remaining==0) break;
                }
                tally.Read++;
                if (remaining<256) tally.Chunks.Add(new(x,z,heights,new byte[256],tops));
                continue;
            }
            if (value.Length < 512) { tally.Skipped++; continue; }
            var minY = tag == Data3D && id == 0 ? -64 : 0; var land = new short[256];
            for (var k = 0; k < 256; k++)
            {
                var v = BinaryPrimitives.ReadInt16LittleEndian(value.AsSpan(k * 2));
                land[k] = v <= 0 ? Unexplored : (short)(v - 1 + minY);
            }
            tally.Read++;
            if (land.Any(h => h != Unexplored)) tally.Chunks.Add(new(x, z, land, new byte[256]));
        }
        return tally;
    }
}
