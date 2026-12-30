using fNbt;

namespace PlayerData.Core;

// Minecraft SavedData belongs to the world. Never copy the source storage table or its access log.
internal sealed class JavaItemStorage(WorldSnapshot world)
{
    const string Storage = "sophisticatedbackpacks";
    readonly string folder = Path.Combine(world.Root, "data");
    Dictionary<string, NbtCompound>? index;
    public static bool IsReadError(Exception error) => error is BackendException or IOException or UnauthorizedAccessException
        or NbtFormatException or InvalidDataException or ArgumentException or OverflowException;

    NbtCompound? Read(string name)
    {
        var path = Path.Combine(folder, name + ".dat");
        if (!File.Exists(path)) return null;
        if (!WorldSnapshot.Overlaps(world.Root, path))
            throw new BackendException("linked_path", "物品数据文件位于存档之外。");
        var root = NbtData.Read(File.ReadAllBytes(path), Edition.Java);
        if (root["data"] is not NbtCompound || root["DataVersion"] is NbtInt version && version.Value > world.Info.DataVersion)
            throw new BackendException("invalid_item_data", $"{name}.dat 格式或版本异常。");
        return root;
    }

    static Dictionary<string, NbtCompound> Index(NbtCompound? table)
    {
        var entries = new Dictionary<string, NbtCompound>();
        if (table is null) return entries;
        if (NbtData.At(table, ["data", "backpackContents"]) is not NbtList rows)
            throw new BackendException("invalid_item_data", "背包内容表损坏。");
        foreach (var row in rows)
            if (row is not NbtCompound record || JavaItemData.BagKey(record["uuid"]) is not string key || !entries.TryAdd(key, record))
                throw new BackendException("invalid_item_data", "背包记录的编号无效或重复。");
        return entries;
    }

    public NbtCompound? Lookup(string key)
    {
        if (!JavaItemData.IsBag(key)) return Read(key);
        index ??= Index(Read(Storage));
        if (!index.TryGetValue(key, out var row)) return null;
        var copy = (NbtCompound)row.Clone();
        copy.Name = "";
        return copy;
    }

    public Action? Prepare(JavaItemData items, List<string> conflicts, List<string> warnings, List<Change> changes)
    {
        conflicts.AddRange(items.Problems.Distinct());
        if (items.Files.Count == 0 || items.Problems.Count > 0) return null;
        try
        {
            var occupied = new HashSet<string>();
            var previous = -1;
            var writes = new Dictionary<string, NbtCompound>();
            NbtCompound NewData() => new("") { new NbtInt("DataVersion", world.Info.DataVersion!.Value), new NbtCompound("data") };
            if (items.Bags.Any())
            {
                var table = Read(Storage);
                if (table is null)
                {
                    table = NewData();
                    var data = (NbtCompound)table["data"]!;
                    data.Add(new NbtList("backpackContents", NbtTagType.Compound));
                    data.Add(new NbtList("accessLogRecords", NbtTagType.Compound));
                }
                occupied.UnionWith(Index(table).Keys);
                writes.Add(Storage, table);
            }
            var maps = items.Files.Where(x => !JavaItemData.IsBag(x.Key)).ToArray();
            if (maps.Length > 0)
            {
                var counts = Read("idcounts") ?? NewData();
                if (NbtData.At(counts, ["data", "map"]) is { } counter)
                {
                    if (counter is not NbtInt { Value: >= -1 } number)
                        throw new BackendException("invalid_item_data", "地图计数器 idcounts.dat 无效。");
                    previous = number.Value;
                }
                if (Directory.Exists(folder))
                {
                    if (!WorldSnapshot.Overlaps(world.Root, folder)) throw new BackendException("linked_path", "地图目录位于存档之外。");
                    foreach (var file in Directory.EnumerateFiles(folder, "*map_*.dat"))
                        previous = Math.Max(previous, JavaItemData.MapId(Path.GetFileNameWithoutExtension(file).ToLowerInvariant()));
                }
                writes.Add("idcounts", counts);
                if (maps.Any(m => NbtData.Number(NbtData.At(m.Value, ["data", "locked"])) != 1))
                    warnings.Add("已保留地图图像和原锁定状态。未锁定的地图在新世界使用时可能更新。");
            }

            items.Remap(occupied, previous, changes);
            if (maps.Length > 0)
            {
                foreach (var (key, value) in items.Files.Where(x => !JavaItemData.IsBag(x.Key))) writes.Add(key, value);
                NbtData.Set(writes["idcounts"], ["data", "map"], new NbtInt(items.Files.Keys.Max(JavaItemData.MapId)));
            }
            return () =>
            {
                if (world.ReadOnly) throw new InvalidOperationException("不能修改原存档。");
                // PortableHouses may have rekeyed a capsule inside a bag after the map IDs were resolved.
                if (writes.TryGetValue(Storage, out var storage))
                {
                    var rows = (NbtList)NbtData.At(storage, ["data", "backpackContents"])!;
                    if (rows.Count == 0) rows.ListType = NbtTagType.Compound;
                    foreach (var record in items.Bags)
                    {
                        var copy = (NbtCompound)record.Clone(); copy.Name = null; rows.Add(copy);
                    }
                }
                Directory.CreateDirectory(folder);
                foreach (var (name, data) in writes)
                {
                    var path = Path.Combine(folder, name + ".dat");
                    using (var file = new FileStream(path, JavaItemData.MapId(name) >= 0 ? FileMode.CreateNew : FileMode.Create, FileAccess.Write))
                        file.Write(NbtData.Write(data, Edition.Java, NbtCompression.GZip));
                    if (!NbtData.Equal(Read(name), data)) throw new BackendException("verification_failed", $"回读 {name}.dat 不一致。");
                }
            };
        }
        catch (Exception error) when (IsReadError(error))
        {
            conflicts.Add("无法合并目标世界的背包或地图数据。" + error.Message);
            return null;
        }
    }
}
