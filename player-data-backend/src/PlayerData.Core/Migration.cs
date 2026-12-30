using fNbt;

namespace PlayerData.Core;

public static class Migration
{
    public static (ImportPlan Plan, NbtCompound Player) Prepare(PlayerPackage source, WorldInfo targetWorld, NbtCompound target, ImportOptions options,
        WorldSnapshot? snapshot = null, bool apply = false)
    {
        var conflicts = new List<string>();
        var warnings = new List<string>();
        var result = (NbtCompound)target.Clone();
        var changes = new List<Change>();
        var imported = new List<NbtTag>();
        var accessories = new List<(string Name, string[] Path)>();
        var incompatible = new List<string>();
        var checks = new List<ContentCheck>();
        var origin = source.Manifest.Source;
        var convert = !VanillaItems.SameFormat(origin, targetWorld);
        if (convert && (options.CustomPaths?.Length > 0 ||
            options.Sections.Any(x => x is not ("inventory" or "equipment" or "enderChest"))))
            conflicts.Add("跨版本或跨平台只支持原版背包、装备与副手、末影箱。请取消其他分组。");
        if (targetWorld.Edition == Edition.Java && target["DataVersion"] is NbtInt playerVersion && playerVersion.Value != targetWorld.DataVersion)
            conflicts.Add("目标玩家记录尚未升级到当前世界版本，请先在对应游戏版本中正常进入并保存该玩家。");
        if (options.Mode is not ("replace" or "merge")) conflicts.Add("mode 必须为 replace 或 merge。");
        if (options.Mode == "merge" && (options.Sections.Length != 1 || options.Sections[0] != "inventory" || options.CustomPaths?.Length > 0))
            conflicts.Add("补入空槽模式只支持 inventory；装备、经验及饰品需要单独选择替换模式。");
        if (options.Sections.Length == 0 && !(options.CustomPaths?.Length > 0)) conflicts.Add("必须明确选择导入内容。");
        if (conflicts.Count > 0) return Finish();
        if (convert)
        {
            try
            {
                var notes = new List<string>();
                source = VanillaItems.ForTarget(source, targetWorld, options.Sections, notes, conflicts);
                if (conflicts.Count != 0) return Finish();
                origin = source.Manifest.Source;
                warnings.AddRange(notes);
            }
            catch (BackendException error) { conflicts.Add(error.Message); return Finish(); }
        }

        foreach (var section in options.Sections.Distinct())
        {
            if (section is "inventory" or "equipment")
            {
                if (origin.Edition == Edition.Java)
                {
                    if (source.Player["Inventory"] is not NbtList from || target["Inventory"] is not NbtList into)
                    { conflicts.Add("源或目标缺少 Inventory 列表。"); continue; }
                    if (!ValidJavaInventory(from) || !ValidJavaInventory(into))
                    { conflicts.Add("Inventory 包含未知、重复或无效槽位，不能自动导入。"); continue; }
                    var current = (NbtList)result["Inventory"]!;
                    var selected = from.OfType<NbtCompound>().Where(x => (Slot(x) is >= 0 and < 36) == (section == "inventory")).ToArray();
                    foreach (var stack in selected) CheckStack(stack, "Inventory");
                    if (options.Mode == "merge")
                    {
                        var occupied = current.OfType<NbtCompound>().Select(Slot).ToHashSet();
                        var free = Enumerable.Range(0, 36).Where(x => !occupied.Contains(x)).ToArray();
                        if (free.Length < selected.Length) { conflicts.Add($"空槽不足：需要 {selected.Length}，可用 {free.Length}；没有丢弃物品。"); continue; }
                        for (var i = 0; i < selected.Length; i++)
                        {
                            var item = (NbtCompound)selected[i].Clone(); item.Name = null;
                            NbtData.Set(item, ["Slot"], new NbtByte((byte)free[i])); current.Add(item); imported.Add(item);
                        }
                    }
                    else
                    {
                        for (var i = current.Count - 1; i >= 0; i--)
                            if ((Slot((NbtCompound)current[i]) is >= 0 and < 36) == (section == "inventory")) current.RemoveAt(i);
                        foreach (var item in selected) { var copy = (NbtCompound)item.Clone(); copy.Name = null; current.Add(copy); imported.Add(copy); }
                        if (section == "inventory") CopyOptional(["SelectedItemSlot"]);
                    }
                }
                else if (section == "inventory")
                {
                    if (options.Mode == "merge")
                    {
                        MergeBedrock();
                        if (convert) BedrockVersionCatalog.SyncMainhand(source.Manifest, result);
                    }
                    else { CopyRequired(["Inventory"]); CopyOptional(["SelectedInventorySlot"]); CopyOptional(["Mainhand"]); }
                }
                else { CopyRequired(["Armor"]); CopyRequired(["Offhand"]); }
            }
            else if (section == "enderChest")
            {
                if (origin.Edition == Edition.Java && source.Player["EnderItems"] is NbtList chest)
                    foreach (var stack in chest.OfType<NbtCompound>()) CheckStack(stack, "EnderItems");
                CopyRequired([origin.Edition == Edition.Java ? "EnderItems" : "EnderChestInventory"]);
            }
            else if (section == "experience")
            {
                var fields = origin.Edition == Edition.Java ? new[] { "XpLevel", "XpP", "XpTotal" } : ["PlayerLevel", "PlayerLevelProgress"];
                foreach (var field in fields) CopyRequired([field]);
            }
            else if (section == "vitals" && origin.Edition == Edition.Java)
            {
                foreach (var field in new[] { "Health", "foodLevel", "foodSaturationLevel", "foodExhaustionLevel" }) CopyRequired([field]);
            }
            else if (section == "vitals") PlayerStatus.CopyBedrockVitals(source.Player, result, conflicts);
            else if (section == "effects") PlayerStatus.CopyEffects(source.Player, result, origin, options.Effects, conflicts);
            else if (section is "curios" or "trinkets") CopyAccessories(section);
            else conflicts.Add("不支持的导入分组：" + section);
        }
        if (options.CustomPaths is not null)
            foreach (var path in options.CustomPaths)
            {
                if (path.Length == 0 || new[] { "UUID", "UUIDMost", "UUIDLeast", "UniqueID", "DataVersion" }.Contains(path[0]))
                { conflicts.Add("不能通过自定义迁移替换玩家身份或格式版本。"); continue; }
                CopyRequired(path);
                warnings.Add("自定义路径需由调用者确认目标模组的语义兼容性：" + string.Join('/', path));
            }
        if (!convert && snapshot is not null)
        {
            var content = new HashSet<(string Kind, string Id)>();
            var install = PortableHouses.Transfer(source, snapshot, target, result, imported, conflicts, warnings, changes, content);
            checks.AddRange(CheckContent(snapshot, imported, content, options.AllowUnregistered, conflicts, warnings));
            if (apply && conflicts.Count == 0) install?.Invoke();
        }
        if (!convert && (options.Sections.Any(x => x is "inventory" or "equipment" or "enderChest" or "curios" or "trinkets") || options.CustomPaths?.Length > 0))
            warnings.Add(JavaItemData.Supported(origin) ? "请检查地图和精妙背包的引用核对结果，其他模组的世界数据需另行确认。"
                : "地图和部分模组背包还依赖世界数据，角色包不能保证这些外部数据完整。");
        Diff(target, result, "", changes);
        return Finish();

        (ImportPlan, NbtCompound) Finish() => (new ImportPlan(conflicts.Count == 0, conflicts.ToArray(), warnings.Distinct().ToArray(), changes.ToArray(),
            checks.ToArray(), ChangedSlots(target, result, targetWorld.Edition, accessories).ToArray(), incompatible.ToArray()), result);
        void CheckStack(NbtCompound item, string container)
        {
            var slot = Slot(item);
            var count = (int)(NbtData.Number(item["count"] ?? item["Count"]) ?? 1);
            try { JavaVersionCatalog.ValidateItem(origin, NbtData.Text(item["id"]) ?? "", count, container, slot); }
            catch (BackendException e) { conflicts.Add($"{container} 第 {slot} 格，{e.Message}"); }
        }
        void CopyRequired(string[] path)
        {
            var tag = NbtData.At(source.Player, path);
            if (tag is null) { conflicts.Add("源角色缺少字段：" + string.Join('/', path)); return; }
            if (NbtData.At(result, path[..^1]) is null) { conflicts.Add("目标缺少字段的父节点：" + string.Join('/', path)); return; }
            NbtData.Set(result, path, tag);
            imported.Add(NbtData.At(result, path)!);
        }
        void CopyOptional(string[] path) { if (NbtData.At(source.Player, path) is not null) CopyRequired(path); }
        void CopyAccessories(string adapter)
        {
            if (origin.Edition != Edition.Java || !(origin.DataVersion == 3465 || adapter == "curios" && origin.DataVersion == 3955))
            { conflicts.Add("Curios 支持 Java 1.20.1 和 1.21.1，Trinkets 支持 Java 1.20.1。"); return; }
            var from = Containers.Describe(source.Player, origin).Where(x => x.Adapter.StartsWith(adapter + "-")).ToArray();
            var to = Containers.Describe(target, targetWorld).Where(x => x.Adapter.StartsWith(adapter + "-")).ToLookup(x => x.Name);
            if (from.Length == 0) { conflicts.Add("源玩家没有可识别的 " + adapter + " 饰品槽。"); return; }
            if (from.DistinctBy(c => c.Name).Count() != from.Length || to.Any(g => g.Count() > 1))
            { conflicts.Add(adapter + " 饰品槽名称重复，无法确定物品归属。"); return; }
            var blocked = 0;
            foreach (var container in from)
            {
                var incoming = (NbtList)NbtData.At(source.Player, container.Path)!;
                var destination = to[container.Name].SingleOrDefault();
                if (destination is null || container.Capacity is null || container.Capacity != destination.Capacity)
                {
                    if (incoming.OfType<NbtCompound>().Any(item => !Empty(item)))
                    {
                        incompatible.Add(container.Name);
                        blocked++;
                    }
                    continue; // An unused slot in a different modpack must not clear anything on the target.
                }
                accessories.Add((container.Name, destination.Path));
                NbtData.Set(result, destination.Path, incoming);
                imported.Add(NbtData.At(result, destination.Path)!);
            }
            if (blocked > 0) conflicts.Add($"有 {blocked} 个 {adapter} 饰品栏的名称或容量不匹配。请把其中的物品移到背包、暂存或取消勾选饰品。");
            else if (to.Count == 0) conflicts.Add("目标没有可识别的 " + adapter + " 饰品槽，请取消勾选该分组。");
        }
        void MergeBedrock()
        {
            if (source.Player["Inventory"] is not NbtList from || result["Inventory"] is not NbtList into || from.Count != 36 || into.Count != 36
                || from.Any(x => x is not NbtCompound) || into.Any(x => x is not NbtCompound))
            { conflicts.Add("基岩版补入模式需要源和目标均为 36 个复合标签槽位。"); return; }
            var items = from.OfType<NbtCompound>().Where(x => !Empty(x)).ToArray();
            var free = Enumerable.Range(0, 36).Where(i => Empty((NbtCompound)into[i])).ToArray();
            if (free.Length < items.Length) { conflicts.Add($"空槽不足：需要 {items.Length}，可用 {free.Length}。"); return; }
            for (var i = 0; i < items.Length; i++)
            {
                var item = (NbtCompound)items[i].Clone(); item.Name = null;
                if (item["Slot"] is NbtByte) NbtData.Set(item, ["Slot"], new NbtByte((byte)free[i]));
                else if (item["Slot"] is not null) { conflicts.Add("未知的基岩版 Slot 类型。"); return; }
                into[free[i]] = item;
                imported.Add(item);
            }
        }
    }

    internal static ContentCheck[] CheckContent(WorldSnapshot snapshot, IEnumerable<NbtTag> imported,
        HashSet<(string Kind, string Id)> content, bool allowUnregistered, List<string> conflicts, List<string> warnings)
    {
        var checks = new List<ContentCheck>();
        foreach (var item in imported.SelectMany(PortableHouses.Compounds))
            if (item["Count"] is not null || item["count"] is not null ||
                item["Slot"] is not null && item["id"] is NbtString)
            {
                var id = NbtData.Text(item["id"] ?? item["Name"]);
                if (!string.IsNullOrWhiteSpace(id) && !(snapshot.Info.Edition == Edition.Bedrock && id.StartsWith("housebridge:")))
                    content.Add(("item", id));
            }
        foreach (var group in content.Where(x => !x.Id.StartsWith("minecraft:", StringComparison.Ordinal)).GroupBy(x => x.Kind))
        {
            var entries = NbtData.At(snapshot.Registries ?? new NbtCompound(), ["minecraft:" + group.Key, "ids"]) as NbtList;
            var ids = entries?.OfType<NbtCompound>().Select(v => NbtData.Text(v["K"])).OfType<string>().ToHashSet();
            foreach (var item in group.OrderBy(x => x.Id, StringComparer.Ordinal))
                checks.Add(new(item.Kind, item.Id, ids is not { Count: > 0 } ? "unknown" : ids.Contains(item.Id) ? "registered" : "unregistered"));
        }
        var missing = checks.Count(c => c.Status == "unregistered");
        if (missing > 0) (allowUnregistered ? warnings : conflicts).Add($"目标上次保存时未登记 {missing} 种内容。请先暂存相关物品，或确认已补装模组。");
        if (checks.Any(c => c.Status == "unknown")) warnings.Add("目标存档缺少相应注册表，无法确认部分模组内容。请核对实际安装的模组。");
        if (checks.Count > 0) warnings.Add("注册记录只反映上次存档，不能保证当前模组版本和外部数据兼容。");
        return checks.ToArray();
    }

    // Lists are sparse in Java and positional on Bedrock. Group by physical slot so merely
    // reordering Java's NBT list does not look like replacing the player's entire backpack.
    private static IEnumerable<SlotChange> ChangedSlots(NbtCompound before, NbtCompound after, Edition edition,
        List<(string Name, string[] Path)> accessories)
    {
        var paths = new[] { "Inventory", "Armor", "Offhand", "EnderItems", "EnderChestInventory" }
            .Select(key => (key, new[] { key })).Concat(accessories);
        foreach (var (key, path) in paths)
        {
            var old = Contents(NbtData.At(before, path));
            var next = Contents(NbtData.At(after, path));
            foreach (var slot in old.Keys.Union(next.Keys).Order())
            {
                var a = old.GetValueOrDefault(slot);
                var b = next.GetValueOrDefault(slot);
                if (!NbtData.Equal(a, b)) yield return new(key, slot, Describe(a), Describe(b));
            }
        }
        Dictionary<int, NbtCompound> Contents(NbtTag? tag)
        {
            var slots = new Dictionary<int, NbtCompound>();
            if (tag is NbtList items)
                for (var i = 0; i < items.Count; i++)
                    if (items[i] is NbtCompound item && !Empty(item))
                        slots.TryAdd(edition == Edition.Java && NbtData.Number(item["Slot"]) is long slot ? (int)slot : i, item);
            return slots;
        }
        static StoredItem? Describe(NbtCompound? item) => item is null ? null :
            new(NbtData.Text(item["id"] ?? item["Name"]) ?? "?", (int)(NbtData.Number(item["count"] ?? item["Count"]) ?? 1));
    }

    private static int Slot(NbtCompound item) => item["Slot"] is NbtByte b ? b.Value : -1;
    internal static bool ValidJavaInventory(NbtList list)
    {
        var slots = list.OfType<NbtCompound>().Select(Slot).ToArray();
        return slots.Length == list.Count && slots.Distinct().Count() == slots.Length
            && slots.All(x => x is >= 0 and < 36 or >= 100 and <= 103 or 150);
    }
    private static bool Empty(NbtCompound item) => item.Count == 0 || NbtData.Number(item["Count"] ?? item["count"]) == 0 || NbtData.Text(item["Name"] ?? item["id"]) is "" or "minecraft:air";
    private static void Diff(NbtTag? before, NbtTag? after, string path, List<Change> result)
    {
        if (NbtData.Equal(before, after)) return;
        if (before is NbtCompound a && after is NbtCompound b)
        {
            foreach (var name in a.Select(x => x.Name!).Union(b.Select(x => x.Name!))) Diff(a[name], b[name], path + "/" + name.Replace("~", "~0").Replace("/", "~1"), result);
        }
        else result.Add(new Change(path, before?.ToSnbt(), after?.ToSnbt()));
    }
}
