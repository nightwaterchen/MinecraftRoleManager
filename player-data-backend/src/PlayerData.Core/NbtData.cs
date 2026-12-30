using System.Globalization;
using System.IO.Compression;
using fNbt;

namespace PlayerData.Core;

public static class NbtData
{
    public static NbtFlavor Flavor(Edition edition) => edition == Edition.Java ? NbtFlavor.Java : NbtFlavor.Bedrock;
    public static NbtCompound Read(byte[] bytes, Edition edition, NbtCompression compression = NbtCompression.AutoDetect)
    {
        if (edition == Edition.Bedrock)
        {
            using var raw = new MemoryStream(bytes);
            var actual = compression == NbtCompression.AutoDetect ? bytes.Length > 1 && bytes[0] == 31 && bytes[1] == 139 ? NbtCompression.GZip : bytes.Length > 1 && bytes[0] == 120 ? NbtCompression.ZLib : NbtCompression.None : compression;
            using Stream stream = actual switch { NbtCompression.None => raw, NbtCompression.GZip => new GZipStream(raw, CompressionMode.Decompress), NbtCompression.ZLib => new ZLibStream(raw, CompressionMode.Decompress), _ => throw new BackendException("invalid_compression", "不支持此 NBT 压缩类型。") };
            var result = BedrockNbt.Read(stream);
            if (stream.ReadByte() != -1) throw new BackendException("invalid_nbt", "NBT 根节点之后存在多余数据。");
            return result;
        }
        var file = new NbtFile(Flavor(edition));
        file.LoadFromBuffer(bytes, 0, bytes.Length, compression);
        return file.RootTag;
    }
    public static byte[] Write(NbtCompound root, Edition edition, NbtCompression compression = NbtCompression.None)
    {
        if (edition != Edition.Bedrock) return new NbtFile((NbtCompound)root.Clone(), Flavor(edition)).SaveToBuffer(compression);
        var bytes = BedrockNbt.Write(root); if (compression == NbtCompression.None) return bytes;
        using var output = new MemoryStream();
        using (Stream compressed = compression switch { NbtCompression.GZip => new GZipStream(output, CompressionLevel.Optimal, true), NbtCompression.ZLib => new ZLibStream(output, CompressionLevel.Optimal, true), _ => throw new BackendException("invalid_compression", "不支持此 NBT 压缩类型。") }) compressed.Write(bytes);
        return output.ToArray();
    }

    public static NbtTag? At(NbtTag root, IReadOnlyList<string> path)
    {
        NbtTag? tag = root;
        foreach (var part in path)
        {
            tag = tag switch
            {
                NbtCompound c => c[part],
                NbtList l when int.TryParse(part, out var i) && i >= 0 && i < l.Count => l[i],
                _ => null
            };
            if (tag is null) return null;
        }
        return tag;
    }

    public static void Set(NbtCompound root, string[] path, NbtTag? value, bool allowAdd = true)
    {
        if (path.Length == 0) throw new BackendException("invalid_path", "不能替换整个玩家根节点。");
        var parent = At(root, path[..^1]) ?? throw new BackendException("missing_path", "路径不存在：" + string.Join('/', path));
        var leaf = path[^1];
        if (parent is NbtCompound compound)
        {
            if (!allowAdd && compound[leaf] is null) throw new BackendException("missing_path", "字段不存在：" + leaf);
            compound.Remove(leaf);
            if (value is not null) { var copy = (NbtTag)value.Clone(); copy.Name = leaf; compound.Add(copy); }
        }
        else if (parent is NbtList list && int.TryParse(leaf, out var index) && index >= 0 && index < list.Count)
        {
            if (value is null) list.RemoveAt(index);
            else { var copy = (NbtTag)value.Clone(); copy.Name = null; list[index] = copy; }
        }
        else throw new BackendException("invalid_path", "路径必须指向已有列表元素或复合标签字段。");
    }

    public static NbtCompound ApplyEdits(NbtCompound original, EditOperation[] edits)
    {
        var result = (NbtCompound)original.Clone();
        foreach (var edit in edits)
        {
            var current = At(result, edit.Path);
            switch (edit.Op)
            {
                case "set":
                    if (current is null) throw new BackendException("missing_path", "set 只修改已有字段。");
                    var replacement = NbtTag.ParseSnbt(edit.Snbt ?? throw new BackendException("missing_value", "缺少 snbt。"));
                    if (replacement.TagType != current.TagType) throw new BackendException("type_mismatch", "set 必须保持原 NBT 类型；例如 Byte 使用 16b。");
                    Set(result, edit.Path, replacement, false);
                    break;
                case "add":
                    if (current is not null) throw new BackendException("already_exists", "add 不能覆盖已有字段。");
                    Set(result, edit.Path, NbtTag.ParseSnbt(edit.Snbt ?? throw new BackendException("missing_value", "缺少 snbt。")));
                    break;
                case "remove":
                    if (current is null) throw new BackendException("missing_path", "待删除字段不存在。");
                    Set(result, edit.Path, null);
                    break;
                default: throw new BackendException("invalid_operation", "只支持 set、add、remove。");
            }
        }
        return result;
    }

    public static bool Equal(NbtTag? a, NbtTag? b)
    {
        if (a is null || b is null) return a is null && b is null;
        if (a.TagType != b.TagType) return false;
        // A structure has four ints per placed block (x, y, z, palette index).
        if (a is NbtInt ai && b is NbtInt bi) return ai.Value == bi.Value;
        if (a is NbtCompound ac && b is NbtCompound bc)
            return ac.Count == bc.Count && ac.All(x => Equal(x, bc[x.Name!]));
        if (a is NbtList al && b is NbtList bl)
            return al.ListType == bl.ListType && al.Count == bl.Count && al.Zip(bl).All(x => Equal(x.First, x.Second));
        return a.ToSnbt() == b.ToSnbt();
    }

    public static object View(NbtTag tag) => tag switch
    {
        NbtCompound c => new { type = "compound", children = c.ToDictionary(x => x.Name!, View) },
        NbtList l => new { type = "list", elementType = l.ListType.ToString(), children = l.Select(View).ToArray() },
        NbtString s when BedrockNbt.IsBinaryString(s) => new { type = "String", encoding = "opaque-bytes", base64 = BedrockNbt.BinaryStringBase64(s), snbt = s.ToSnbt() },
        _ => (object)new { type = tag.TagType.ToString(), snbt = tag.ToSnbt() }
    };

    public static long? Number(NbtTag? tag) => tag switch
    {
        NbtByte b => b.Value, NbtShort s => s.Value, NbtInt i => i.Value, NbtLong l => l.Value, _ => null
    };

    public static string? Text(NbtTag? tag) => tag is NbtString s ? s.Value : null;
    public static string Index(int index) => index.ToString(CultureInfo.InvariantCulture);
}
