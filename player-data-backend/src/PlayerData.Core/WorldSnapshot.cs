using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using fNbt;

namespace PlayerData.Core;

public sealed class WorldSnapshot : IDisposable
{
    private readonly string temporaryRoot;
    private readonly bool stagedBesideOutput;
    private FileStream? heldLock;
    public string Root { get; private set; }
    public WorldInfo Info { get; private set; } = null!;
    internal bool ReadOnly { get; private set; }
    internal NbtCompound? Registries => NbtData.At(level, ["fml", "Registries"]) as NbtCompound;
    private NbtCompound level = null!;
    private BedrockDb? database;
    internal BedrockDb Database => database ?? throw new BackendException("wrong_edition", "此操作需要基岩版数据库。");

    // The folder itself is created only by the copy, after the input has passed its checks.
    private WorldSnapshot(string? stagingFor)
    {
        stagedBesideOutput = stagingFor is not null;
        temporaryRoot = stagingFor is null ? Path.Combine(Path.GetTempPath(), "PlayerDataBackend", Guid.NewGuid().ToString("N"))
            : Path.GetFullPath(stagingFor) + PartialMarker + Guid.NewGuid().ToString("N");
        Root = temporaryRoot;
    }
    internal const string PartialMarker = ".partial-";

    // readOnly: a Java folder is read in place while its session.lock is held, so large worlds are never copied.
    // stagingFor: a Java folder is copied beside that output, so publishing is a rename on the output's drive rather than a second copy.
    // Bedrock stays under %TEMP%: the pinned LevelDB opens files through ANSI APIs and cannot reach non-ASCII output paths.
    public static WorldSnapshot Open(string input, bool full = false, bool readOnly = false, string? stagingFor = null,
        bool deferJavaCopy = false)
    {
        input = Path.GetFullPath(input);
        if (readOnly && stagingFor is not null) throw new ArgumentException("A read-only snapshot has no output.", nameof(stagingFor));
        var javaFolder = Directory.Exists(input) && !Directory.Exists(Path.Combine(input, "db"));
        var world = new WorldSnapshot(javaFolder ? stagingFor : null);
        try
        {
            if (Directory.Exists(input))
            {
                if (!File.Exists(Path.Combine(input, "level.dat")))
                    throw new BackendException("not_world", "请选择含 level.dat 的存档目录。");
                if (javaFolder && (readOnly || deferJavaCopy))
                {
                    world.heldLock = LockSource(input); world.Root = input; world.ReadOnly = true;
                }
                else
                {
                    using var sourceLock = LockSource(input);
                    // A Bedrock folder never opens its original LevelDB. Include the local house catalog and
                    // structures in the small snapshot, just as when opening an exported .mcworld.
                    var houses = Path.Combine("behavior_packs", "housebridge");
                    bool HousePath(string relative) => !javaFolder && (relative.Equals(houses, StringComparison.OrdinalIgnoreCase)
                        || relative.StartsWith(houses + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
                    CopyDirectory(input, world.Root, relative => full || IsPlayerFile(relative) || HousePath(relative),
                        full ? null : relative => relative is "playerdata" or "db" || !javaFolder &&
                            (relative.Equals("behavior_packs", StringComparison.OrdinalIgnoreCase) || HousePath(relative)));
                }
            }
            else if (File.Exists(input))
            {
                using var zip = ZipFile.OpenRead(input);
                Directory.CreateDirectory(world.Root);
                foreach (var entry in zip.Entries)
                {
                    var path = SafeChild(world.Root, entry.FullName);
                    if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) { Directory.CreateDirectory(path); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var source = entry.Open();
                    using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                    source.CopyTo(target);
                }
                if (!File.Exists(Path.Combine(world.Root, "level.dat")))
                {
                    var roots = Directory.GetFiles(world.Root, "level.dat", SearchOption.AllDirectories);
                    if (roots.Length != 1) throw new BackendException("ambiguous_world", "压缩包必须只包含一个存档，请单独选择需要的世界。");
                    world.Root = Path.GetDirectoryName(roots[0])!;
                }
            }
            else throw new BackendException("not_found", "存档路径不存在。");
            world.Load();
            return world;
        }
        catch { world.Dispose(); throw; }
    }

    // Keep the same session lock from reading the original player until the copy is complete.
    // A failed package write never starts copying the Java region files.
    internal void StageAfterBackup()
    {
        if (!ReadOnly || !stagedBesideOutput) throw new InvalidOperationException("Expected a deferred Java directory copy.");
        CopyDirectory(Root, temporaryRoot, _ => true);
        Root = temporaryRoot;
        ReadOnly = false;
        heldLock?.Dispose();
        heldLock = null;
    }

    private static bool IsPlayerFile(string relative)
        => relative == "level.dat" || relative == "levelname.txt" || relative.StartsWith("playerdata" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
           || relative.StartsWith("db" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static FileStream? LockSource(string input)
    {
        var path = Path.Combine(input, Directory.Exists(Path.Combine(input, "db")) ? "db/LOCK" : "session.lock");
        if (!File.Exists(path)) return null;
        try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None); }
        catch (IOException) { throw new BackendException("world_in_use", "存档正在使用中，请退出该世界或关闭服务器后重试。"); }
    }

    internal static (NbtCompound Level, WorldInfo Info) ReadBedrockLevel(byte[] bytes)
    {
        if (bytes.Length < 8 || BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4, 4)) != bytes.Length - 8)
            throw new BackendException("invalid_level", "基岩版 level.dat 头部或长度不正确。");
        var metadata = NbtData.Read(bytes[8..], Edition.Bedrock, NbtCompression.None);
        var version = metadata["lastOpenedWithVersion"] is NbtList list ? string.Join('.', list.Select(x => NbtData.Number(x))) : "unknown";
        return (metadata, new WorldInfo(NbtData.Text(metadata["LevelName"]) ?? "未命名世界", Edition.Bedrock, version, null));
    }

    private void Load()
    {
        var bytes = File.ReadAllBytes(Path.Combine(Root, "level.dat"));
        if (Directory.Exists(Path.Combine(Root, "db")))
        {
            (level, Info) = ReadBedrockLevel(bytes);
            var header = new byte[8];
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "db")))
            {
                using var stream = File.OpenRead(file);
                if (stream.Read(header) == 8 && header.SequenceEqual(new byte[] { 0, 0, 0, 0, 252, 185, 207, 155 }))
                    throw new BackendException("encrypted_world", "此世界的数据库受加密保护；当前后端支持普通未加密存档，不会尝试写入受保护数据。");
            }
            database = new BedrockDb(Path.Combine(Root, "db"));
        }
        else
        {
            level = NbtData.Read(bytes, Edition.Java);
            var data = level["Data"] as NbtCompound ?? throw new BackendException("invalid_level", "Java 存档缺少 Data 节点。");
            var version = NbtData.Text((data["Version"] as NbtCompound)?["Name"]) ?? "unknown";
            Info = new WorldInfo(NbtData.Text(data["LevelName"]) ?? "未命名世界", Edition.Java, version, (int?)NbtData.Number(data["DataVersion"]));
        }
    }

    public PlayerInfo[] Players()
    {
        if (Info.Edition == Edition.Bedrock)
            return database!.PlayerKeys().Select(k => new PlayerInfo(k, "db/" + k, null)).ToArray();
        var players = new List<PlayerInfo>();
        var local = (level["Data"] as NbtCompound)?["Player"] as NbtCompound;
        var localUuid = local is null ? null : Uuid(local);
        if (local is not null) players.Add(new PlayerInfo("local", "level.dat/Data/Player", localUuid));
        var directory = Path.Combine(Root, "playerdata");
        if (Directory.Exists(directory))
            foreach (var file in Directory.EnumerateFiles(directory, "*.dat"))
            {
                var id = Path.GetFileNameWithoutExtension(file);
                if (Guid.TryParse(id, out _) && !string.Equals(id, localUuid, StringComparison.OrdinalIgnoreCase))
                    players.Add(new PlayerInfo(id, "playerdata/" + id + ".dat", id));
            }
        return players.ToArray();
    }

    internal object? Respawn(NbtCompound? player)
    {
        // A saved bed/anchor is a navigation aid, not proof that a house belongs to this player.
        var levelData = Info.Edition == Edition.Java ? level["Data"] as NbtCompound : level;
        foreach (var tag in new[] { player, levelData })
        {
            if (tag is null) continue;
            var personal = tag == player;
            var dimension = NbtData.Text(tag["SpawnDimension"]) ??
                (NbtData.Number(tag["SpawnDimension"]) switch { 1 => "minecraft:the_nether", 2 => "minecraft:the_end", _ => "minecraft:overworld" });
            if (tag["respawn"] is NbtCompound respawn && respawn["pos"] is NbtIntArray { Value.Length: 3 } pos)
                return new { x = pos.Value[0], y = pos.Value[1], z = pos.Value[2], dimension = NbtData.Text(respawn["dimension"]) ?? dimension, personal };
            if (NbtData.Number(tag["SpawnX"]) is long x && NbtData.Number(tag["SpawnY"]) is long y && NbtData.Number(tag["SpawnZ"]) is long z &&
                x is >= -30000000 and <= 30000000 && z is >= -30000000 and <= 30000000 && y is >= -2048 and <= 2047)
                return new { x, y, z, dimension, personal };
        }
        return null;
    }

    public NbtCompound ReadPlayer(string id)
    {
        if (!Players().Any(p => p.Id == id)) throw new BackendException("player_not_found", "未发现指定玩家，请从 inspect 的玩家列表中选择。");
        if (Info.Edition == Edition.Bedrock)
            return NbtData.Read(database!.Get(id)!, Edition.Bedrock, NbtCompression.None);
        if (id == "local") return (NbtCompound)((NbtCompound)level["Data"]!)["Player"]!.Clone();
        return NbtData.Read(File.ReadAllBytes(Path.Combine(Root, "playerdata", id + ".dat")), Edition.Java);
    }

    public void WritePlayer(string id, NbtCompound player)
    {
        if (ReadOnly) throw new InvalidOperationException("Read-only snapshots point at the original world.");
        _ = ReadPlayer(id);
        if (Info.Edition == Edition.Bedrock) database!.Put(id, NbtData.Write(player, Edition.Bedrock));
        else
        {
            var data = (NbtCompound)level["Data"]!;
            var local = data["Player"] as NbtCompound;
            var localUuid = local is null ? null : Uuid(local);
            if (id == "local" || string.Equals(localUuid, id, StringComparison.OrdinalIgnoreCase))
            {
                NbtData.Set(level, ["Data", "Player"], player);
                File.WriteAllBytes(Path.Combine(Root, "level.dat"), NbtData.Write(level, Edition.Java, NbtCompression.GZip));
            }
            var fileId = id == "local" ? localUuid : id;
            if (fileId is not null)
            {
                var path = Path.Combine(Root, "playerdata", fileId + ".dat");
                if (id != "local" || File.Exists(path))
                {
                    // The single-player level.dat record is authoritative; mirror it without leaking its root name.
                    var copy = (NbtCompound)player.Clone(); copy.Name = "";
                    File.WriteAllBytes(path, NbtData.Write(copy, Edition.Java, NbtCompression.GZip));
                }
            }
        }
        if (Info.Edition == Edition.Bedrock) { database!.Dispose(); database = new BedrockDb(Path.Combine(Root, "db")); }
        else level = NbtData.Read(File.ReadAllBytes(Path.Combine(Root, "level.dat")), Edition.Java);
        if (!NbtData.Equal(ReadPlayer(id), player)) throw new BackendException("verification_failed", "玩家写入后的回读结果不一致，未输出世界。");
    }

    public static string? Uuid(NbtCompound player)
    {
        if (player["UUID"] is NbtIntArray array && array.Value.Length == 4)
            return Guid.ParseExact(string.Concat(array.Value.Select(x => unchecked((uint)x).ToString("x8"))), "N").ToString();
        if (player["UUIDMost"] is NbtLong most && player["UUIDLeast"] is NbtLong least)
            return Guid.ParseExact(unchecked((ulong)most.Value).ToString("x16") + unchecked((ulong)least.Value).ToString("x16"), "N").ToString();
        return null;
    }

    public void Publish(string output)
    {
        if (ReadOnly) throw new InvalidOperationException("Read-only snapshots point at the original world.");
        output = Path.GetFullPath(output);
        EnsureNewOutput(output);
        database?.Dispose(); database = null;
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var staging = output + ".partial-" + Guid.NewGuid().ToString("N");
        var archive = Path.GetExtension(output).Equals(".zip", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(output).Equals(".mcworld", StringComparison.OrdinalIgnoreCase);
        try
        {
            if (archive) { ZipFile.CreateFromDirectory(Root, staging, CompressionLevel.Fastest, false); File.Move(staging, output); }
            else if (stagedBesideOutput && Root == temporaryRoot) Directory.Move(temporaryRoot, output);
            else { CopyDirectory(Root, staging, _ => true); Directory.Move(staging, output); }
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    public static void EnsureNewOutput(string output)
    {
        if (File.Exists(output) || Directory.Exists(output)) throw new BackendException("output_exists", "输出路径已经存在，请指定新路径。");
        for (var parent = Directory.GetParent(FinalPath(output)); parent is not null; parent = parent.Parent)
            if (File.Exists(Path.Combine(parent.FullName, "level.dat")))
                throw new BackendException("invalid_output", "输出位置在已有世界内，请另选存档目录外的位置。");
    }

    // Compares resolved paths so a junction, symlink, subst drive or 8.3 name cannot place the output inside the source world.
    internal static bool Overlaps(string source, string output)
    {
        var s = FinalPath(source).TrimEnd(Path.DirectorySeparatorChar); var o = FinalPath(output).TrimEnd(Path.DirectorySeparatorChar);
        return o.Equals(s, StringComparison.OrdinalIgnoreCase) || o.StartsWith(s + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    internal static string FinalPath(string path)
    {
        var full = Path.GetFullPath(path); var existing = full; var missing = new Stack<string>();
        while (!Directory.Exists(existing) && !File.Exists(existing))
        {
            var parent = Path.GetDirectoryName(existing); if (parent is null) return full;
            missing.Push(Path.GetFileName(existing)); existing = parent;
        }
        if (!OperatingSystem.IsWindows()) return full;
        using var handle = CreateFileW(existing, 0, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, 0x02000000 /* FILE_FLAG_BACKUP_SEMANTICS */, 0);
        if (handle.IsInvalid) return full;
        var buffer = new char[32768];
        var length = GetFinalPathNameByHandleW(handle, buffer, buffer.Length, 0);
        if (length == 0 || length >= buffer.Length) return full;
        var resolved = new string(buffer, 0, (int)length);
        resolved = resolved.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + resolved[8..] : resolved.StartsWith(@"\\?\", StringComparison.Ordinal) ? resolved[4..] : resolved;
        return missing.Aggregate(resolved, Path.Combine);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle file, [System.Runtime.InteropServices.Out] char[] path, int length, uint flags);

    public static string SafeChild(string root, string relative)
    {
        var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new BackendException("unsafe_archive", "压缩包包含越界路径。");
        return path;
    }

    internal static void CopyDirectory(string source, string destination, Func<string, bool> include, Func<string, bool>? includeDirectory = null)
    {
        Directory.CreateDirectory(destination);
        Copy(source);
        void Copy(string current)
        {
            foreach (var item in new DirectoryInfo(current).EnumerateFileSystemInfos())
            {
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new BackendException("linked_path", "存档包含链接目录或文件，请提供普通存档副本。");
                var relative = Path.GetRelativePath(source, item.FullName);
                if (relative == "session.lock" || relative == Path.Combine("db", "LOCK")) continue;
                if (item is DirectoryInfo)
                {
                    if (includeDirectory is null || includeDirectory(relative))
                    { Directory.CreateDirectory(SafeChild(destination, relative)); Copy(item.FullName); }
                }
                else if (include(relative))
                {
                    var target = SafeChild(destination, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(item.FullName, target, false);
                }
            }
        }
    }

    public void Dispose()
    {
        database?.Dispose(); database = null;
        heldLock?.Dispose(); heldLock = null;
        // Only this snapshot's own staging folder is ever removed; after a beside-output publish it has already become the output.
        var allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "PlayerDataBackend")) + Path.DirectorySeparatorChar;
        if ((stagedBesideOutput || Path.GetFullPath(temporaryRoot).StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) && Directory.Exists(temporaryRoot))
            Directory.Delete(temporaryRoot, true);
    }
}
