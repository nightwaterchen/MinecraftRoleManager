using System.Runtime.InteropServices;
using System.Text;

namespace PlayerData.Core;

// Only open disposable snapshots. LevelDB may update its own metadata even during a read.
public sealed class BedrockDb : IDisposable
{
    private nint db;
    private readonly nint read;
    private readonly nint write;

    public BedrockDb(string path, bool create = false)
    {
        var options = Native.leveldb_options_create();
        try
        {
            Native.leveldb_options_set_create_if_missing(options, create ? (byte)1 : (byte)0);
            Native.leveldb_options_set_compression(options, 4); // Bedrock raw DEFLATE
            Native.leveldb_options_set_paranoid_checks(options, 1);
            nint error = 0;
            db = Native.leveldb_open(options, path, ref error);
            Check(error);
        }
        finally { Native.leveldb_options_destroy(options); }
        read = Native.leveldb_readoptions_create();
        Native.leveldb_readoptions_set_verify_checksums(read, 1);
        write = Native.leveldb_writeoptions_create();
        Native.leveldb_writeoptions_set_sync(write, 1);
    }

    public byte[]? Get(string key) => Get(Encoding.UTF8.GetBytes(key));
    public byte[]? Get(byte[] key)
    {
        nint error = 0;
        var ptr = Native.leveldb_get(db, read, key, (nuint)key.Length, out var size, ref error);
        Check(error);
        if (ptr == 0) return null;
        try { return Copy(ptr, size); } finally { Native.leveldb_free(ptr); }
    }
    public void Put(string key, byte[] value) => Put(Encoding.UTF8.GetBytes(key), value);
    public void Put(byte[] key, byte[] value)
    {
        nint error = 0;
        Native.leveldb_put(db, write, key, (nuint)key.Length, value, (nuint)value.Length, ref error);
        Check(error);
    }
    public IEnumerable<(byte[] Key, byte[] Value)> Records()
    {
        var iterator = Native.leveldb_create_iterator(db, read);
        try
        {
            Native.leveldb_iter_seek_to_first(iterator);
            while (Native.leveldb_iter_valid(iterator) != 0)
            {
                var key = Copy(Native.leveldb_iter_key(iterator, out var kl), kl);
                var value = Copy(Native.leveldb_iter_value(iterator, out var vl), vl);
                yield return (key, value);
                Native.leveldb_iter_next(iterator);
            }
            nint error = 0;
            Native.leveldb_iter_get_error(iterator, ref error);
            Check(error);
        }
        finally { Native.leveldb_iter_destroy(iterator); }
    }
    public IEnumerable<string> PlayerKeys()
    {
        if (Get("~local_player") is not null) yield return "~local_player";
        var prefix = Encoding.UTF8.GetBytes("player_");
        var iterator = Native.leveldb_create_iterator(db, read);
        try
        {
            Native.leveldb_iter_seek(iterator, prefix, (nuint)prefix.Length);
            while (Native.leveldb_iter_valid(iterator) != 0)
            {
                var key = Encoding.UTF8.GetString(Copy(Native.leveldb_iter_key(iterator, out var length), length));
                if (!key.StartsWith("player_", StringComparison.Ordinal)) break;
                yield return key;
                Native.leveldb_iter_next(iterator);
            }
            nint error = 0; Native.leveldb_iter_get_error(iterator, ref error); Check(error);
        }
        finally { Native.leveldb_iter_destroy(iterator); }
    }
    private static byte[] Copy(nint ptr, nuint size)
    {
        var result = new byte[checked((int)size)];
        Marshal.Copy(ptr, result, 0, result.Length);
        return result;
    }
    private static void Check(nint error)
    {
        if (error == 0) return;
        var message = Marshal.PtrToStringUTF8(error);
        Native.leveldb_free(error);
        throw new BackendException("database_error", "数据库读取或写入失败：" + message);
    }
    public void Dispose()
    {
        if (db == 0) return;
        Native.leveldb_close(db); db = 0;
        Native.leveldb_readoptions_destroy(read);
        Native.leveldb_writeoptions_destroy(write);
    }
    private static class Native
    {
        private const string Lib = "leveldb";
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern nint leveldb_options_create();
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_options_destroy(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_options_set_create_if_missing(nint p, byte value);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_options_set_paranoid_checks(nint p, byte value);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_options_set_compression(nint p, int value);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern nint leveldb_open(nint p, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, ref nint error);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_close(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern nint leveldb_readoptions_create();
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_readoptions_destroy(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_readoptions_set_verify_checksums(nint p, byte value);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern nint leveldb_writeoptions_create();
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_writeoptions_destroy(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_writeoptions_set_sync(nint p, byte value);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern nint leveldb_get(nint db, nint options, byte[] key, nuint length, out nuint size, ref nint error);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_put(nint db, nint options, byte[] key, nuint kl, byte[] value, nuint vl, ref nint error);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_free(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern nint leveldb_create_iterator(nint db, nint options);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_iter_destroy(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_iter_seek_to_first(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_iter_seek(nint p, byte[] key, nuint length);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern byte leveldb_iter_valid(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_iter_next(nint p);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern nint leveldb_iter_key(nint p, out nuint size);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern nint leveldb_iter_value(nint p, out nuint size);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void leveldb_iter_get_error(nint p, ref nint error);
    }
}
