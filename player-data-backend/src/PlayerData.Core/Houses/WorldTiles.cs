using System.Collections.Concurrent;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using fNbt;

namespace PlayerData.Core;

// The map streams world-aligned tiles independently of the house export box.
// Each has a four-block rim for neighbouring faces, light and biome sampling.
// Cells are stored in native Java order (x fastest, then z, then y).
internal static class WorldTiles
{
    private const int Side = 64, Rim = 4, Width = Side + 2 * Rim;
    private sealed record Section(int Y, ushort[] Blocks, ushort[]? Biomes);
    private sealed record Tile(int X, int Z, int Low, int Height, byte[] Cells);
    private sealed class Palette(string first)
    {
        private readonly Dictionary<string, ushort> ids = new() { [first] = 0 };
        public List<string> Names { get; } = [first];
        public ushort Id(string name)
        {
            lock (ids)
            {
                if (ids.TryGetValue(name, out var id)) return id;
                id = checked((ushort)Names.Count);
                Names.Add(name);
                ids.Add(name, id);
                return id;
            }
        }
    }

    public static object Read(WorldSnapshot world, string dimension, JsonElement request)
    {
        if (!request.TryGetProperty("tiles", out var boxes) || boxes.ValueKind != JsonValueKind.Array || boxes.GetArrayLength() is < 1 or > 32)
            throw new BackendException("invalid_bounds", "一次可读取 1～32 块地图。");
        var targets = new List<(int X, int Z)>();
        var chunks = new HashSet<(int X, int Z)>();
        foreach (var box in boxes.EnumerateArray())
        {
            int Coordinate(string key) => box.ValueKind == JsonValueKind.Object && box.TryGetProperty(key, out var value) &&
                value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int v) && v is >= -30000000 and < 30000000 && v % Side == 0
                ? v : throw new BackendException("invalid_bounds", "地图起点必须按 64 格对齐，且在世界边界内。");
            var x = Coordinate("x"); var z = Coordinate("z");
            targets.Add((x, z));
            for (int cx = (x - Rim) >> 4; cx <= (x + Side + Rim - 1) >> 4; cx++)
                for (int cz = (z - Rim) >> 4; cz <= (z + Side + Rim - 1) >> 4; cz++) chunks.Add((cx, cz));
        }
        int Bound(string key, int fallback) => !request.TryGetProperty(key, out var value) ? fallback :
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var y) && y is >= -2048 and <= 2047 ? y :
            throw new BackendException("invalid_bounds", "地图高度超出范围。");
        var minY = Bound("minY", -64);
        var maxY = Bound("maxY", 319);
        int low = minY >> 4, high = maxY >> 4;
        if (minY > maxY || high - low >= 32) throw new BackendException("invalid_bounds", "每批地图最多读取 512 层。");

        var reader = HouseService.Reader(world, dimension);
        var blocks = new Palette("minecraft:air");
        var biomes = new Palette("");
        ushort BlockId(string name) => name is "minecraft:air" or "minecraft:cave_air" or "minecraft:void_air" ? (ushort)0 : blocks.Id(name);
        var decoded = new ConcurrentDictionary<(int X, int Z), Section[]>();
        int skipped = 0;
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) };
        Parallel.ForEach(chunks, parallel, pos =>
        {
            var (cx, cz) = pos;
            var list = new List<Section>();
            try
            {
                if (reader is JavaBlocks java)
                {
                    var root = java.MapChunk(cx, cz);
                    if (root?["sections"] is not NbtList sections) return;
                    foreach (var entry in sections.OfType<NbtCompound>())
                    {
                        var y = unchecked((sbyte)(byte)(NbtData.Number(entry["Y"]) ?? 0));
                        if (y < low || y > high || entry["block_states"] is not NbtCompound states) continue;
                        var cells = Unpack(states, 4096, 4, t => BlockId(NbtData.Text((t as NbtCompound)?["Name"]) ?? "minecraft:air"));
                        if (cells is null) continue;
                        var climate = entry["biomes"] is NbtCompound b ? Unpack(b, 64, 1, t => biomes.Id(NbtData.Text(t) ?? "")) : null;
                        list.Add(new(y, cells, climate));
                    }
                }
                else
                {
                    foreach (var (y, names, indices) in ((BedrockBlocks)reader).MapSections(cx, cz, low, high))
                    {
                        var ids = names.Select(BlockId).ToArray();
                        if (ids.Length == 1 && ids[0] == 0) continue;
                        var cells = new ushort[4096];
                        for (int i = 0; i < 4096; i++)
                            cells[i] = ids[indices[(i & 15) * 256 + (i & 240) + (i >> 8)]];
                        list.Add(new(y, cells, null));
                    }
                }
                if (list.Count > 0) decoded[pos] = list.ToArray();
            }
            catch (Exception e) when (e is BackendException or InvalidDataException or IOException or NbtFormatException or OverflowException)
            {
                Interlocked.Increment(ref skipped);
            }
        });

        var result = new Tile[targets.Count];
        Parallel.For(0, targets.Count, parallel, i =>
        {
            var (x, z) = targets[i];
            var start = high + 1; var end = low - 1;
            for (var cx = x >> 4; cx < (x + Side) >> 4; cx++)
                for (var cz = z >> 4; cz < (z + Side) >> 4; cz++)
                    if (decoded.TryGetValue((cx, cz), out var column))
                        foreach (var section in column) { start = Math.Min(start, section.Y); end = Math.Max(end, section.Y); }
            if (end < start) { result[i] = new(x, z, 0, 0, []); return; }
            int height = (end - start + 1) * 16, count = Width * Width * height;
            var data = new ushort[count + count / 64];
            var left = x - Rim; var front = z - Rim;
            for (int cx = left >> 4; cx <= (left + Width - 1) >> 4; cx++)
                for (int cz = front >> 4; cz <= (front + Width - 1) >> 4; cz++)
                {
                    if (!decoded.TryGetValue((cx, cz), out var column)) continue;
                    int dx = cx * 16 - left, dz = cz * 16 - front;
                    foreach (var section in column)
                    {
                        if (section.Y < start || section.Y > end) continue;
                        int dy = (section.Y - start) * 16;
                        Copy(section.Blocks, data, 0, 16, Width, dx, dy, dz);
                        if (section.Biomes is not null) Copy(section.Biomes, data, count, 4, Width / 4, dx / 4, dy / 4, dz / 4);
                    }
                }
            using var stream = new MemoryStream();
            using (var deflate = new ZLibStream(stream, CompressionLevel.Fastest, true))
                deflate.Write(MemoryMarshal.AsBytes(data.AsSpan()));
            result[i] = new(x, z, start * 16, height, stream.ToArray());
        });
        return new { tiles = result, palette = blocks.Names, biomes = biomes.Names, skipped };
    }

    private static void Copy(ushort[] from, ushort[] to, int offset, int n, int side, int dx, int dy, int dz)
    {
        int x = Math.Max(0, -dx), length = Math.Min(n, side - dx) - x;
        for (int y = 0; y < n; y++)
            for (int z = Math.Max(0, -dz); z < Math.Min(n, side - dz); z++)
                from.AsSpan((y * n + z) * n + x, length).CopyTo(to.AsSpan(offset + ((y + dy) * side + z + dz) * side + dx + x, length));
    }

    private static ushort[]? Unpack(NbtCompound storage, int count, int minBits, Func<NbtTag, ushort> id)
    {
        if (storage["palette"] is not NbtList palette || palette.Count < 1 || palette.Count > count) return null;
        var ids = new ushort[palette.Count];
        for (var i = 0; i < ids.Length; i++) ids[i] = id(palette[i]);
        if (ids.Length == 1)
        {
            if (ids[0] == 0) return null;
            var uniform = new ushort[count]; Array.Fill(uniform, ids[0]); return uniform;
        }
        int bits = Math.Max(minBits, BitOperations.Log2((uint)ids.Length - 1) + 1), per = 64 / bits;
        if (storage["data"] is not NbtLongArray words || words.Value.Length != (count + per - 1) / per) return null;
        var data = new ushort[count];
        int j = 0;
        foreach (var word in words.Value)
        {
            ulong v = (ulong)word;
            for (var i = 0; i < per && j < count; i++, v >>= bits)
            {
                int index = (int)(v & ((1u << bits) - 1));
                if (index >= ids.Length) return null;
                data[j++] = ids[index];
            }
        }
        return data;
    }
}
