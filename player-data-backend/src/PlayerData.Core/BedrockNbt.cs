using System.Text;
using fNbt;

namespace PlayerData.Core;

// Bedrock writes some binary identifiers (for example storage keys) into TAG_String.
// Keep their bytes in a reversible textual token so normal NBT cloning and packages
// remain lossless. Valid text beginning with our reserved prefix is escaped too.
internal static class BedrockNbt
{
    private const string Prefix = "\uFDD0HBRAW:";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int Maximum = 128 * 1024 * 1024;
    public static NbtCompound Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, true);
        if (reader.ReadByte() != (byte)NbtTagType.Compound) throw Bad("根节点必须是 Compound。");
        var name = ReadString(reader);
        return (NbtCompound)ReadPayload(reader, NbtTagType.Compound, name, 0);
    }
    public static byte[] Write(NbtCompound tag)
    {
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
        writer.Write((byte)NbtTagType.Compound); WriteString(writer, tag.Name ?? ""); WritePayload(writer, tag, 0); return stream.ToArray();
    }
    private static string ReadString(BinaryReader reader)
    {
        var length = reader.ReadUInt16(); var bytes = Exact(reader, length);
        try { var value = Utf8.GetString(bytes); return value.StartsWith(Prefix, StringComparison.Ordinal) ? Prefix + "text:" + value : value; }
        catch (DecoderFallbackException) { return Prefix + "bytes:" + Convert.ToBase64String(bytes); }
    }
    private static void WriteString(BinaryWriter writer, string value)
    {
        byte[] bytes;
        if (value.StartsWith(Prefix + "bytes:", StringComparison.Ordinal)) bytes = Convert.FromBase64String(value[(Prefix.Length + 6)..]);
        else if (value.StartsWith(Prefix + "text:", StringComparison.Ordinal)) bytes = Utf8.GetBytes(value[(Prefix.Length + 5)..]);
        else bytes = Utf8.GetBytes(value);
        if (bytes.Length > ushort.MaxValue) throw Bad("字符串超过 Bedrock NBT 长度上限。");
        writer.Write((ushort)bytes.Length); writer.Write(bytes);
    }
    public static bool IsBinaryString(NbtTag tag) => tag is NbtString s && s.Value.StartsWith(Prefix + "bytes:", StringComparison.Ordinal);
    public static string BinaryStringBase64(NbtString tag) => tag.Value[(Prefix.Length + 6)..];
    private static byte[] Exact(BinaryReader reader, int length)
    {
        if (length < 0 || length > Maximum || reader.BaseStream.CanSeek && length > reader.BaseStream.Length - reader.BaseStream.Position) throw Bad("NBT 长度无效。");
        var result = reader.ReadBytes(length); if (result.Length != length) throw new EndOfStreamException(); return result;
    }
    private static int Count(BinaryReader reader, int width)
    {
        var count = reader.ReadInt32();
        if (count < 0 || (long)count * width > Maximum || reader.BaseStream.CanSeek && (long)count * width > reader.BaseStream.Length - reader.BaseStream.Position) throw Bad("NBT 数组长度无效。");
        return count;
    }
    private static NbtTag ReadPayload(BinaryReader r, NbtTagType type, string? name, int depth)
    {
        if (depth > 512) throw Bad("NBT 嵌套超过上限。");
        switch (type)
        {
            case NbtTagType.Byte: return new NbtByte(name, r.ReadByte());
            case NbtTagType.Short: return new NbtShort(name, r.ReadInt16());
            case NbtTagType.Int: return new NbtInt(name, r.ReadInt32());
            case NbtTagType.Long: return new NbtLong(name, r.ReadInt64());
            case NbtTagType.Float: return new NbtFloat(name, r.ReadSingle());
            case NbtTagType.Double: return new NbtDouble(name, r.ReadDouble());
            case NbtTagType.ByteArray: return new NbtByteArray(name, Exact(r, Count(r, 1)));
            case NbtTagType.String: return new NbtString(name, ReadString(r));
            case NbtTagType.List:
            {
                var childType = (NbtTagType)r.ReadByte(); var count = Count(r, 1);
                if (childType < NbtTagType.End || childType > NbtTagType.IntArray || childType == NbtTagType.End && count > 0) throw Bad("NBT 列表类型无效。");
                var list = new NbtList(name, childType);
                for (var i = 0; i < count; i++) list.Add(ReadPayload(r, childType, null, depth + 1)); return list;
            }
            case NbtTagType.Compound:
            {
                var compound = new NbtCompound(name);
                while (true)
                {
                    var childType = (NbtTagType)r.ReadByte(); if (childType == NbtTagType.End) return compound;
                    var childName = ReadString(r); if (compound.Contains(childName)) throw Bad("NBT 包含重复字段。");
                    compound.Add(ReadPayload(r, childType, childName, depth + 1));
                }
            }
            case NbtTagType.IntArray:
            {
                var values = new int[Count(r, 4)]; for (var i = 0; i < values.Length; i++) values[i] = r.ReadInt32(); return new NbtIntArray(name, values);
            }
            default: throw Bad("未知 NBT 标签类型。");
        }
    }
    private static void WritePayload(BinaryWriter w, NbtTag tag, int depth)
    {
        if (depth > 512) throw Bad("NBT 嵌套超过上限。");
        switch (tag)
        {
            case NbtByte t: w.Write(t.Value); break;
            case NbtShort t: w.Write(t.Value); break;
            case NbtInt t: w.Write(t.Value); break;
            case NbtLong t: w.Write(t.Value); break;
            case NbtFloat t: w.Write(t.Value); break;
            case NbtDouble t: w.Write(t.Value); break;
            case NbtString t: WriteString(w, t.Value); break;
            case NbtByteArray t: w.Write(t.Value.Length); w.Write(t.Value); break;
            case NbtIntArray t: w.Write(t.Value.Length); foreach (var v in t.Value) w.Write(v); break;
            case NbtList t: w.Write((byte)t.ListType); w.Write(t.Count); foreach (var v in t) WritePayload(w, v, depth + 1); break;
            case NbtCompound t:
                foreach (var v in t) { w.Write((byte)v.TagType); WriteString(w, v.Name!); WritePayload(w, v, depth + 1); } w.Write((byte)0); break;
            default: throw Bad("无法写入 NBT 标签类型。");
        }
    }
    private static BackendException Bad(string message) => new("invalid_nbt", message);
}
