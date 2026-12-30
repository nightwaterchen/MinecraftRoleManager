using System.Buffers.Binary;
using fNbt;

namespace PlayerData.Core;

public sealed record BlockCell(NbtCompound State, NbtCompound? Extra = null, NbtCompound? Entity = null)
{
    public string Name => NbtData.Text(State["name"]) ?? NbtData.Text(State["Name"]) ?? "";
    public bool IsAir => Name is "minecraft:air" or "minecraft:cave_air" or "minecraft:void_air";
}

public interface IBlockReader { BlockCell Get(BlockPos p); }

public sealed class BedrockBlocks(WorldSnapshot world, int dimension) : IBlockReader
{
    private readonly Dictionary<(int, int, int), Layer[]> sections = [];
    private readonly Dictionary<(int, int), Dictionary<BlockPos, NbtCompound>> entities = [];
    private static readonly NbtCompound Air = new("") { new NbtString("name", "minecraft:air"), new NbtCompound("states"), new NbtInt("version", 18168865) };
    private sealed record Layer(NbtCompound[] Palette, int[] Indices);

    internal IEnumerable<(int Y, string[] Palette, int[] Indices)> MapSections(int x, int z, int low, int high)
    {
        if (world.Database.Get(Key(x,z,dimension,44)) is null && world.Database.Get(Key(x,z,dimension,118)) is null)
            yield break;
        for (var y = high; y >= low; y--)
        {
            var bytes = world.Database.Get(Key(x,z,dimension,47,y));
            if (bytes is null || Decode(bytes,y) is not [var layer, ..]) continue;
            yield return (y, layer.Palette.Select(p => NbtData.Text(p["name"])!).ToArray(), layer.Indices);
        }
    }

    public static byte[] Key(int x, int z, int dimension, byte kind, int? section = null)
    {
        var offset = dimension == 0 ? 8 : 12;
        var key = new byte[offset + (section.HasValue ? 2 : 1)];
        BinaryPrimitives.WriteInt32LittleEndian(key, x); BinaryPrimitives.WriteInt32LittleEndian(key.AsSpan(4), z);
        if (dimension != 0) BinaryPrimitives.WriteInt32LittleEndian(key.AsSpan(8), dimension);
        key[offset] = kind;
        if (section.HasValue) key[offset + 1] = unchecked((byte)section.Value);
        return key;
    }
    public BlockCell Get(BlockPos p)
    {
        var x = p.X >> 4; var z = p.Z >> 4; var y = p.Y >> 4;
        if (y < -128 || y > 127) throw new BackendException("invalid_bounds", "子区块高度超出存储范围。");
        if (!entities.TryGetValue((x, z), out var be))
        {
            if (world.Database.Get(Key(x, z, dimension, 44)) is null && world.Database.Get(Key(x, z, dimension, 118)) is null)
                throw new BackendException("missing_chunk", $"选区包含未保存的区块 {x},{z}，请先进入游戏加载或缩小选区。");
            if (world.Database.Get(Key(x, z, dimension, 48)) is not null) throw new BackendException("legacy_chunk", "选区包含旧版非调色板区块，请先由游戏升级存档副本。");
            be = [];
            if (world.Database.Get(Key(x, z, dimension, 49)) is byte[] bytes)
            {
                using var stream = new MemoryStream(bytes);
                while (stream.Position < stream.Length)
                {
                    var c = BedrockNbt.Read(stream);
                    int Coord(string n) => (int)(NbtData.Number(c[n]) ?? throw Invalid());
                    be.Add(new(Coord("x"), Coord("y"), Coord("z")), c);
                }
            }
            entities.Add((x, z), be);
        }
        if (!sections.TryGetValue((x, y, z), out var layers))
        {
            var bytes = world.Database.Get(Key(x, z, dimension, 47, y));
            layers = bytes is null ? [] : Decode(bytes, y); sections.Add((x, y, z), layers);
        }
        var index = (p.X & 15) * 256 + (p.Z & 15) * 16 + (p.Y & 15);
        NbtCompound State(int layer) => layers[layer].Palette[layers[layer].Indices[index]];
        return new(layers.Length == 0 ? Air : State(0), layers.Length > 1 ? State(1) : null, be.GetValueOrDefault(p));
    }
    private static Layer[] Decode(byte[] bytes, int y)
    {
        using var stream = new MemoryStream(bytes); using var reader = new BinaryReader(stream);
        var version = reader.ReadByte();
        if (version is not (1 or 8 or 9)) throw new BackendException("unsupported_subchunk", "不支持的基岩子区块格式：" + version);
        var count = version == 1 ? 1 : reader.ReadByte();
        if (count > 2) throw new BackendException("unsupported_layers", "结构文件只支持两个方块层，此区块含更多层。");
        if (version == 9 && reader.ReadSByte() != y) throw Invalid();
        var result = new Layer[count];
        for (var layer = 0; layer < count; layer++)
        {
            var header = reader.ReadByte(); var bits = header >> 1;
            if ((header & 1) != 0 || bits is not (0 or 1 or 2 or 3 or 4 or 5 or 6 or 8 or 16)) throw Invalid();
            var perWord = bits == 0 ? 0 : 32 / bits;
            var words = new uint[bits == 0 ? 0 : (4096 + perWord - 1) / perWord];
            for (var i = 0; i < words.Length; i++) words[i] = reader.ReadUInt32();
            var paletteCount = bits == 0 ? 1 : reader.ReadInt32();
            if (paletteCount <= 0 || paletteCount > 65536) throw Invalid();
            var palette = new NbtCompound[paletteCount];
            for (var i = 0; i < paletteCount; i++)
            {
                palette[i] = BedrockNbt.Read(stream);
                if (palette[i]["name"] is not NbtString || palette[i]["states"] is not NbtCompound)
                    throw new BackendException("legacy_palette", "方块使用旧元数据格式，请先由游戏升级存档副本。");
            }
            var indices = new int[4096];
            for (var i = 0; i < indices.Length; i++)
            {
                indices[i] = bits == 0 ? 0 : (int)((words[i / perWord] >> (i % perWord * bits)) & ((1u << bits) - 1));
                if (indices[i] >= paletteCount) throw Invalid();
            }
            result[layer] = new(palette, indices);
        }
        if (stream.Position != stream.Length) throw Invalid();
        return result;
    }
    private static BackendException Invalid() => new("invalid_chunk", "基岩区块数据不完整或方块调色板无效。");
}
