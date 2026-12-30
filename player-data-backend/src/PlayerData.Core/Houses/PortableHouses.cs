using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using fNbt;

namespace PlayerData.Core;

// Attach data only. Bedrock scripts and block definitions always come from the local installer.
internal static class PortableHouses
{
    const string Prefix = "housebridge:";
    internal static bool Valid(string? key, Edition edition) => key is not null &&
        (Regex.IsMatch(key, @"\Ah[0-9a-f]{32}\z") ||
         edition == Edition.Java && Regex.IsMatch(key, @"\Acapsule_[0-9a-f]{32}_[0-9]{1,10}\z"));

    internal static void Validate(NbtCompound structure, WorldInfo world)
    {
        if (world.Edition == Edition.Bedrock) BedrockStructures.Validate(structure);
        else
        {
            if (world.DataVersion != HouseInstaller.ForgeDataVersion ||
                NbtData.Number(structure["DataVersion"]) is long version && version != world.DataVersion)
                throw new BackendException("version_mismatch", "房屋胶囊与角色版本不匹配。");
            JavaStructures.Validate(structure);
        }
    }

    internal static IEnumerable<NbtCompound> Compounds(NbtTag node)
    {
        if (node is NbtCompound c) yield return c;
        if (node is NbtList list && list.ListType is not (NbtTagType.List or NbtTagType.Compound)) yield break;
        if (node is IEnumerable<NbtTag> children)
            foreach (var child in children)
                if (child is NbtCompound or NbtList)
                    foreach (var inner in Compounds(child)) yield return inner;
    }

    internal record Reference(NbtString? Value, string Key, string Name, bool Expanded, int? StandingOffset = null);

    // Follow house -> chest/entity -> backpack -> house links without loading a template twice.
    // Keep every referring tag so a collision can be rewritten in all copies before serialization.
    internal static List<Reference> Walk(IEnumerable<NbtTag> roots, Edition edition, JavaItemData items,
        Func<Reference, NbtCompound?> resolve)
    {
        var references = new List<Reference>();
        var seen = new HashSet<string>();
        var bags = new HashSet<NbtCompound>(ReferenceEqualityComparer.Instance);
        Scan(roots);
        for (var i = 0; i < references.Count; i++)
        {
            var link = references[i];
            if (!link.Expanded && seen.Add(link.Key) && resolve(link) is { } structure)
                Scan(JavaItemData.StructureRoots(structure));
        }
        return references;

        void Scan(IEnumerable<NbtTag> nodes)
        {
            var batch = nodes.ToArray();
            items.Scan(batch);
            references.AddRange(References(batch.Concat(items.Bags.Where(bags.Add)), edition));
        }
    }

    internal static void RequireNested(IEnumerable<NbtTag> roots, WorldInfo world, Dictionary<string, NbtCompound>? structures,
        Dictionary<string, NbtCompound>? files)
    {
        var items = JavaItemData.FromPackage(world, files);
        var links = Walk(roots, world.Edition, items, link => structures?.GetValueOrDefault(link.Key));
        if (links.Any(link => link.Expanded || structures?.ContainsKey(link.Key) != true))
            throw new BackendException("missing_house", "房屋内有已展开或缺少结构文件的胶囊。请先收回并从原世界重新导出。");
    }

    private static IEnumerable<Reference> References(IEnumerable<NbtTag> roots, Edition edition)
    {
        foreach (var item in roots.SelectMany(Compounds))
        {
            if (edition == Edition.Java && NbtData.Text(item["id"]) == Prefix + "deployer")
            {
                var tag = NbtData.At(item, ["tag", "HouseBridge"]) as NbtCompound;
                var house = tag?["House"] as NbtString;
                var key = house?.Value.StartsWith(Prefix, StringComparison.Ordinal) == true ? house.Value[Prefix.Length..] : "";
                yield return new(house, key, NbtData.Text(tag?["Name"]) ?? key, tag?["Expanded"] is not null, (tag?["StandingOffset"] as NbtInt)?.Value);
            }
            else if (edition == Edition.Bedrock && item["Name"] is NbtString name && name.Value.StartsWith(Prefix + "h", StringComparison.Ordinal))
                yield return new(name, name.Value[Prefix.Length..], name.Value, false);
        }
    }

    private static string FileName(WorldSnapshot world, string key) => world.Info.Edition == Edition.Java
        ? Path.Combine(HouseInstaller.JavaStructureFolder(world), key + ".nbt")
        : Path.Combine(world.Root, "behavior_packs", "housebridge", "structures", "housebridge", key + ".mcstructure");

    internal static PlayerPackage Filter(PlayerPackage pack, NbtCompound player, bool requireComplete = false)
    {
        var items = JavaItemData.FromPackage(pack.Manifest.Source, pack.ItemData);
        var references = Walk([player], pack.Manifest.Source.Edition, items, r => pack.Structures?.GetValueOrDefault(r.Key));
        var keys = references.Where(r => !r.Expanded).Select(r => r.Key).ToHashSet();
        var links = pack.Manifest.Houses?.Where(h => keys.Contains(h.Key)).ToArray();
        var structures = pack.Structures?.Where(p => keys.Contains(p.Key)).ToDictionary();
        if (requireComplete)
        {
            items.RequireComplete();
            if (references.Any(r => r.Expanded)) throw new BackendException("expanded_house", "请先收回物品内已展开的房屋。");
            if (keys.Count != (structures?.Count ?? 0)) throw new BackendException("missing_house", "暂存前需要先找回对应的房屋结构。");
        }
        return items.Bind(new(pack.Manifest with { Houses = links }, player, structures));
    }

    public static PlayerPackage Capture(WorldSnapshot world, string playerId, List<string> warnings, string? originalPath = null)
    {
        var player = world.ReadPlayer(playerId);
        var (items, links, structures) = CaptureAttachments(world, [player], warnings);
        var game = world.Info.Edition == Edition.Java ? ItemImages.GameFolder(originalPath ?? world.Root) : null;
        var manifest = new PackageManifest(links.Length == 0 ? 1 : 2, world.Info, playerId, DateTimeOffset.UtcNow,
            links.Length == 0 ? null : links, ResourcePackFolder: game is null ? null : new DirectoryInfo(game).Name);
        return items.Bind(new(manifest, player, structures));
    }

    internal static (JavaItemData Items, HouseLink[] Links, Dictionary<string, NbtCompound> Structures)
        CaptureAttachments(WorldSnapshot world, IEnumerable<NbtTag> roots, List<string> warnings)
    {
        var edition = world.Info.Edition;
        var structures = new Dictionary<string, NbtCompound>();
        var links = new List<HouseLink>();
        var items = new JavaItemData(world.Info, new JavaItemStorage(world).Lookup);
        var references = Walk(roots, edition, items, reference =>
        {
            var key = reference.Key;
            if (!Valid(key, edition)) { warnings.Add("部署物品的房屋编号无效，无法随角色携带。"); return null; }
            var file = FileName(world, key);
            if (!File.Exists(file) || !WorldSnapshot.Overlaps(world.Root, file))
            {
                warnings.Add($"没有找到房屋「{reference.Name}」的结构文件，迁移前请检查源世界。");
                return null;
            }
            var link = new HouseLink(key, reference.Name, reference.StandingOffset.HasValue, reference.StandingOffset);
            if (edition == Edition.Bedrock)
            {
                var catalog = Path.Combine(world.Root, "behavior_packs", "housebridge", "housebridge-catalog.json");
                if (!File.Exists(catalog) || JsonNode.Parse(File.ReadAllText(catalog))?[Prefix + key] is not JsonObject record)
                { warnings.Add("缺少基岩版部署方块目录项：" + key); return null; }
                link = new(key, record["name"]?.GetValue<string>() ?? key, record["includesAir"]?.GetValue<bool>() ?? true, record["standingOffset"]?.GetValue<int>());
            }
            var structure = NbtData.Read(File.ReadAllBytes(file), edition, edition == Edition.Java ? NbtCompression.GZip : NbtCompression.None);
            Validate(structure, world.Info);
            structures.Add(key, structure);
            links.Add(link);
            return structure;
        });
        foreach (var reference in references.Where(r => r.Expanded))
            warnings.Add($"请先在源世界收回已展开的房屋「{reference.Name}」。");
        return (items, links.ToArray(), structures);
    }

    // Only walk the actual copied tags. A pre-existing item in a merge must retain its own template.
    public static Action? Transfer(PlayerPackage source, WorldSnapshot target, NbtCompound before, NbtCompound result,
        List<NbtTag> imported, List<string> conflicts, List<string> warnings, List<Change> changes,
        HashSet<(string Kind, string Id)> content)
    {
        var edition = target.Info.Edition;
        if (edition == Edition.Java)
        {
            var expanded = References([before], edition).Where(r => r.Expanded).ToArray();
            if (expanded.Length > 0 && expanded.Any(r => !References([result], edition).Any(x => x.Expanded && x.Key == r.Key)))
                conflicts.Add("目标玩家持有已展开的房屋，请先收回，或改为补入空槽。");
        }
        return PrepareAttachments(target, source.Manifest.Houses, source.Structures, source.ItemData, imported,
            conflicts, warnings, changes, content);
    }

    internal static Action? PrepareAttachments(WorldSnapshot target, HouseLink[]? links,
        Dictionary<string, NbtCompound>? structures, Dictionary<string, NbtCompound>? files, List<NbtTag> imported,
        List<string> conflicts, List<string> warnings, List<Change> changes, HashSet<(string Kind, string Id)> content,
        List<HousePackage>? standaloneBedrock = null)
    {
        var edition = target.Info.Edition;
        var items = JavaItemData.FromPackage(target.Info, files, clone: true);
        var selected = new Dictionary<string, NbtCompound>();
        var parents = new HashSet<string>();
        var groups = Walk(imported, edition, items, reference =>
        {
            if (structures?.GetValueOrDefault(reference.Key) is not { } structure) return null;
            // Remapping must not mutate the draft or a second preview of the same package.
            if (References(JavaItemData.StructureRoots(structure), edition).Any()) parents.Add(reference.Key);
            var incoming = files is not null || parents.Contains(reference.Key) ? (NbtCompound)structure.Clone() : structure;
            selected.Add(reference.Key, incoming);
            return incoming;
        }).GroupBy(r => r.Key).ToArray();
        imported.AddRange(items.Bags);
        var installItems = new JavaItemStorage(target).Prepare(items, conflicts, warnings, changes);
        var selector = edition == Edition.Bedrock && imported.SelectMany(Compounds).Any(c =>
            NbtData.At(c, ["tag", "display", "Lore"]) is NbtList lore && lore.Any(t => NbtData.Text(t) == "HouseBridge:selector:v1"));
        if (groups.Length == 0 && !selector) return installItems;
        if (edition == Edition.Bedrock) HouseInstaller.CheckAddon(target, conflicts, warnings);
        else if (selected.Values.Any(s => HouseInstaller.NeedsWideCapsule(BlockPos.FromNbt(s["size"]))))
            warnings.Add(HouseInstaller.WideNotice);
        else warnings.Add(groups.Any(g => g.Any(r => r.StandingOffset.HasValue))
            ? "按站立高度展开并清空室内，需要在目标客户端和服务端安装 HouseBridge 0.3.1 或更高版本（Forge 1.20.1）。"
            : "展开房屋需要在目标客户端和服务端安装 HouseBridge 0.3.1（Forge 1.20.1）。");
        var bedrock = standaloneBedrock ?? [];
        var java = new Dictionary<string, byte[]>();
        // Allocate every destination first. A later collision can change a reference deep
        // inside an earlier template. Do not serialize the parent until all links are final.
        var reserved = selected.Keys.ToHashSet();
        var destinations = new Dictionary<string, string>();
        foreach (var group in groups)
        {
            var key = group.Key;
            var label = group.First().Name;
            if (group.Any(r => r.Expanded))
            { conflicts.Add($"房屋「{label}」已展开，请先在源世界收回再重新导出。"); continue; }
            if (!Valid(key, edition) || !selected.TryGetValue(key, out var structure))
            { conflicts.Add($"角色包缺少房屋「{label}」的有效结构，请从源世界重新导出或移除该物品。"); continue; }
            var path = FileName(target, key);
            if (File.Exists(path))
            {
                var bytes = NbtData.Write(structure, edition, edition == Edition.Java ? NbtCompression.GZip : NbtCompression.None);
                // Older Forge releases delete capsule_* when one user repacks it.
                var independent = key.StartsWith("capsule_", StringComparison.Ordinal) || parents.Contains(key);
                if (independent || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                {
                    var hash = SHA256.HashData(bytes);
                    for (;;)
                    {
                        key = "h" + Convert.ToHexStringLower(hash)[..32];
                        path = FileName(target, key);
                        if (!reserved.Contains(key) && (!File.Exists(path) ||
                            !independent && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))) break;
                        hash = SHA256.HashData(hash);
                    }
                    reserved.Add(key);
                    foreach (var reference in group) reference.Value!.Value = Prefix + key;
                    warnings.Add($"房屋「{label}」与目标同名，已分配独立编号并保留原建筑。");
                }
            }
            destinations.Add(group.Key, key);
        }
        foreach (var (original, key) in destinations)
        {
            var structure = selected[original];
            var link = links!.Single(h => h.Key == original);
            changes.Add(new("house/" + key, null, link.Name));
            if (edition == Edition.Java)
            {
                var path = FileName(target, key);
                if (!File.Exists(path)) java.Add(path, NbtData.Write(structure, edition, NbtCompression.GZip));
                foreach (var block in ((NbtList)structure["palette"]!).OfType<NbtCompound>())
                    if (NbtData.Text(block["Name"]) is string name) content.Add(("block", name));
                foreach (var entity in ((NbtList)structure["entities"]!).OfType<NbtCompound>())
                    if (NbtData.Text(NbtData.At(entity, ["nbt", "id"])) is string id) content.Add(("entity_type", id));
                imported.AddRange(JavaItemData.StructureRoots(structure));
                continue;
            }
            var size = BlockPos.FromNbt(structure["size"]);
            bedrock.Add(new(new(1, key[1..], link.Name, target.Info, "minecraft:overworld",
                new BlockBox(new(), size - new BlockPos(1, 1, 1)), "character", link.IncludesAir, DateTimeOffset.UtcNow, [], StandingOffset: link.StandingOffset), structure));
        }
        return () =>
        {
            if (target.ReadOnly) throw new InvalidOperationException("不能修改原存档。");
            installItems?.Invoke();
            if (standaloneBedrock is null && (bedrock.Count > 0 || selector)) HouseInstaller.InstallAddon(target, bedrock);
            foreach (var (path, bytes) in java)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) file.Write(bytes);
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                    throw new BackendException("verification_failed", "房屋结构写入后回读不一致，未输出世界。");
            }
        };
    }
}
