using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using fNbt;

namespace PlayerData.Core;

// Tracks references on the specific stacks selected for export, editing or import.
// References point into the incoming copy only. A shared map is rewritten once, at every use.
internal sealed class JavaItemData(WorldInfo world, Func<string, NbtCompound?> load)
{
    readonly Dictionary<string, List<NbtTag>> refs = [];
    public Dictionary<string, NbtCompound> Files { get; } = [];
    public List<string> Problems { get; } = [];
    public IEnumerable<NbtCompound> Bags => Files.Where(x => IsBag(x.Key)).Select(x => x.Value);
    public ItemFile[]? Index => Files.Count == 0 ? null : Files.Select(x => new ItemFile(x.Key, Stacks(x.Value))).ToArray();
    public static bool Supported(WorldInfo source) => source.Edition == Edition.Java && source.DataVersion is 3465 or 3955;
    public static bool IsBag(string key) => key.StartsWith("backpack_", StringComparison.Ordinal);
    public static string? BagKey(NbtTag? uuid) => uuid is NbtIntArray { Value.Length: 4 } ints
        ? "backpack_" + string.Concat(ints.Value.Select(i => i.ToString("x8"))) : null;
    // Twilight Forest keeps its own files, but allocates numbers from the vanilla map counter.
    public static int MapId(string key)
    {
        var split = key.IndexOf('_');
        return split >= 0 && key[..split] is "map" or "magicmap" or "mazemap" &&
            int.TryParse(key.AsSpan(split + 1), out var id) && id >= 0 && key[(split + 1)..] == id.ToString() ? id : -1;
    }
    public static string? MapType(string id, WorldInfo source) => id switch
    {
        "minecraft:filled_map" => "map",
        "twilightforest:filled_magic_map" when source.DataVersion == 3465 => "magicmap",
        "twilightforest:filled_maze_map" or "twilightforest:filled_ore_map" when source.DataVersion == 3465 => "mazemap",
        _ => null
    };
    static int Stacks(NbtCompound file) => (NbtData.At(file, ["contents", "inventory", "Items"]) as NbtList)?.Count ?? 0;
    public static bool IsBackpack(string id) => id.StartsWith("sophisticatedbackpacks:", StringComparison.Ordinal)
        && id.EndsWith("backpack", StringComparison.Ordinal);

    internal static void EnsureConvertible(PlayerPackage source)
    {
        var legacyWorld = source.Manifest.Source with { DataVersion = 3465 };
        if (source.ItemData is { Count: > 0 } || source.Manifest.ItemFiles is { Length: > 0 } ||
            PortableHouses.Compounds(source.Player).Any(item =>
                NbtData.Text(item["id"]) is string id &&
                (MapType(id, legacyWorld) is not null ||
                 IsBackpack(id) && (NbtData.At(item, ["tag", "contentsUuid"]) is not null ||
                                    NbtData.At(item, ["components", "sophisticatedcore:storage_uuid"]) is not null))))
            throw new BackendException("item_data_version", "地图或模组背包依赖原世界的存档数据。请先把这些物品存入原版本仓库，再切换版本。原草稿已保留。");
    }

    public static object? Describe(PlayerPackage package, NbtTag item)
    {
        var items = FromPackage(package.Manifest.Source, package.ItemData);
        var roots = new List<NbtCompound>();
        PortableHouses.Walk([item], Edition.Java, items, link =>
        {
            var structure = package.Structures?.GetValueOrDefault(link.Key);
            if (structure is not null) roots.AddRange(StructureRoots(structure));
            return structure;
        });
        if (items.Files.Count == 0 && items.Problems.Count == 0) return null;
        var stacks = new List<StoredItem>();
        foreach (var bag in items.Bags)
            if (NbtData.At(bag, ["contents", "inventory", "Items"]) is NbtList list)
                foreach (var stack in list.OfType<NbtCompound>())
                    if (NbtData.Text(stack["id"]) is { } id)
                        stacks.Add(new(id, (int)(NbtData.Number(stack["realCount"] ?? stack["count"] ?? stack["Count"]) ?? 1)));
        var ids = roots.Concat(items.Bags).SelectMany(PortableHouses.Compounds)
            .Where(c => c["count"] is not null || c["Count"] is not null || c["Slot"] is not null)
            .Select(c => NbtData.Text(c["id"])).OfType<string>().Where(id => !id.StartsWith("minecraft:", StringComparison.Ordinal)).Distinct();
        return new { backpacks = items.Bags.Count(), stacks, maps = items.Files.Keys.Select(MapId).Where(i => i >= 0), ids, items.Problems };
    }

    public static JavaItemData FromPackage(WorldInfo info, Dictionary<string, NbtCompound>? files, bool clone = false)
        => new(info, key => files?.GetValueOrDefault(key) is { } file ? clone ? (NbtCompound)file.Clone() : file : null);

    public static IEnumerable<NbtCompound> StructureRoots(NbtCompound structure)
    {
        if (NbtData.At(structure, ["structure", "palette", "default", "block_position_data"]) is NbtCompound blocks)
            yield return blocks;
        foreach (var name in new[] { "blocks", "entities" })
            if (structure[name] is NbtList nodes)
                foreach (var node in nodes.OfType<NbtCompound>())
                    if (node["nbt"] is NbtCompound data) yield return data;
    }

    public void Scan(IEnumerable<NbtTag> roots)
    {
        if (world.Edition != Edition.Java) return;
        var legacyWorld = world with { DataVersion = 3465 };
        var pending = new Queue<NbtTag>(roots);
        while (pending.TryDequeue(out var root))
            foreach (var item in PortableHouses.Compounds(root))
            {
                if (item["id"] is not NbtString id) continue;
                var modern = world.DataVersion == 3955;
                var tags = item[modern ? "components" : "tag"] as NbtCompound;
                var otherTags = item[modern ? "tag" : "components"] as NbtCompound;
                var backpack = IsBackpack(id.Value);
                var map = MapType(id.Value, legacyWorld) is not null;
                if ((backpack && tags?[modern ? "sophisticatedcore:storage_uuid" : "contentsUuid"] is null &&
                     otherTags?[modern ? "contentsUuid" : "sophisticatedcore:storage_uuid"] is not null) ||
                    (map && tags?[modern ? "minecraft:map_id" : "map"] is null &&
                     otherTags?[modern ? "map" : "minecraft:map_id"] is not null))
                {
                    Problems.Add($"物品 {id.Value} 的世界数据引用与角色版本不符，请使用原版本角色包或从源世界重新导出。");
                    continue;
                }
                if (!Supported(world))
                {
                    if (map || backpack && tags?["contentsUuid"] is not null)
                        Problems.Add($"物品 {id.Value} 含有当前版本尚不支持迁移的世界数据引用，请按原版本重新导出或移除该物品。");
                    continue;
                }
                string? key;
                NbtTag? reference;
                if (MapType(id.Value, world) is string type)
                {
                    reference = tags?[modern ? "minecraft:map_id" : "map"];
                    key = reference is NbtInt { Value: >= 0 } number ? type + "_" + number.Value : null;
                }
                else if (IsBackpack(id.Value))
                {
                    reference = tags?[modern ? "sophisticatedcore:storage_uuid" : "contentsUuid"];
                    if (reference is null) continue; // A newly crafted backpack has no storage until first opened.
                    key = BagKey(reference);
                }
                else continue;
                if (key is null)
                {
                    Problems.Add($"物品 {id.Value} 的数据编号无效，请在游戏中检查后重新导出。");
                    continue;
                }
                if (refs.TryGetValue(key, out var links)) { links.Add(reference!); continue; }
                refs.Add(key, [reference!]);
                NbtCompound? file;
                try { file = load(key); }
                catch (Exception e) when (JavaItemStorage.IsReadError(e))
                {
                    Problems.Add($"无法读取{Label(key)}，请检查世界数据后重新导出。{e.Message}");
                    continue;
                }
                if (file is null || !ValidFile(key, file, world))
                {
                    Problems.Add($"缺少有效的{Label(key)}，请从源世界重新导出，或取消迁移该物品。");
                    continue;
                }
                Files.Add(key, file);
                if (IsBag(key)) pending.Enqueue(file);
            }
    }

    static string Label(string key) => key[..key.IndexOf('_')] switch
    {
        "backpack" => "背包内容 " + key[9..17],
        "magicmap" => "魔法地图 #" + MapId(key),
        "mazemap" => "迷宫或矿石地图 #" + MapId(key),
        _ => "地图 #" + MapId(key)
    };
    static bool ValidFile(string key, NbtCompound file, WorldInfo source)
    {
        if (!IsBag(key)) return MapId(key) >= 0 && NbtData.At(file, ["data", "colors"]) is NbtByteArray { Value.Length: 16384 }
            && (file["DataVersion"] is null || file["DataVersion"] is NbtInt version && version.Value <= source.DataVersion);
        if (BagKey(file["uuid"]) != key || file["contents"] is not NbtCompound contents) return false;
        foreach (var name in new[] { "inventory", "upgradeInventory" })
        {
            if (contents[name] is null) continue;
            if (contents[name] is not NbtCompound slots || slots["Items"] is not (null or NbtList { Count: 0 } or NbtList { ListType: NbtTagType.Compound }))
                return false;
        }
        return true;
    }

    public void RequireComplete()
    {
        if (Problems.Count > 0) throw new BackendException("missing_item_data", string.Join(" ", Problems.Distinct()));
    }

    public PlayerPackage Bind(PlayerPackage package) => package with
    {
        ItemData = Files.Count == 0 ? null : Files,
        ItemWarnings = Problems.Distinct().ToArray(),
        Manifest = package.Manifest with
        {
            SchemaVersion = Files.Count > 0 ? 3 : package.Manifest.Houses is { Length: > 0 } ? 2 : 1,
            ItemFiles = Index
        }
    };

    // Used both for composing a draft from the vault and for installing into a different world.
    public void Remap(HashSet<string> occupied, int previousMap, List<Change>? changes = null)
    {
        var usedNumbers = occupied.Select(MapId).Where(id => id >= 0).ToHashSet();
        var next = Math.Max(previousMap, Files.Keys.Select(MapId).Concat(usedNumbers).DefaultIfEmpty(-1).Max());
        foreach (var (key, payload) in Files.ToArray())
        {
            var destination = key;
            if (IsBag(key))
            {
                if (occupied.Contains(key))
                {
                    // Repeated previews and the final import must agree on the new UUID.
                    var attempt = 0;
                    int[] uuid;
                    do
                    {
                        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"mc-manager/{key}/{attempt++}"));
                        bytes[6] = (byte)((bytes[6] & 15) | 64);
                        bytes[8] = (byte)((bytes[8] & 63) | 128);
                        uuid = Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(4 * i))).ToArray();
                        destination = BagKey(new NbtIntArray(uuid))!;
                    } while (occupied.Contains(destination) || Files.ContainsKey(destination));
                    ((NbtIntArray)payload["uuid"]!).Value = uuid;
                    foreach (var link in refs[key].Cast<NbtIntArray>()) link.Value = uuid;
                }
                changes?.Add(new("backpack/" + destination[9..], key == destination ? null : Label(key), $"{Label(destination)} · {Stacks(payload)} 组物品"));
            }
            else
            {
                if (MapId(key) <= previousMap || !usedNumbers.Add(MapId(key)))
                {
                    if (next == int.MaxValue) throw new BackendException("map_limit", "目标世界已用尽地图编号。");
                    destination = key[..(key.IndexOf('_') + 1)] + ++next;
                    foreach (var link in refs[key].Cast<NbtInt>()) link.Value = next;
                }
                changes?.Add(new("map/" + MapId(destination), key == destination ? null : Label(key), Label(destination)));
            }
            if (destination != key) { Files.Remove(key); Files.Add(destination, payload); }
            occupied.Add(destination);
        }
    }

    public static PlayerPackage Merge(PlayerPackage draft, IEnumerable<NbtTag> incoming, Dictionary<string, NbtCompound>? files)
    {
        var items = FromPackage(draft.Manifest.Source, files, clone: true);
        items.Scan(incoming);
        items.RequireComplete();
        if (items.Files.Count == 0) return draft;
        var combined = new Dictionary<string, NbtCompound>(draft.ItemData ?? []);
        var reserved = combined.Keys.ToHashSet();
        if (draft.ItemWarnings.Length > 0)
        {
            // A legacy item with missing storage must never acquire another item's contents.
            var existing = FromPackage(draft.Manifest.Source, draft.ItemData);
            existing.Scan([draft.Player, .. (draft.Structures?.Values.AsEnumerable() ?? []).SelectMany(StructureRoots)]);
            reserved.UnionWith(existing.refs.Keys);
        }
        items.Remap(reserved, -1);
        foreach (var entry in items.Files) combined.Add(entry.Key, entry.Value);
        return draft with { ItemData = combined };
    }

    public static void WriteArchive(ZipArchive zip, Dictionary<string, NbtCompound>? files)
    {
        if (files is null) return;
        foreach (var (key, data) in files)
        {
            using var entry = zip.CreateEntry($"items/{key}.nbt").Open();
            entry.Write(NbtData.Write(data, Edition.Java));
        }
    }

    public static Dictionary<string, NbtCompound>? ReadArchive(ZipArchive zip, WorldInfo source, ItemFile[]? list, bool withData)
    {
        var entries = zip.Entries.Where(e => e.FullName.StartsWith("items/", StringComparison.Ordinal)).ToLookup(e => e.FullName);
        if (withData != (list is { Length: > 0 }) || entries.Count != (list?.Length ?? 0) || withData && !Supported(source))
            throw new BackendException("invalid_package", "物品附件与包版本或清单不匹配。");
        if (!withData) return null;
        var files = new Dictionary<string, NbtCompound>();
        long total = 0;
        foreach (var item in list!)
        {
            if (item?.Key is null || files.ContainsKey(item.Key))
                throw new BackendException("invalid_package", "物品附件编号缺失或重复。");
            var matches = entries[$"items/{item.Key}.nbt"].ToArray();
            if (matches.Length != 1 || matches[0].Length > 64 * 1024 * 1024 || (total += matches[0].Length) > 256 * 1024 * 1024)
                throw new BackendException("invalid_package", "物品附件缺失、重复或超出容量限制。");
            using var stream = matches[0].Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var data = NbtData.Read(buffer.ToArray(), Edition.Java, NbtCompression.None);
            if (!ValidFile(item.Key, data, source) || Stacks(data) != item.Stacks)
                throw new BackendException("invalid_package", "背包内容或地图与清单不符。");
            files.Add(item.Key, data);
        }
        return files;
    }
}
