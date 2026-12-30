using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using fNbt;

namespace PlayerData.Core;

// One draft per desktop window / --stdio process. No mutable player state is shared between users.
internal sealed class RoleWorkspace(string? libraryRoot)
{
    public static readonly string[] Commands = ["role-open", "role-new", "role-convert", "vanilla-items", "role-show", "role-edit", "role-save", "role-close",
        "preset-save", "library-list", "vault-store", "vault-take", "vault-swap", "vault-reorder", "vault-delete", "vault-house", "role-attach-house", "role-selector"];
    private readonly string library = libraryRoot ?? Environment.GetEnvironmentVariable("MC_PLAYER_LIBRARY") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MC角色管理器");
    internal string PackagesFolder => Path.Combine(library, "角色包");
    private string BackupFolder => Path.Combine(PackagesFolder, "替换前备份");
    private string HouseFolder => Path.Combine(library, "房屋方块");
    internal VaultWithdrawals Withdrawals { get; } = new();
    private PlayerPackage? current;
    private string? sourcePath;
    internal string? SourcePath => sourcePath;
    private string? preset;
    private List<string> warnings = [];
    public PlayerPackage Current => current ?? throw new BackendException("no_role", "请先打开角色或预设。");
    public void CheckDestination(string path)
    {
        if (sourcePath is not null) BackendService.EnsureOutside(sourcePath, path);
    }

    internal (PlayerPackage Package, string Path) PrepareBackup(WorldSnapshot world, string target, string player, string? destination)
    {
        var problems = new List<string>();
        var backup = PortableHouses.Capture(world, player, problems, target);
        BackendService.ValidateVersion(backup);
        problems.AddRange(backup.ItemWarnings);
        if (problems.Count > 0) throw new BackendException("incomplete_backup", string.Join(" ", problems));

        var title = world.Info.Name + " " + (player is "local" or "~local_player" ? "本机玩家" : player);
        foreach (var invalid in Path.GetInvalidFileNameChars()) title = title.Replace(invalid, '_');
        if (title.Length > 90) title = title[..90].TrimEnd();
        var name = $"{backup.Manifest.CreatedAt.ToLocalTime():yyyyMMdd-HHmmss-fff} {title}";
        var path = Path.GetFullPath(Path.Combine(BackupFolder, name + ".mcplayer"));
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(BackupFolder, $"{name} ({i}).mcplayer");
        BackendService.EnsureOutside(target, path);
        if (destination is not null) BackendService.EnsureOutside(destination, path);
        CheckDestination(path);
        WorldSnapshot.EnsureNewOutput(path);
        return (backup, path);
    }

    private string LibraryFile(string name, bool vault)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 96 || name != name.Trim() || name.EndsWith('.') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)", RegexOptions.IgnoreCase))
            throw new BackendException("invalid_name", "请使用有效文件名，最多 96 个字符，首尾不留空格。");
        return Path.Combine(library, vault ? "仓库" : "预设", name + (vault ? ".mcitem" : ".mcplayer"));
    }

    private static NbtCompound VaultStack(PlayerPackage saved, WorldInfo target)
    {
        if (saved.Player["Inventory"] is not NbtList { Count: 1 } list || list[0] is not NbtCompound stored || saved.Manifest.StoredItem is null)
            throw new BackendException("invalid_item", "不是有效的仓库物品。");
        if (VanillaItems.SameFormat(saved.Manifest.Source, target)) return (NbtCompound)stored.Clone();
        if (saved.Manifest.Houses is { Length: > 0 } || saved.Manifest.ItemFiles is { Length: > 0 })
            throw new BackendException("version_mismatch", "房屋、已填写地图和依赖世界数据的物品只能在原版本取回。");
        return VanillaItems.ConvertStack(saved.Manifest.Source, target, stored);
    }

    private IEnumerable<object> ListLibrary(string folder, string pattern = "*.mcplayer")
    {
        if (!Directory.Exists(folder)) yield break;
        foreach (var file in Directory.EnumerateFiles(folder, pattern).OrderByDescending(File.GetLastWriteTimeUtc))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            object row;
            try
            {
                using var zip = ZipFile.OpenRead(file);
                var entry = zip.GetEntry("manifest.json");
                if (entry is null || entry.Length > 1024 * 1024) throw new InvalidDataException();
                using var stream = entry.Open();
                object? manifest = pattern == "*.mchouse" ? JsonSerializer.Deserialize<HouseManifest>(stream, Json.Options) :
                    JsonSerializer.Deserialize<PackageManifest>(stream, Json.Options);
                if (manifest is not (PackageManifest { Source: not null } or HouseManifest { Source: not null, Bounds: not null }))
                    throw new InvalidDataException();
                object? conversion = null;
                if (pattern == "*.mcitem" && current is not null && manifest is PackageManifest pack &&
                    !VanillaItems.SameFormat(pack.Source, current.Manifest.Source))
                {
                    try
                    {
                        var item = VaultStack(PackageStore.ReadAppearance(file), current.Manifest.Source);
                        conversion = new { id = NbtData.Text(item["id"] ?? item["Name"]), count = NbtData.Number(item["count"] ?? item["Count"]) };
                    }
                    catch (BackendException ex) { conversion = new { error = ex.Message }; }
                }
                row = new { name, manifest, path = Path.GetFullPath(file), modified = File.GetLastWriteTimeUtc(file), conversion };
            }
            catch (Exception e) when (e is InvalidDataException or IOException or JsonException or UnauthorizedAccessException or NbtFormatException)
            { row = new { name, path = Path.GetFullPath(file), error = "无法读取该文件" }; }
            yield return row;
        }
    }

    private object ReorderVault(string sourceName, string targetName)
    {
        if (sourceName == targetName) return new { moved = false };
        var folder = Path.Combine(library, "仓库");
        var source = LibraryFile(sourceName, true);
        var target = LibraryFile(targetName, true);
        if (!File.Exists(source) || !File.Exists(target))
            throw new BackendException("missing_item", "仓库中的物品已经变化，请重新拖动。");
        var files = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.mcitem")
            .OrderByDescending(File.GetLastWriteTimeUtc).ToList() : [];
        var sourceIndex = files.FindIndex(x => string.Equals(x, source, StringComparison.OrdinalIgnoreCase));
        var targetIndex = files.FindIndex(x => string.Equals(x, target, StringComparison.OrdinalIgnoreCase));
        if (sourceIndex < 0 || targetIndex < 0)
            throw new BackendException("missing_item", "仓库中的物品已经变化，请重新拖动。");
        (files[sourceIndex], files[targetIndex]) = (files[targetIndex], files[sourceIndex]);
        var now = DateTime.UtcNow;
        for (var i = 0; i < files.Count; i++) File.SetLastWriteTimeUtc(files[i], now.AddMilliseconds(-i * 1000));
        return new { moved = true };
    }

    private object DeleteVault(string name, bool house)
    {
        _ = LibraryFile(name, false); // validate the user-facing filename for both archive types
        var file = Path.Combine(house ? HouseFolder : Path.Combine(library, "仓库"), name + (house ? ".mchouse" : ".mcitem"));
        if (!File.Exists(file)) throw new BackendException("missing_item", "要删除的仓库物品已经变化，请重新选择。");
        var pending = file + ".deleting-" + Guid.NewGuid().ToString("N");
        try
        {
            File.Move(file, pending);
            File.Delete(pending);
        }
        catch
        {
            if (!File.Exists(file) && File.Exists(pending)) File.Move(pending, file);
            throw new BackendException("vault_delete_failed", "删除失败，仓库原件已保留。请检查仓库目录权限后重试。");
        }
        return new { deleted = true };
    }

    private string StoreHouse(HousePackage house, Stream archive)
    {
        // Store a verified, self-contained house, independent of the user's export path.
        var file = Path.GetFullPath(Path.Combine(HouseFolder, house.Manifest.Id + ".mchouse"));
        CheckDestination(file);
        if (File.Exists(file))
        {
            var existing = HouseStore.Load(file);
            if (!NbtData.Equal(existing.Structure, house.Structure) ||
                JsonSerializer.Serialize(existing.Manifest, Json.Options) != JsonSerializer.Serialize(house.Manifest, Json.Options) ||
                (existing.Structures?.Count ?? 0) != (house.Structures?.Count ?? 0) ||
                house.Structures?.Any(kv => !NbtData.Equal(existing.Structures?.GetValueOrDefault(kv.Key), kv.Value)) == true ||
                (existing.ItemData?.Count ?? 0) != (house.ItemData?.Count ?? 0) ||
                house.ItemData?.Any(kv => existing.ItemData == null || !existing.ItemData.TryGetValue(kv.Key, out var t) || !NbtData.Equal(t,kv.Value)) == true)
                throw new BackendException("duplicate_house", "房屋栏已有同编号但内容不同的房屋，未覆盖原件。");
            return file;
        }
        // Copy the same open archive we just validated. Serializing and parsing
        // it again can allocate a second copy of several million block records.
        Directory.CreateDirectory(HouseFolder);
        var temporary = file + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            archive.Position = 0;
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                archive.CopyTo(output);
            File.Move(temporary, file);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return file;
    }

    public object Execute(string command, JsonElement request, Func<string, string> required)
    {
        string? shelved = null;
        bool BedrockRequested() => (request.TryGetProperty("edition", out _) ? required("edition") : "java") switch
        {
            "java" => false,
            "bedrock" => true,
            _ => throw new BackendException("invalid_edition", "请选择 Java 版或基岩版。")
        };
        switch (command)
        {
            case "role-close":
                Withdrawals.Restore();
                current = null; sourcePath = preset = null; warnings.Clear();
                return new { closed = true };
            case "library-list":
                var scope = request.TryGetProperty("scope", out var query) ? query.GetString() : null;
                if (scope != "roles") VaultWithdrawals.Recover(Path.Combine(library, "仓库"));
                return new
                {
                    library,
                    presets = scope == "vault" ? [] : ListLibrary(Path.Combine(library, "预设")).ToArray(),
                    packages = scope == "vault" ? [] : ListLibrary(PackagesFolder).ToArray(),
                    backups = scope == "vault" ? [] : ListLibrary(BackupFolder).ToArray(),
                    vault = scope == "roles" ? [] : ListLibrary(Path.Combine(library, "仓库"), "*.mcitem").ToArray(),
                    homes = scope == "roles" ? [] : ListLibrary(HouseFolder, "*.mchouse").ToArray()
                };
            case "vanilla-items":
                return BedrockRequested()
                    ? BedrockVersionCatalog.Describe(request.TryGetProperty("version", out _) ? required("version") : null)
                    : JavaVersionCatalog.Describe();
            case "vault-reorder":
                return ReorderVault(required("source"), required("target"));
            case "vault-delete":
                return DeleteVault(required("name"), request.TryGetProperty("house", out var isHouse) && isHouse.GetBoolean());
            case "vault-house":
                using (var input = File.OpenRead(required("package")))
                    return new { output = StoreHouse(HouseStore.Load(input), input) };
            case "role-open":
                PlayerPackage pack;
                string? path = null, name = null;
                var notes = new List<string>();
                if (request.TryGetProperty("world", out _))
                {
                    path = required("world");
                    using var world = WorldSnapshot.Open(path, readOnly: true);
                    pack = PortableHouses.Capture(world, required("player"), notes);
                }
                else if (request.TryGetProperty("preset", out _))
                {
                    name = required("preset");
                    pack = PackageStore.Load(LibraryFile(name, false));
                }
                else pack = PackageStore.Load(required("package"));
                BackendService.ValidateVersion(pack);
                Withdrawals.Restore();
                current = pack; warnings = notes; sourcePath = path; preset = name;
                break;
            case "role-new":
                var blank = BedrockRequested()
                    ? BedrockVersionCatalog.Blank(required("name"), required("version"))
                    : JavaVersionCatalog.Blank(required("name"), required("version"));
                Withdrawals.Restore();
                current = blank;
                sourcePath = preset = null;
                warnings.Clear();
                break;
            case "role-convert":
                current = JavaVersionCatalog.Convert(Current, required("version"), out var conversionWarnings);
                warnings = conversionWarnings.ToList();
                preset = null;
                break;
            case "role-save":
            case "preset-save":
                var output = command == "role-save" ? required("output") : LibraryFile(required("name"), false);
                CheckDestination(output);
                PackageStore.Save(Current, output);
                Withdrawals.Commit();
                return new { output = Path.GetFullPath(output), warnings = warnings.Concat(Current.ItemWarnings).Distinct() };
            case "role-edit":
            case "vault-store":
            case "vault-take":
            case "vault-swap":
                var edit = request.Deserialize<RoleEdit>(Json.Options)!;
                current = Edit(command, edit);
                break;
            case "role-attach-house":
            case "role-selector":
            {
                var draft = Current;
                var info = draft.Manifest.Source;
                if (info.Edition == Edition.Java && info.DataVersion != HouseInstaller.ForgeDataVersion)
                    throw new BackendException("wrong_edition", "Java 胶囊需要 Forge 1.20.1。这个版本可以单独导入房屋结构。");
                using var archive = command == "role-attach-house" ? File.OpenRead(required("package")) : null;
                var house = archive == null ? null : HouseStore.Load(archive);
                var inventoryEdit = (NbtCompound)draft.Player.Clone();
                if (house is not null)
                {
                    var from = house.Manifest.Source;
                    if (info.Edition != from.Edition || info.DataVersion != from.DataVersion || info.Version != from.Version)
                        throw new BackendException("version_mismatch", "请使用与当前角色相同版本的房屋包。");
                    if (draft.Structures?.ContainsKey("h" + house.Manifest.Id) == true)
                        throw new BackendException("duplicate_house", "当前角色已经携带此房屋。");
                    PortableHouses.Validate(house.Structure, info);
                }
                try { HouseInstaller.GiveItems(inventoryEdit, info.Edition, house); }
                catch (BackendException e) when (e.Code == "occupied_slot" && house != null)
                {
                    // The working player and its attachment table are still unmodified.
                    shelved = StoreHouse(house, archive!);
                    break;
                }
                if (house != null)
                {
                    // Merging can reassign references inside the incoming structure. Only do
                    // that once the item fits, so a shelved file keeps its original references.
                    var roots = JavaItemData.StructureRoots(house.Structure)
                        .Concat((house.Structures?.Values.AsEnumerable() ?? []).SelectMany(JavaItemData.StructureRoots));
                    draft = JavaItemData.Merge(draft, roots, house.ItemData);
                    var key = "h" + house.Manifest.Id;
                    var data = new Dictionary<string, NbtCompound>(draft.Structures ?? []) { [key] = house.Structure };
                    foreach (var (nested, structure) in house.Structures ?? [])
                        if (!data.TryAdd(nested, structure) && !NbtData.Equal(data[nested], structure))
                            throw new BackendException("duplicate_house", "内层房屋与已有结构编号冲突，未修改草稿。");
                    draft = draft with { Structures = data, Manifest = draft.Manifest with { SchemaVersion = 2,
                        Houses = [.. (draft.Manifest.Houses ?? []).Concat(house.Manifest.Houses ?? []).DistinctBy(h => h.Key),
                            new(key, house.Manifest.Name, house.Manifest.IncludesAir, house.Manifest.StandingOffset)] } };
                }
                BedrockVersionCatalog.SyncMainhand(draft.Manifest, inventoryEdit);
                current = PortableHouses.Filter(draft, inventoryEdit);
                break;
            }
        }
        var role = Current;
        return new
        {
            role.Manifest, preset, shelved, warnings = warnings.Concat(role.ItemWarnings).Distinct(), world = sourcePath,
            containers = Containers.Describe(role.Player, role.Manifest.Source, role),
            status = PlayerStatus.Describe(role.Player, role.Manifest.Source),
            selected = NbtData.Number(role.Player["SelectedItemSlot"] ?? role.Player["SelectedInventorySlot"]) ?? 0,
            experience = NbtData.Number(role.Player["XpLevel"] ?? role.Player["PlayerLevel"])
        };
    }

    private record RoleEdit(string? Op, string[]? Path, int? Count, int? Slot, string? ResourceId, int? Health,
        int? Food, int? Level, int? Seconds, string? Name, string? Container);

    private PlayerPackage Edit(string command, RoleEdit edit)
    {
        var pack = Current;
        string? consumedVaultFile = null;
        PlayerPackage? deposit = null;
        string? depositPath = null;
        (string, int) fromSlot = default, toSlot = default;
        var player = (NbtCompound)pack.Player.Clone();
        var world = pack.Manifest.Source;
        var bedrock = world.Edition == Edition.Bedrock;
        var bedrockPreset = bedrock && pack.Manifest.PlayerId == "preset";
        var modern = world.Edition == Edition.Java && world.DataVersion >= 3837;
        var op = command == "role-edit" ? edit.Op : command;
        if (op == "vitals") PlayerStatus.SetVitals(player, world, edit.Health, edit.Food);
        else if (op == "effect") PlayerStatus.SetEffect(player, world, edit.ResourceId ?? "", edit.Level ?? -1, edit.Seconds ?? 0);
        else
        {
            var containers = Containers.Describe(player, world);
            if (bedrock) containers = containers.Where(c => c.Name != "Mainhand").ToArray();
            var destName = edit.Container ?? "Inventory";
            var ender = bedrock ? "EnderChestInventory" : "EnderItems";
            var destinationView = containers.FirstOrDefault(c => c.Name == destName);
            var size = destName == ender ? 27 : destName switch
            {
                "Inventory" => 36,
                "Armor" when bedrock => 4,
                "Offhand" when bedrock => 1,
                _ => 0
            };
            if ((op is "swap" or "vault-swap" && destinationView is null) || (op is not ("swap" or "vault-swap") && (size == 0 || player[destName] is not NbtList)))
                throw new BackendException("invalid_container", "找不到目标背包、装备栏或末影箱。");
            var dest = destinationView is not null ? (NbtList)NbtData.At(player, destinationView.Path)! : (NbtList)player[destName]!;
            NbtCompound? item = null;
            NbtList? origin = null;
            ContainerView? container = null;
            var index = -1;
            if (op is "add" or "count" && edit.Count is not (>= 1 and <= 99))
                throw new BackendException("invalid_count", "物品数量请填写 1 到 99 的整数，并遵守游戏内堆叠上限。");
            if (op == "add")
            {
                if (edit.ResourceId is null || !Regex.IsMatch(edit.ResourceId, @"\A[a-z0-9_.-]+:[a-z0-9_./-]+\z") || edit.ResourceId is "minecraft:air" || edit.ResourceId.StartsWith("housebridge:"))
                    throw new BackendException("invalid_item", "请填入物品编号，例如 minecraft:bread。房屋请从已有胶囊或房屋包导入。");
                if (!bedrock && JavaItemData.MapType(edit.ResourceId, world) is not null)
                    throw new BackendException("invalid_item", "已填写地图需要原地图文件。请从存档取出地图，或用 minecraft:map 添加空地图。");
                if (JavaItemData.Supported(world) && JavaItemData.IsBackpack(edit.ResourceId) && edit.Count != 1)
                    throw new BackendException("invalid_count", "每格只能放一个模组背包。");
                item = new NbtCompound((string?)null) { new NbtString(bedrock ? "Name" : "id", edit.ResourceId) };
                item.Add(modern ? new NbtInt("count", edit.Count!.Value) : new NbtByte("Count", (byte)edit.Count!.Value));
                if (bedrock) { item.Add(new NbtShort("Damage", 0)); item.Add(new NbtByte("WasPickedUp", 0)); }
            }
            else if (op is "vault-take" or "vault-swap")
            {
                var file = LibraryFile(edit.Name ?? "", true);
                var saved = PackageStore.Load(file);
                item = VaultStack(saved, world);
                if (!VanillaItems.SameFormat(saved.Manifest.Source, world))
                {
                    if (destName != "Inventory" && destName != ender && destName is not ("Armor" or "Offhand"))
                        throw new BackendException("invalid_slot", "跨版物品请取回背包、装备栏或末影箱。");
                    if (bedrock) VanillaItems.CheckBedrockSlot(world, item["Name"]!.StringValue, item["Count"]!.ByteValue, destName, edit.Slot ?? 0);
                }
                saved = PortableHouses.Filter(saved, saved.Player, requireComplete: true);
                pack = JavaItemData.Merge(pack, [item, .. (saved.Structures?.Values.AsEnumerable() ?? []).SelectMany(JavaItemData.StructureRoots)], saved.ItemData);
                if (saved.Manifest.Houses is { Length: > 0 } links)
                {
                    var structures = new Dictionary<string, NbtCompound>(pack.Structures ?? []);
                    foreach (var link in links)
                    {
                        var data = saved.Structures![link.Key];
                        if (structures.TryGetValue(link.Key, out var old) && !NbtData.Equal(data, old))
                            throw new BackendException("duplicate_house", "本角色已有同编号但不同内容的房屋，请分开迁移。");
                        structures[link.Key] = data;
                    }
                    pack = pack with { Structures = structures, Manifest = pack.Manifest with
                        { SchemaVersion = 2, Houses = (pack.Manifest.Houses ?? []).Concat(links).DistinctBy(h => h.Key).ToArray() } };
                }
                consumedVaultFile = file;
                if (op == "vault-swap")
                {
                    var targetSlot = edit.Slot ?? -1;
                    var targetIndex = FindSlot(dest, targetSlot);
                    if (targetSlot < 0 || targetIndex < 0 || dest[targetIndex] is not NbtCompound target || Empty(target))
                        throw new BackendException("occupied_slot", "拖动目标已经变化，请重新选择格子。");
                    ValidatePlacement(item, destName, targetSlot);
                    PrepareDeposit((NbtCompound)target.Clone());
                    SetLogicalSlot(item, destName, targetSlot);
                    dest[targetIndex] = item;
                    toSlot = (destName, targetSlot);
                }
            }
            else if (op == "swap")
            {
                if (edit.Path is not { Length: > 1 } path || !int.TryParse(path[^1], out index) ||
                    (container = containers.FirstOrDefault(c => c.Path.SequenceEqual(path[..^1]))) is null ||
                    NbtData.At(player, container.Path) is not NbtList sourceList || index < 0 || index >= sourceList.Count ||
                    sourceList[index] is not NbtCompound found || Empty(found))
                    throw new BackendException("invalid_slot", "无法定位物品，请重新选择格子。");
                origin = sourceList;
                item = (NbtCompound)found.Clone();
                var sourceSlot = LogicalSlot(item, index);
                fromSlot = (container.Name, sourceSlot);
                toSlot = (destName, edit.Slot ?? -1);
                var targetSlot = edit.Slot ?? -1;
                if (destinationView is null || targetSlot < 0)
                    throw new BackendException("invalid_slot", "无法定位目标格子，请重新选择格子。");
                var targetList = (NbtList)NbtData.At(player, destinationView.Path)!;
                var targetIndex = FindSlot(targetList, targetSlot);
                var other = targetIndex >= 0 && targetList[targetIndex] is NbtCompound candidate && !Empty(candidate)
                    ? (NbtCompound)candidate.Clone() : null;
                ValidatePlacement(item, destinationView.Name, targetSlot);
                if (other is not null) ValidatePlacement(other, container.Name, sourceSlot);
                SwapSlots(sourceList, index, container.Name, sourceSlot, targetList, targetIndex,
                    destinationView.Name, targetSlot, item, other);
            }
            else
            {
                if (edit.Path is not { Length: > 1 } path || !int.TryParse(path[^1], out index) ||
                    (container = containers.FirstOrDefault(c => c.Path.SequenceEqual(path[..^1]))) is null ||
                    NbtData.At(player, container.Path) is not NbtList list || index < 0 || index >= list.Count || list[index] is not NbtCompound found || Empty(found))
                    throw new BackendException("invalid_slot", "无法定位物品，请重新选择格子。");
                origin = list;
                fromSlot = (container.Name, LogicalSlot(found, index));
                item = (NbtCompound)found.Clone();
                var id = NbtData.Text(item["id"] ?? item["Name"])!;
                if (NbtData.At(item, ["tag", "HouseBridge", "Expanded"]) is not null)
                    throw new BackendException("expanded_house", "请先在游戏中收回已展开的房屋。");
                switch (op)
                {
                    case "count":
                        ValidateItem(id, edit.Count!.Value, container.Name, fromSlot.Item2);
                        if (JavaItemData.Supported(world) && JavaItemData.IsBackpack(id) && edit.Count != 1)
                            throw new BackendException("invalid_count", "每格只能放一个模组背包。");
                        if (edit.Count != 1 && (container.Name == "Armor" || container.Name == "Inventory" && NbtData.Number(found["Slot"]) is >= 100 and <= 103))
                            throw new BackendException("invalid_count", "护甲每格只能放一件。");
                        if (id.StartsWith("housebridge:") && edit.Count != 1) throw new BackendException("invalid_count", "房屋和选区工具只能单独存放。");
                        if (found["count"] is NbtInt count) count.Value = edit.Count!.Value;
                        else if (found["Count"] is NbtByte amount) amount.Value = (byte)edit.Count!.Value;
                        else if (modern && found["count"] is null) found.Add(new NbtInt("count", edit.Count!.Value));
                        else throw new BackendException("invalid_count", "无法识别物品数量类型。");
                        break;
                    case "vault-store":
                        PrepareDeposit(item);
                        Remove();
                        break;
                    case "remove": Remove(); break;
                    case "move": break;
                    default: throw new BackendException("invalid_operation", "未知的物品操作。");
                }
            }
            if (op is "move" or "add" or "vault-take")
            {
                var slot = edit.Slot ?? Enumerable.Range(0, size).FirstOrDefault(Free, -1);
                var gear = !bedrock && destName == "Inventory" && slot is >= 100 and <= 103 or 150;
                if (slot < 0 || slot >= size && !gear || !Free(slot))
                    throw new BackendException("occupied_slot", "没有可用空格，请先空出一个格子。");
                ValidatePlacement(item, destName, slot);
                toSlot = (destName, slot);
                if (origin is not null) Remove();
                if (destName is "Armor" or "Offhand") item.Remove("Slot");
                else NbtData.Set(item, ["Slot"], new NbtByte((byte)slot));
                if (bedrock) dest[slot] = item;
                else { if (dest.Count == 0) dest.ListType = NbtTagType.Compound; dest.Add(item); }
            }

            // Prepare a fully validated outgoing item before changing the vault.
            void PrepareDeposit(NbtCompound outgoing)
            {
                var id = NbtData.Text(outgoing["id"] ?? outgoing["Name"])!;
                depositPath = LibraryFile(Guid.NewGuid().ToString("N"), true);
                CheckDestination(depositPath);
                var one = new NbtCompound("") { new NbtList("Inventory", new[] { outgoing }) };
                var saved = PortableHouses.Filter(Current, one, requireComplete: true);
                if ((id == "housebridge:deployer" || bedrock && id.StartsWith("housebridge:")) && saved.Manifest.Houses is not { Length: > 0 })
                    throw new BackendException("missing_house", "暂存胶囊前需要先找回对应的房屋结构。");
                var details = new StoredItem(id, (int)(NbtData.Number(outgoing["count"] ?? outgoing["Count"]) ?? 1));
                deposit = saved with { Manifest = saved.Manifest with { StoredItem = details } };
            }

            bool Empty(NbtCompound x) => string.IsNullOrWhiteSpace(NbtData.Text(x["id"] ?? x["Name"])) ||
                NbtData.Text(x["id"] ?? x["Name"]) == "minecraft:air" || NbtData.Number(x["Count"] ?? x["count"]) == 0;
            bool Free(int slot) => bedrock
                ? slot < dest.Count && dest[slot] is NbtCompound x && Empty(x)
                : !dest.OfType<NbtCompound>().Any(i => NbtData.Number(i["Slot"]) == slot);
            void Remove()
            {
                if (bedrock)
                {
                    var previous = (origin![index] as NbtCompound)?["Slot"] as NbtByte;
                    origin[index] = BedrockVersionCatalog.EmptySlot(previous?.Value);
                }
                else if (container!.Adapter.StartsWith("trinkets")) origin![index] = new NbtCompound((string?)null);
                else origin!.RemoveAt(index);
            }

            int LogicalSlot(NbtCompound value, int fallback) => (int)(NbtData.Number(value["Slot"]) ?? fallback);

            int FindSlot(NbtList list, int slot)
            {
                for (var i = 0; i < list.Count; i++)
                    if (list[i] is NbtCompound value && !Empty(value) && LogicalSlot(value, i) == slot) return i;
                return -1;
            }

            void ValidateItem(string id, int count, string destination, int slot)
            {
                if (!bedrock) JavaVersionCatalog.ValidateItem(world, id, count, destination, slot);
                else if (bedrockPreset) BedrockVersionCatalog.ValidateItem(id, count, destination, slot);
            }

            void ValidatePlacement(NbtCompound value, string destination, int slot)
            {
                var count = (int)(NbtData.Number(value["count"] ?? value["Count"]) ?? 1);
                var gear = !bedrock && destination == "Inventory" && (slot is >= 100 and <= 103 or 150);
                if (slot < 0 || destination == "Inventory" && slot >= 36 && !gear || destination == ender && slot >= 27 ||
                    bedrock && (destination == "Armor" && slot >= 4 || destination == "Offhand" && slot >= 1))
                    throw new BackendException("invalid_slot", "目标格子超出物品栏范围。");
                if ((destination == "Armor" || gear && slot != 150) && count != 1)
                    throw new BackendException("invalid_count", "护甲每格只能放一件。");
                var id = NbtData.Text(value["id"] ?? value["Name"]);
                if (id is not null) ValidateItem(id, count, destination, slot);
                if (id?.StartsWith("housebridge:") == true && count != 1)
                    throw new BackendException("invalid_count", "房屋和选区工具只能单独存放。");
            }

            void SetLogicalSlot(NbtCompound value, string destination, int slot)
            {
                if (bedrock && (destination == "Armor" || destination == "Offhand")) value.Remove("Slot");
                else NbtData.Set(value, ["Slot"], new NbtByte((byte)slot));
            }

            NbtCompound EmptyFor(string destination, int slot)
            {
                if (!bedrock) return new NbtCompound("");
                return BedrockVersionCatalog.EmptySlot(destination is "Armor" or "Offhand" ? null : (byte)slot);
            }

            void SwapSlots(NbtList sourceList, int sourceIndex, string sourceName, int sourceSlot,
                NbtList targetList, int targetIndex, string targetName, int targetSlot,
                NbtCompound sourceItem, NbtCompound? targetItem)
            {
                SetLogicalSlot(sourceItem, targetName, targetSlot);
                if (ReferenceEquals(sourceList, targetList))
                {
                    if (targetIndex < 0)
                    {
                        if (bedrock && targetSlot < targetList.Count)
                        {
                            targetList[targetSlot] = sourceItem;
                            if (sourceSlot < sourceList.Count && sourceSlot != targetSlot) sourceList[sourceSlot] = EmptyFor(sourceName, sourceSlot);
                        }
                        else sourceList[sourceIndex] = sourceItem;
                        return;
                    }
                    if (targetIndex == sourceIndex) return;
                    targetItem ??= EmptyFor(sourceName, sourceSlot);
                    SetLogicalSlot(targetItem, sourceName, sourceSlot);
                    sourceList[sourceIndex] = targetItem;
                    sourceList[targetIndex] = sourceItem;
                    return;
                }
                if (bedrock)
                {
                    if (targetItem is null) sourceList[sourceIndex] = EmptyFor(sourceName, sourceSlot);
                    else { SetLogicalSlot(targetItem, sourceName, sourceSlot); sourceList[sourceIndex] = targetItem; }
                    if (targetSlot < targetList.Count) targetList[targetSlot] = sourceItem;
                    else targetList.Add(sourceItem);
                }
                else
                {
                    if (targetItem is null) sourceList.RemoveAt(sourceIndex);
                    else { SetLogicalSlot(targetItem, sourceName, sourceSlot); sourceList[sourceIndex] = targetItem; }
                    if (targetIndex >= 0) targetList[targetIndex] = sourceItem;
                    else targetList.Add(sourceItem);
                }
            }
        }
        if (bedrock && (fromSlot.Item1 == "Inventory" || toSlot.Item1 == "Inventory"))
            BedrockVersionCatalog.SyncMainhand(pack.Manifest, player);
        var result = PortableHouses.Filter(pack, player);
        if (consumedVaultFile is not null)
            Withdrawals.Take(consumedVaultFile, toSlot, deposit, depositPath);
        else if (op is "move" or "swap")
            Withdrawals.Swap(fromSlot, toSlot);
        else if (op is "vault-store" or "remove")
        {
            if (deposit is not null) PackageStore.Save(deposit, depositPath!);
            Withdrawals.Consume(fromSlot);
        }
        return result;
    }
}
