using System.Buffers.Binary;
using System.IO.Compression;
using fNbt;

namespace PlayerData.Core;

public sealed class JavaBlocks(WorldSnapshot world, string dimension) : IBlockReader
{
    private readonly string folder = WorldMap.JavaFolder(world.Root, dimension);
    private readonly Dictionary<(int, int), NbtCompound> chunks = [];
    private readonly Dictionary<(int, int, int), NbtCompound[]> sections = [];
    private readonly Dictionary<(int, int), Dictionary<BlockPos, NbtCompound>> blockEntities = [];
    private static readonly NbtCompound Air = new("") { new NbtString("Name", "minecraft:air") };

    // Java stores one biome per 4³ blocks. Keep one extra horizontal sample for blending,
    // using only the chunks already read for the selection. Index 0 means no biome data.
    internal object? Biomes(BlockBox bounds)
    {
        var min = new BlockPos((bounds.Min.X >> 2) - 1, bounds.Min.Y >> 2, (bounds.Min.Z >> 2) - 1);
        var max = new BlockPos((bounds.Max.X >> 2) + 1, bounds.Max.Y >> 2, (bounds.Max.Z >> 2) + 1);
        var grid = new BlockBox(min, max);
        var palette = new List<string> { "" };
        var values = new byte[grid.Volume * 2];
        foreach (var ((cx, cz), chunk) in chunks)
        {
            if (chunk["sections"] is not NbtList sectionsList) continue;
            foreach (var section in sectionsList.OfType<NbtCompound>())
            {
                if (section["biomes"] is not NbtCompound biomes || biomes["palette"] is not NbtList { Count: > 0 and <= 64 } names) continue;
                var y = 4 * unchecked((sbyte)(byte)(NbtData.Number(section["Y"]) ?? 0));
                if (y + 3 < min.Y || y > max.Y) continue;
                var data = (biomes["data"] as NbtLongArray)?.Value;
                var bits = Math.Max(1, (int)Math.Ceiling(Math.Log2(names.Count)));
                var perLong = 64 / bits;
                if (names.Count > 1 && (data == null || data.Length < (64 + perLong - 1) / perLong)) continue;
                var ids = new ushort[names.Count];
                for (var i = 0; i < names.Count; i++)
                {
                    if (names[i] is not NbtString name) continue;
                    var id = palette.IndexOf(name.Value);
                    if (id < 0) { id = palette.Count; palette.Add(name.Value); }
                    ids[i] = (ushort)id;
                }
                for (var i = 0; i < 64; i++)
                {
                    var pos = new BlockPos(cx * 4 + (i & 3), y + (i >> 4), cz * 4 + ((i >> 2) & 3));
                    if (!grid.Contains(pos)) continue;
                    var index = names.Count == 1 ? 0 : (int)((unchecked((ulong)data![i / perLong]) >> (i % perLong * bits)) & ((1ul << bits) - 1));
                    if (index < ids.Length) BinaryPrimitives.WriteUInt16LittleEndian(values.AsSpan(grid.Index(pos) * 2), ids[index]);
                }
            }
        }
        return palette.Count == 1 ? null : new { origin = min, size = grid.Size, palette, cells = Convert.ToBase64String(values) };
    }

    public BlockCell Get(BlockPos p)
    {
        var x = p.X >> 4; var z = p.Z >> 4; var y = p.Y >> 4;
        if (!chunks.TryGetValue((x, z), out var chunk)) { chunk = ReadChunk(x, z); chunks.Add((x, z), chunk); }
        if (!sections.TryGetValue((x, y, z), out var blocks))
        {
            var list = chunk["sections"] as NbtList ?? throw new BackendException("unsupported_chunk", "Java 房屋读取要求 1.18 及之后的 sections 格式。");
            var section = list.OfType<NbtCompound>().SingleOrDefault(c => unchecked((sbyte)(byte)(NbtData.Number(c["Y"]) ?? 0)) == y);
            blocks = new NbtCompound[4096];
            if (section?["block_states"] is not NbtCompound states) Array.Fill(blocks, Air);
            else
            {
                var palette = (states["palette"] as NbtList)?.OfType<NbtCompound>().ToArray() ?? throw Invalid();
                if (palette.Length == 0 || palette.Length > 4096 || palette.Any(b => b["Name"] is not NbtString)) throw Invalid();
                var bits = Math.Max(4, (int)Math.Ceiling(Math.Log2(palette.Length))); var perLong = 64 / bits;
                var data = (states["data"] as NbtLongArray)?.Value;
                if (palette.Length > 1 && (data is null || data.Length != (4096 + perLong - 1) / perLong)) throw Invalid();
                for (var i = 0; i < blocks.Length; i++)
                {
                    var index = palette.Length == 1 ? 0 : (int)((unchecked((ulong)data![i / perLong]) >> (i % perLong * bits)) & ((1ul << bits) - 1));
                    if (index >= palette.Length) throw Invalid(); blocks[i] = palette[index];
                }
            }
            sections.Add((x, y, z), blocks);
        }
        if (!blockEntities.TryGetValue((x,z), out var entities))
        {
            entities = [];
            foreach (var tag in BlockEntities(x,z))
                if (NbtData.Number(tag["x"]) is long ex && NbtData.Number(tag["y"]) is long ey && NbtData.Number(tag["z"]) is long ez &&
                    !entities.TryAdd(new((int)ex,(int)ey,(int)ez), tag)) throw Invalid();
            blockEntities.Add((x,z), entities);
        }
        return new(blocks[(p.Y & 15) * 256 + (p.Z & 15) * 16 + (p.X & 15)], null, entities.GetValueOrDefault(p));
    }
    internal NbtCompound[] BlockEntities(int chunkX, int chunkZ)
    {
        if (!chunks.TryGetValue((chunkX, chunkZ), out var chunk)) { chunk = ReadChunk(chunkX, chunkZ); chunks.Add((chunkX, chunkZ), chunk); }
        return (chunk["block_entities"] as NbtList)?.OfType<NbtCompound>().ToArray() ?? [];
    }
    // 1.17+ entity storage: entities/r.X.Z.mca chunks {DataVersion, Position:[I;x,z], Entities}. Null when the chunk has no record;
    // the game deletes a chunk's record once it holds no entities, so that usually means an empty chunk rather than unsaved data.
    internal NbtCompound[]? Entities(int x, int z)
    {
        if (Read("entities", x, z) is not { } root) return null;
        if (root["Position"] is not NbtIntArray { Value: [var px, var pz] } || px != x || pz != z || root["Entities"] is not (NbtList or null)) throw Invalid();
        return (root["Entities"] as NbtList)?.OfType<NbtCompound>().ToArray() ?? [];
    }
    private NbtCompound ReadChunk(int x, int z)
    {
        return Read("region", x, z) ?? throw Missing(x, z);
    }
    // A large viewport can include thousands of chunks. Map reads skip entity
    // inventories, lighting arrays, structure starts and unrelated mod data.
    internal NbtCompound? MapChunk(int x, int z) => Read("region", x, z, static tag =>
        tag.Name is null or "" or "DataVersion" or "xPos" or "zPos" or "sections" or "Y" or
            "block_states" or "biomes" or "palette" or "data" or "Name");

    private NbtCompound? Read(string storage, int x, int z, TagSelector? select = null)
    {
        var path = Path.Combine(folder, storage, $"r.{x >> 5}.{z >> 5}.mca");
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        // Like the game, a file shorter than its 8 KiB header (often 0 bytes) holds no chunks.
        if (stream.Length < 8192) return null;
        Span<byte> header = stackalloc byte[5];
        stream.Position = ((x & 31) + (z & 31) * 32) * 4; stream.ReadExactly(header[..4]);
        var offset = (header[0] << 16) | (header[1] << 8) | header[2]; var sectors = header[3];
        if (offset == 0) return null;
        if (offset < 2 || sectors == 0 || (long)(offset + sectors) * 4096 > stream.Length) throw Invalid();
        stream.Position = (long)offset * 4096; stream.ReadExactly(header);
        var length = BinaryPrimitives.ReadInt32BigEndian(header[..4]); var type = header[4];
        if (length < 1 || length > sectors * 4096 - 4) throw Invalid();
        byte[] bytes;
        if ((type & 128) != 0) { bytes = File.ReadAllBytes(Path.Combine(folder, storage, $"c.{x}.{z}.mcc")); type &= 127; }
        else { bytes = new byte[length - 1]; stream.ReadExactly(bytes); }
        var compression = type switch { 1 => NbtCompression.GZip, 2 => NbtCompression.ZLib, 3 => NbtCompression.None, _ => throw new BackendException("unsupported_compression", "不支持此 Anvil 压缩类型：" + type) };
        var file = new NbtFile(NbtFlavor.Java);
        file.LoadFromBuffer(bytes, 0, bytes.Length, compression, select);
        var root = file.RootTag;
        if (NbtData.Number(root["DataVersion"]) != world.Info.DataVersion) throw new BackendException("chunk_version_mismatch", "选区区块尚未升级到存档版本，请在游戏中加载并保存该区域后重试。");
        if (storage == "region" && (NbtData.Number(root["xPos"]) != x || NbtData.Number(root["zPos"]) != z)) throw Invalid();
        return root;
    }
    private static BackendException Missing(int x, int z) => new("missing_chunk", $"选区包含未保存的区块 {x},{z}。");
    private static BackendException Invalid() => new("invalid_chunk", "Java 区块数据或调色板无效。");
}
