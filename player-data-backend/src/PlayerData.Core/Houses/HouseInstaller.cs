using System.Text.Json;
using System.Text.Json.Nodes;
using fNbt;

namespace PlayerData.Core;

public static class HouseInstaller
{
    public const string PackId = "f2c5b399-3658-4cb0-946d-dd7cfbdf80b9";
    private const string SelectorMarker = "HouseBridge:selector:v1";
    // The HouseBridge Java mod exists only for Forge 1.20.1.
    public const int ForgeDataVersion = 3465;
    internal static bool NeedsWideCapsule(BlockPos size) => size is { X: > 64 } or { Y: > 256 } or { Z: > 64 };
    internal const string WideNotice = "大房屋需在客户端和服务端安装 HouseBridge 0.3.1 或更高版本（Forge 1.20.1），并加载完整占地。";
    public static ImportPlan Plan(WorldSnapshot target, string playerId, HousePackage? house)
        => Prepare(target, playerId, house, out _, out _);

    private static ImportPlan Prepare(WorldSnapshot target, string playerId, HousePackage? house,
        out NbtCompound? structure, out Action? writeItems)
    {
        var conflicts = new List<string>(); var warnings = new List<string>(); var player = target.ReadPlayer(playerId);
        var changes = new List<Change> { new("house", null, house?.Manifest.Name ?? "游戏内选区工具") };
        ContentCheck[] checks = [];
        structure = house?.Structure;
        writeItems = null;
        if (house is not null)
        {
            if (house.Manifest.Source.Edition != target.Info.Edition) conflicts.Add("不支持 Java 与基岩方块互转。");
            if (house.Manifest.Source.Version != target.Info.Version || house.Manifest.Source.DataVersion != target.Info.DataVersion) conflicts.Add("房屋与目标存档版本必须相同。");
            warnings.AddRange(house.Manifest.Warnings);
            if (house.Manifest.Source.DataVersion == ForgeDataVersion && NeedsWideCapsule(house.Manifest.Bounds.Size))
                warnings.Add(WideNotice);
            else if (house.Manifest.StandingOffset is not null && house.Manifest.Source.DataVersion == ForgeDataVersion)
                warnings.Add("地基对齐和清空室内空间需要 HouseBridge 0.3.1 或更高版本。");
        }
        if (target.Info.Edition == Edition.Bedrock)
        {
            CheckAddon(target, conflicts, warnings);
            var inventory = player["Inventory"] as NbtList;
            var required = house is not null || !HasSelector(inventory) ? 1 : 0;
            if (inventory is null || EmptySlots(inventory).Length < required) conflicts.Add($"背包需要至少 {required} 个空格，现有物品不会被覆盖。");
        }
        else
        {
            var forge = target.Info.DataVersion == ForgeDataVersion;
            if (house is null && !forge) conflicts.Add("Java 游戏内选区模组目前只有 Forge 1.20.1 版本，其他版本请使用离线选区。");
            if (target.Info.DataVersion is null or < 3105) conflicts.Add("Java 原生结构导入要求 1.19 或以后版本。");
            if (house is not null && File.Exists(Path.Combine(JavaStructureFolder(target), "h" + house.Manifest.Id + ".nbt"))) conflicts.Add("目标已经含有此房屋结构。");
            if (!forge) warnings.Add("Java 本版安装原生结构，使用 /place template 部署（需要命令权限）；尚未提供 Java 模组部署方块。");
            else
            {
                // Without room the structure still installs and /place still works, so only the selector-only command refuses.
                if (JavaItems(player, house) is null) (house is null ? conflicts : warnings).Add(house is null ? "背包需要至少 1 个空格，现有物品不会被覆盖。" : "背包主栏空格不足，未放入「房屋选区工具」和「房屋部署」物品，现有物品不会被覆盖；/place template 部署不受影响。");
                warnings.Add("整合包需要安装 HouseBridge Forge 1.20.1 模组，否则「房屋选区工具」和「房屋部署」物品会在进入世界时消失。");
                if (house is not null) warnings.Add("Java 本版安装原生结构，可用 /place template 部署（需要命令权限）；装有 HouseBridge 模组时也可手持「房屋部署」物品右键地面部署。");
            }
        }
        if (house is not null && conflicts.Count == 0 && (JavaItemData.Supported(target.Info) || house.Manifest.Houses is { Length: > 0 }))
        {
            if (house.ItemData is not null || house.Manifest.Houses is { Length: > 0 })
                structure = (NbtCompound)house.Structure.Clone();
            List<NbtTag> roots = [.. JavaItemData.StructureRoots(structure!)];
            var content = new HashSet<(string Kind, string Id)>();
            List<HousePackage>? bedrock = target.Info.Edition == Edition.Bedrock ? [house with { Structure = structure! }] : null;
            writeItems = PortableHouses.PrepareAttachments(target, house.Manifest.Houses, house.Structures, house.ItemData,
                roots, conflicts, warnings, changes, content, bedrock);
            if (bedrock is not null) writeItems = () => InstallAddon(target, bedrock, playerId);
            else checks = Migration.CheckContent(target, roots, content, false, conflicts, warnings);
        }
        return new(conflicts.Count == 0, conflicts.Distinct().ToArray(), warnings.Distinct().ToArray(), changes.ToArray(), checks);
    }
    // Still plural in 1.21: the 1.21.1 jar resolves generated/<namespace>/structures; only data pack resources moved to the singular structure.
    internal static string JavaStructureFolder(WorldSnapshot target) => Path.Combine(target.Root, "generated", "housebridge", "structures");
    internal static void CheckAddon(WorldSnapshot target, List<string> conflicts, List<string> warnings)
    {
        var parts = target.Info.Version.Split('.');
        if (parts.Length < 3 || !int.TryParse(parts[0], out var major) || !int.TryParse(parts[1], out var minor) || !int.TryParse(parts[2], out var patch) || major != 1 || minor < 26 || minor == 26 && patch < 10)
            conflicts.Add("部署附加包要求基岩版 1.26.10 或之后版本（Script API 2.6.0）。");
        var folder = Path.Combine(target.Root, "behavior_packs", "housebridge");
        if (Directory.Exists(folder) && !Owned(folder)) conflicts.Add("目标包含同名但不属于本程序的附加包目录。");
        warnings.Add("新世界副本将启用 HouseBridge 行为包；基岩版世界的成就资格可能受附加包影响。部署前会预览占地并备份区域。");
    }
    public static ImportPlan Install(WorldSnapshot target, string playerId, HousePackage? house)
    {
        if (target.ReadOnly) throw new InvalidOperationException("Read-only snapshots point at the original world.");
        var plan = Prepare(target, playerId, house, out var structure, out var writeItems);
        if (!plan.CanApply) throw new BackendException("house_import_conflict", string.Join("；", plan.Conflicts));
        if (target.Info.Edition == Edition.Java)
        {
            if (house is not null)
            {
                var folder = JavaStructureFolder(target); Directory.CreateDirectory(folder);
                writeItems?.Invoke();
                var path = Path.Combine(folder, "h" + house.Manifest.Id + ".nbt");
                var bytes = NbtData.Write(structure!, Edition.Java, NbtCompression.GZip);
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) file.Write(bytes);
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                    throw new BackendException("verification_failed", "房屋结构写入后回读不一致，未输出世界。");
            }
            var java = target.ReadPlayer(playerId);
            if (target.Info.DataVersion == ForgeDataVersion && JavaItems(java, house) is { Length: > 0 } items)
            {
                var slots = (NbtList)java["Inventory"]!; if (slots.Count == 0) slots.ListType = NbtTagType.Compound;
                foreach (var item in items) slots.Add(item);
                target.WritePlayer(playerId, java);
            }
            return plan;
        }
        if (writeItems is not null) writeItems();
        else InstallAddon(target, house is null ? [] : [house], playerId);
        return plan;
    }

    // A character already carries the deployment items. Only a standalone house import needs to give them.
    internal static void InstallAddon(WorldSnapshot target, IEnumerable<HousePackage> houses, string? playerId = null)
    {
        if (target.ReadOnly) throw new InvalidOperationException("不能修改原存档。");
        var pack = Path.Combine(target.Root, "behavior_packs", "housebridge"); Directory.CreateDirectory(pack);
        var catalogPath = Path.Combine(pack, "housebridge-catalog.json");
        var catalog = File.Exists(catalogPath) ? JsonNode.Parse(File.ReadAllText(catalogPath)) as JsonObject ?? throw new BackendException("invalid_catalog", "房屋目录损坏。") : new JsonObject();
        void Write(string relative, object value)
        {
            var path = WorldSnapshot.SafeChild(pack, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, JsonSerializer.Serialize(value, Json.Options));
        }
        Write("manifest.json", new
        {
            format_version = 2,
            header = new { name = "HouseBridge 房屋搬家", description = "可视选区、部署与撤回", uuid = PackId, version = new[] { 0, 2, 1 }, min_engine_version = new[] { 1, 26, 10 } },
            modules = new object[] { new { type = "data", uuid = "e8efeb0b-3c12-4a48-bb6f-cda2d778bce2", version = new[] { 0, 2, 1 } }, new { type = "script", language = "javascript", uuid = "8781ec20-e3d9-44e7-9691-4e71864c239d", version = new[] { 0, 2, 1 }, entry = "scripts/main.js" } },
            dependencies = new[] { new { module_name = "@minecraft/server", version = "2.6.0" }, new { module_name = "@minecraft/server-ui", version = "2.0.0" } }
        });
        Directory.CreateDirectory(Path.Combine(pack, "scripts"));
        foreach (var file in new[] { "main.js", "logic.js" })
        {
            using var stream = typeof(HouseInstaller).Assembly.GetManifestResourceStream("HouseBridge." + file) ?? throw new BackendException("missing_addon", "程序缺少附加包资源。");
            using var reader = new StreamReader(stream); File.WriteAllText(Path.Combine(pack, "scripts", file), reader.ReadToEnd());
        }
        var player = playerId is null ? null : target.ReadPlayer(playerId);
        // Only the top-level house belongs in the inventory. Children stay inside it.
        if (player is not null) GiveItems(player, Edition.Bedrock, houses.FirstOrDefault());
        foreach (var house in houses)
        {
            var identifier = "housebridge:h" + house.Manifest.Id; var structure = "housebridge:h" + house.Manifest.Id;
            var states = ((NbtList)NbtData.At(house.Structure, ["structure", "palette", "default", "block_palette"])!).OfType<NbtCompound>().Select(c => new
            {
                name = NbtData.Text(c["name"]), states = ((NbtCompound)c["states"]!).ToDictionary(t => t.Name!, t => t switch { NbtString s => (object)s.Value, NbtByte b => b.Value != 0, _ => (object)(NbtData.Number(t) ?? throw new BackendException("invalid_state", "不支持的方块状态类型。")) })
            }).ToArray();
            catalog[identifier] = JsonSerializer.SerializeToNode(new { name = house.Manifest.Name, structure, size = house.Manifest.Bounds.Size, states, includesAir = house.Manifest.IncludesAir, house.Manifest.StandingOffset }, Json.Options);
            Write("blocks/h" + house.Manifest.Id + ".json", new Dictionary<string, object>
            {
                ["format_version"] = "1.26.10", ["minecraft:block"] = new
                {
                    description = new { identifier },
                    components = new Dictionary<string, object>
                    {
                        ["minecraft:display_name"] = "房屋部署 · " + house.Manifest.Name,
                        ["minecraft:loot"] = "loot_tables/housebridge/h" + house.Manifest.Id + ".json",
                        ["minecraft:geometry"] = "minecraft:geometry.full_block",
                        ["minecraft:material_instances"] = new Dictionary<string, object> { ["*"] = new { texture = "gold_block", render_method = "opaque" } },
                        ["minecraft:destructible_by_mining"] = new { seconds_to_destroy = 0.5 },
                        ["minecraft:destructible_by_explosion"] = new { explosion_resistance = 3600000 }
                    }
                }
            });
            Write("loot_tables/housebridge/h" + house.Manifest.Id + ".json", new { pools = new[] { new { rolls = 1, entries = new[] { new { type = "item", name = identifier, weight = 1 } } } } });
            var structurePath = Path.Combine(pack, "structures", "housebridge"); Directory.CreateDirectory(structurePath);
            var path = Path.Combine(structurePath, "h" + house.Manifest.Id + ".mcstructure");
            var bytes = NbtData.Write(house.Structure, Edition.Bedrock);
            if (!File.Exists(path))
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) file.Write(bytes);
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                throw new BackendException("verification_failed", "基岩房屋结构冲突或回读不一致，未输出世界。");
        }
        File.WriteAllText(catalogPath, catalog.ToJsonString(Json.Options));
        File.WriteAllText(Path.Combine(pack, "scripts", "catalog.js"), "export const catalog = " + catalog.ToJsonString(Json.Options) + ";\n");
        var activePath = Path.Combine(target.Root, "world_behavior_packs.json");
        var active = File.Exists(activePath) ? JsonNode.Parse(File.ReadAllText(activePath)) as JsonArray ?? throw new BackendException("invalid_packs", "行为包列表格式错误。") : new JsonArray();
        foreach (var entry in active.Where(e => e?["pack_id"]?.GetValue<string>() == PackId).ToArray()) active.Remove(entry);
        active.Add(new JsonObject { ["pack_id"] = PackId, ["version"] = new JsonArray(0, 2, 1) });
        File.WriteAllText(activePath, active.ToJsonString(Json.Options));
        if (playerId is not null) target.WritePlayer(playerId, player!);
    }
    internal static void GiveItems(NbtCompound player, Edition edition, HousePackage? house)
    {
        if (player["Inventory"] is not NbtList inventory)
            throw new BackendException("missing_inventory", "当前玩家没有可识别的背包。");
        if (edition == Edition.Java)
        {
            var items = JavaItems(player, house) ?? throw new BackendException("occupied_slot", "请为选区工具和房屋胶囊留出空格。");
            if (inventory.Count == 0) inventory.ListType = NbtTagType.Compound;
            foreach (var item in items) inventory.Add(item);
            return;
        }
        if (!HasSelector(inventory) && (house is null || EmptySlots(inventory).Length > 1))
            Give("minecraft:stick", "房屋选区工具", SelectorMarker);
        if (house is not null) Give("housebridge:h" + house.Manifest.Id, "房屋部署 · " + house.Manifest.Name, "放置后预览占地并确认部署");
        void Give(string id, string name, string lore)
        {
            var slot = EmptySlots(inventory).FirstOrDefault(-1);
            if (slot < 0) throw new BackendException("occupied_slot", "请为选区工具和部署方块留出空格。");
            var item = new NbtCompound((string?)null) { new NbtString("Name", id), new NbtByte("Count", 1), new NbtShort("Damage", 0), new NbtByte("Slot", (byte)slot), new NbtByte("WasPickedUp", 0),
                new NbtCompound("tag") { new NbtCompound("display") { new NbtString("Name", name), new NbtList("Lore", new NbtTag[] { new NbtString(lore) }) } } };
            var existing = inventory.OfType<NbtCompound>().FirstOrDefault(c => NbtData.Number(c["Slot"]) == slot);
            if (existing is not null) inventory[inventory.IndexOf(existing)] = item; else inventory.Add(item);
        }
    }
    private static bool Owned(string folder)
    {
        var path = Path.Combine(folder, "manifest.json"); return File.Exists(path) && JsonNode.Parse(File.ReadAllText(path))?["header"]?["uuid"]?.GetValue<string>() == PackId;
    }
    private static bool HasSelector(NbtList? inventory) => inventory?.OfType<NbtCompound>().Any(c => NbtData.Text(c["Name"]) == "minecraft:stick" && NbtData.At(c, ["tag", "display", "Lore"]) is NbtList lore && lore.Any(t => NbtData.Text(t) == SelectorMarker)) == true;
    // Mod items for free main-inventory slots 0–35 (any entry holding a slot keeps it); null when there is no room for all of them.
    private static NbtCompound[]? JavaItems(NbtCompound player, HousePackage? house)
    {
        if (player["Inventory"] is not NbtList inventory) return null;
        var wanted = new List<(string Id, NbtCompound? Tag)>();
        if (!inventory.OfType<NbtCompound>().Any(c => NbtData.Text(c["id"]) == "housebridge:selector")) wanted.Add(("housebridge:selector", null));
        if (house is not null)
        {
            var m = house.Manifest;
            var tag = new NbtCompound("HouseBridge") { new NbtString("House", "housebridge:h" + m.Id), new NbtString("Name", m.Name),
                new NbtIntArray("Size", [m.Bounds.Size.X, m.Bounds.Size.Y, m.Bounds.Size.Z]) };
            if (m.StandingOffset is int offset) tag.Add(new NbtInt("StandingOffset", offset));
            wanted.Add(("housebridge:deployer", new NbtCompound("tag") { tag }));
        }
        var free = Enumerable.Range(0, 36).Where(slot => !inventory.OfType<NbtCompound>().Any(c => NbtData.Number(c["Slot"]) == slot)).ToArray();
        // With one slot left the capsule takes priority. The map can give a selector later.
        if (free.Length == 1 && wanted.Count == 2) wanted.RemoveAt(0);
        if (free.Length < wanted.Count) return null;
        return wanted.Select((w, i) => { var item = new NbtCompound((string?)null) { new NbtByte("Slot", (byte)free[i]), new NbtString("id", w.Id), new NbtByte("Count", 1) }; if (w.Tag is not null) item.Add(w.Tag); return item; }).ToArray();
    }
    private static int[] EmptySlots(NbtList inventory) => Enumerable.Range(0, 36).Where(slot => !inventory.OfType<NbtCompound>().Any(c => NbtData.Number(c["Slot"]) == slot && NbtData.Number(c["Count"]) > 0 && !string.IsNullOrEmpty(NbtData.Text(c["Name"])))).ToArray();
}
