using System.Security.Cryptography;
using System.Text.Json;
using fNbt;
using PlayerData.Core;

// Real Java save round trip: character edit and import, then house export and import, written only into new copies under output.
internal static class JavaLive
{
    public static int Run(string source, string output)
    {
        Directory.CreateDirectory(output);
        var sourceBefore = Fingerprints(source);
        var service = new BackendService();
        object Call(object command) => service.Execute(JsonSerializer.SerializeToElement(command, Json.Options));

        var originalPath = Path.Combine(output, "original.mcplayer");
        var editedPath = Path.Combine(output, "edited.mcplayer");
        Call(new { command = "export", world = source, player = "local", output = originalPath });
        var original = PackageStore.Load(originalPath);
        var inventory = (NbtList)original.Player["Inventory"]!;
        // Take one item off the first stack of two or more; a player without such a stack gains one experience level instead.
        var index = Enumerable.Range(0, inventory.Count).FirstOrDefault(i => inventory[i] is NbtCompound item && (NbtData.Number(item["count"]) ?? NbtData.Number(item["Count"])) > 1, -1);
        string[] editPath; string field; long count, changedTo; string snbt;
        if (index >= 0)
        {
            var stack = (NbtCompound)inventory[index];
            field = stack["count"] is not null ? "count" : "Count"; count = NbtData.Number(stack[field])!.Value; changedTo = count - 1;
            editPath = ["Inventory", index.ToString(), field]; snbt = stack[field] is NbtByte ? changedTo + "b" : changedTo.ToString();
        }
        else
        {
            field = "XpLevel"; count = NbtData.Number(original.Player[field]) ?? throw new Exception("Player has neither a stack above 1 nor XpLevel.");
            changedTo = count + 1; editPath = [field]; snbt = changedTo.ToString();
        }
        Call(new { command = "edit", package = originalPath, output = editedPath, edits = new[] { new EditOperation("set", editPath, snbt) } });
        var shown = JsonSerializer.Serialize(Call(new { command = "show", package = editedPath }), Json.Options);
        var sections = new List<string> { "inventory", "equipment", "enderChest", "experience", "vitals" };
        if (shown.Contains("curios-1.20.1") || shown.Contains("curios-1.21.1")) sections.Add("curios");
        if (shown.Contains("trinkets-1.20.1")) sections.Add("trinkets");
        var options = new ImportOptions("replace", [.. sections]);
        var plan = (ImportPlan)Call(new { command = "plan-import", package = editedPath, target = source, player = "local", options });
        if (!plan.CanApply) throw new Exception("Import plan refused: " + string.Join("；", plan.Conflicts));

        var characterWorld = Path.Combine(output, "1-character");
        Call(new { command = "import", package = editedPath, target = source, player = "local", options, output = characterWorld });
        var editedPackage = PackageStore.Load(editedPath);
        var edited = editedPackage.Player;
        string uuid;
        string[] storageChanges;
        using (var result = WorldSnapshot.Open(characterWorld, readOnly: true))
        {
            var actual = result.ReadPlayer("local");
            storageChanges = CheckStorage(result, editedPackage.ItemData, edited, actual);
            if (!NbtData.Equal(actual, edited)) throw new Exception("Imported player differs from edited package.");
            uuid = WorldSnapshot.Uuid(actual) ?? throw new Exception("Imported player has no UUID.");
        }
        var mirror = Path.Combine(characterWorld, "playerdata", uuid + ".dat");
        var mirrorSynced = File.Exists(mirror) && NbtData.Equal(NbtData.Read(File.ReadAllBytes(mirror), Edition.Java), edited);
        if (File.Exists(Path.Combine(source, "playerdata", uuid + ".dat")) && !mirrorSynced) throw new Exception("Local player mirror in playerdata is stale.");
        var characterFiles = Fingerprints(characterWorld);
        var characterChanged = Changed(sourceBefore, characterFiles);
        var allowed = new[] { "level.dat", "playerdata/" + uuid + ".dat", "session.lock" };
        if (characterChanged.Except(allowed).Except(storageChanges).Any()) throw new Exception("Unexpected files changed by character import: " + string.Join(", ", characterChanged.Except(allowed).Except(storageChanges)));
        if (!NbtData.Equal(WithoutPlayer(Path.Combine(source, "level.dat")), WithoutPlayer(Path.Combine(characterWorld, "level.dat")))) throw new Exception("level.dat changed outside Data.Player.");

        // Prefer a box around the nearest filled container within 4 chunks so container NBT is exercised on real data.
        object selection = NearestContainerBox(source, 4) is { } box ? new { mode = "box", bounds = box } : new { mode = "around-player", radius = 6, up = 8, down = 3 };
        var housePath = Path.Combine(output, "house.mchouse");
        Call(new { command = "house-export", world = source, player = "local", name = "实机验证", selection, includeAir = true, output = housePath });
        var house = HouseStore.Load(housePath);
        var entities = 0; var containers = 0;
        using (var world = WorldSnapshot.Open(source, true, readOnly: true))
        {
            var reader = HouseService.Reader(world, house.Manifest.Dimension);
            foreach (var block in ((NbtList)house.Structure["blocks"]!).OfType<NbtCompound>().Where(b => b["nbt"] is not null))
            {
                var raw = (NbtCompound)reader.Get(house.Manifest.Bounds.Min + BlockPos.FromNbt(block["pos"])).Entity!.Clone();
                raw.Name = "nbt"; foreach (var axis in new[] { "x", "y", "z" }) raw.Remove(axis);
                if (!NbtData.Equal(raw, block["nbt"])) throw new Exception("Block entity differs from source chunk at " + block["pos"]);
                entities++; if (raw["Items"] is NbtList { Count: > 0 }) containers++;
            }
        }
        var housePlan = (ImportPlan)Call(new { command = "house-plan-import", package = housePath, target = characterWorld, player = "local" });
        if (!housePlan.CanApply) throw new Exception("House plan refused: " + string.Join("；", housePlan.Conflicts));
        var finalWorld = Path.Combine(output, "2-character-and-house");
        var installed = JsonSerializer.Serialize(Call(new { command = "house-import", package = housePath, target = characterWorld, player = "local", output = finalWorld }), Json.Options);
        var finalChanged = Changed(characterFiles, Fingerprints(finalWorld));
        var structure = finalChanged.SingleOrDefault(p => p.StartsWith("generated/housebridge/")) ?? throw new Exception("House structure file not installed.");
        var installedStructure = NbtData.Read(File.ReadAllBytes(Path.Combine(finalWorld, structure)), Edition.Java);
        using (var final = WorldSnapshot.Open(finalWorld, readOnly: true))
            storageChanges = CheckStorage(final, house.ItemData, house.Structure, installedStructure);
        // Forge 1.20.1 targets also receive the HouseBridge items in Data.Player and its playerdata mirror.
        if (finalChanged.Except([structure, .. allowed, .. storageChanges]).Any()) throw new Exception("Unexpected files changed by house import: " + string.Join(", ", finalChanged));
        if (!NbtData.Equal(WithoutPlayer(Path.Combine(characterWorld, "level.dat")), WithoutPlayer(Path.Combine(finalWorld, "level.dat")))) throw new Exception("House import changed level.dat outside Data.Player.");
        if (!NbtData.Equal(installedStructure, house.Structure)) throw new Exception("Installed structure differs from house package.");

        var sourceAfter = Fingerprints(source);
        if (Changed(sourceBefore, sourceAfter).Length != 0) throw new Exception("Source world changed during live verification.");
        var size = house.Manifest.Bounds.Size; var placeAt = house.Manifest.Bounds.Min + new BlockPos(size.X + 4, 0, 0);
        var report = new
        {
            source, world = original.Manifest.Source, edit = new { path = editPath, before = count, after = changedTo },
            sections, planWarnings = plan.Warnings, characterChangedFiles = characterChanged, localMirrorSynced = mirrorSynced,
            house = new { house.Manifest.Bounds, size, blockEntities = entities, filledContainers = containers, structure },
            placeCommand = $"/place template housebridge:h{house.Manifest.Id} {placeAt.X} {placeAt.Y} {placeAt.Z}", houseImportResult = JsonDocument.Parse(installed).RootElement,
            outputs = new { characterWorld, finalWorld }, sourceUnchanged = true, gameRuntimeTested = false
        };
        File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(report, Json.Options));
        Console.WriteLine(JsonSerializer.Serialize(report, Json.Options));
        return 0;
    }
    private static NbtCompound WithoutPlayer(string levelDat)
    {
        var root = NbtData.Read(File.ReadAllBytes(levelDat), Edition.Java); ((NbtCompound)root["Data"]!).Remove("Player"); return root;
    }
    // Saved entities within radiusChunks of the local player, nearest first, to pick a live box that carries entities.
    internal static object NearbyEntities(string source, int radiusChunks)
    {
        using var world = WorldSnapshot.Open(source, true, readOnly: true);
        var player = world.ReadPlayer("local"); var at = BlockPos.FromNbt(player["Pos"]); var dimension = HouseService.Dimension(Edition.Java, player);
        var reader = (JavaBlocks)HouseService.Reader(world, dimension);
        var found = Enumerable.Range(-radiusChunks, 2 * radiusChunks + 1).SelectMany(dx => Enumerable.Range(-radiusChunks, 2 * radiusChunks + 1).Select(dz => ((at.X >> 4) + dx, (at.Z >> 4) + dz)))
            .SelectMany(c => { try { return reader.Entities(c.Item1, c.Item2) ?? []; } catch (BackendException) { return []; } })
            .Select(e => (id: NbtData.Text(e["id"]), pos: ((NbtList)e["Pos"]!).Select(t => ((NbtDouble)t).Value).ToArray(), name: NbtData.Text(e["CustomName"])))
            .OrderBy(e => Math.Abs(e.pos[0] - at.X) + Math.Abs(e.pos[1] - at.Y) + Math.Abs(e.pos[2] - at.Z)).Take(60)
            .Select(e => new { e.id, x = e.pos[0], y = e.pos[1], z = e.pos[2], e.name }).ToArray();
        return new { player = at, dimension, entities = found };
    }
    // After /place of a house at origin and a save: pair each packaged entity with an unpaired saved entity of the same id nearest its expected spot, and list the fields that differ.
    public static int CompareEntities(string world, string housePath, string dimension, BlockPos origin, string output)
    {
        var house = HouseStore.Load(housePath); var size = house.Manifest.Bounds.Size;
        var wanted = ((NbtList)house.Structure["entities"]!).OfType<NbtCompound>().Where(e => NbtData.At(e, ["nbt", "id"]) is NbtString).ToArray();
        var placed = new List<NbtCompound>();
        using (var snapshot = WorldSnapshot.Open(world, true, readOnly: true))
        {
            var reader = (JavaBlocks)HouseService.Reader(snapshot, dimension);
            for (var cx = (origin.X - 16) >> 4; cx <= (origin.X + size.X + 16) >> 4; cx++) for (var cz = (origin.Z - 16) >> 4; cz <= (origin.Z + size.Z + 16) >> 4; cz++) placed.AddRange(reader.Entities(cx, cz) ?? []);
        }
        double[] Pos(NbtTag? list) => ((NbtList)list!).Select(t => ((NbtDouble)t).Value).ToArray();
        var free = placed.ToList(); var pairs = new List<object>(); var missing = new List<string>();
        foreach (var entity in wanted)
        {
            var nbt = (NbtCompound)entity["nbt"]!; var id = NbtData.Text(nbt["id"])!; var rel = Pos(entity["pos"]); var expect = new[] { origin.X + rel[0], origin.Y + rel[1], origin.Z + rel[2] };
            var match = free.Where(p => NbtData.Text(p["id"]) == id).OrderBy(p => Pos(p["Pos"]).Zip(expect).Sum(z => Math.Abs(z.First - z.Second))).FirstOrDefault();
            if (match is null) { missing.Add(id); continue; }
            free.Remove(match);
            var got = Pos(match["Pos"]);
            pairs.Add(new { id, expected = expect, placed = got, distance = Math.Sqrt(got.Zip(expect).Sum(z => (z.First - z.Second) * (z.First - z.Second))),
                lost = nbt.Names.Except(match.Names).Order().ToArray(), added = match.Names.Except(nbt.Names).Order().ToArray(),
                changed = nbt.Names.Intersect(match.Names).Where(n => !NbtData.Equal(nbt[n], match[n])).Order().ToArray() });
        }
        var report = new { world, dimension, origin, packaged = wanted.Length, savedNearby = placed.Count, missing, pairs, passed = missing.Count == 0 };
        File.WriteAllText(output, JsonSerializer.Serialize(report, Json.Options)); Console.WriteLine(JsonSerializer.Serialize(report, Json.Options));
        return report.passed ? 0 : 1;
    }
    internal static BlockBox? NearestContainerBox(string source, int radiusChunks)
    {
        using var world = WorldSnapshot.Open(source, true, readOnly: true);
        var player = world.ReadPlayer("local"); var at = BlockPos.FromNbt(player["Pos"]);
        var blocks = (JavaBlocks)HouseService.Reader(world, HouseService.Dimension(Edition.Java, player));
        var nearest = Enumerable.Range(-radiusChunks, 2 * radiusChunks + 1).SelectMany(dx => Enumerable.Range(-radiusChunks, 2 * radiusChunks + 1).Select(dz => ((at.X >> 4) + dx, (at.Z >> 4) + dz)))
            .SelectMany(c => { try { return blocks.BlockEntities(c.Item1, c.Item2); } catch (BackendException) { return []; } })
            .Where(e => e["Items"] is NbtList { Count: > 0 })
            .Select(e => new BlockPos((int)NbtData.Number(e["x"])!, (int)NbtData.Number(e["y"])!, (int)NbtData.Number(e["z"])!))
            .OrderBy(p => Math.Abs(p.X - at.X) + Math.Abs(p.Y - at.Y) + Math.Abs(p.Z - at.Z)).Cast<BlockPos?>().FirstOrDefault();
        return nearest is { } c ? new BlockBox(c - new BlockPos(2, 1, 2), c + new BlockPos(2, 2, 2)) : null;
    }
    // After the game placed a house with /place template at origin and saved, compare what the game wrote with the house package.
    public static int CompareHouse(string world, string housePath, string dimension, BlockPos origin, string output)
    {
        var house = HouseStore.Load(housePath);
        var palette = ((NbtList)house.Structure["palette"]!).OfType<NbtCompound>().ToArray();
        var stateMismatches = new List<string>(); var itemMismatches = new List<string>(); var otherFieldDiffs = new List<string>();
        var blocks = ((NbtList)house.Structure["blocks"]!).OfType<NbtCompound>().ToArray();
        using (var snapshot = WorldSnapshot.Open(world, true, readOnly: true))
        {
            var reader = HouseService.Reader(snapshot, dimension);
            foreach (var block in blocks)
            {
                var at = origin + BlockPos.FromNbt(block["pos"]); var cell = reader.Get(at);
                var expected = (NbtCompound)palette[(int)NbtData.Number(block["state"])!].Clone(); var actual = (NbtCompound)cell.State.Clone();
                expected.Name = actual.Name = null;
                if (!NbtData.Equal(expected, actual)) stateMismatches.Add($"{at}: {expected.ToSnbt()} -> {actual.ToSnbt()}");
                if (block["nbt"] is not NbtCompound wanted) continue;
                if (cell.Entity is null) { itemMismatches.Add($"{at}: block entity missing"); continue; }
                var got = (NbtCompound)cell.Entity.Clone(); got.Name = "nbt"; foreach (var axis in new[] { "x", "y", "z" }) got.Remove(axis);
                if (!NbtData.Equal(wanted["Items"], got["Items"])) itemMismatches.Add($"{at}: Items differ");
                foreach (var name in wanted.Names.Union(got.Names).Where(n => n != "Items" && !NbtData.Equal(wanted[n], got[n]))) otherFieldDiffs.Add($"{at}: {name}");
            }
        }
        var report = new { world, dimension, sourceDimension = house.Manifest.Dimension, origin, blocks = blocks.Length, blockEntities = blocks.Count(b => b["nbt"] is not null), stateMismatches, itemMismatches, otherFieldDiffs, passed = stateMismatches.Count == 0 && itemMismatches.Count == 0 };
        File.WriteAllText(output, JsonSerializer.Serialize(report, Json.Options)); Console.WriteLine(JsonSerializer.Serialize(report, Json.Options));
        return report.passed ? 0 : 1;
    }
    // Normalize an incoming reference only after looking up the new record and comparing its full contents.
    private static string[] CheckStorage(WorldSnapshot world, Dictionary<string,NbtCompound>? files, NbtCompound expected, NbtCompound actual)
    {
        if (files is null) return [];
        var allowed = new HashSet<string>();
        var mapping = new Dictionary<string,string>();
        var modern = world.Info.DataVersion == 3955;
        var storage = new JavaItemStorage(world);
        CheckLinks(expected, actual);
        return allowed.ToArray();

        void CheckLinks(NbtCompound before, NbtCompound after)
        {
            var pairs = PortableHouses.Compounds(before).Zip(PortableHouses.Compounds(after));
            foreach (var (from, to) in pairs)
            {
                if (NbtData.Text(from["id"]) is not { } id) continue;
                var bag = JavaItemData.IsBackpack(id);
                var type = JavaItemData.MapType(id,world.Info);
                if (!bag && type is null) continue;
                string[] path = [modern ? "components" : "tag", bag ? modern ? "sophisticatedcore:storage_uuid" : "contentsUuid"
                    : modern ? "minecraft:map_id" : "map"];
                string? Key(NbtCompound stack) => bag ? JavaItemData.BagKey(NbtData.At(stack,path))
                    : type + "_" + NbtData.Number(NbtData.At(stack,path));
                if (Key(from) is not string oldKey || !files.TryGetValue(oldKey, out var record) || Key(to) is not string newKey) continue;
                if (mapping.TryGetValue(oldKey, out var seen) && newKey != seen) throw new Exception("Multiple resolutions for " + oldKey);
                if (mapping.TryAdd(oldKey,newKey))
                {
                    var saved = storage.Lookup(newKey) ?? throw new Exception("No storage found for " + newKey);
                    var expectedRecord = (NbtCompound)record.Clone();
                    if (bag)
                    {
                        allowed.Add("data/sophisticatedbackpacks.dat");
                        NbtData.Set(expectedRecord, ["uuid"], saved["uuid"]);
                        CheckLinks(expectedRecord, saved);
                    }
                    else { allowed.Add("data/" + newKey + ".dat"); allowed.Add("data/idcounts.dat"); }
                    if (!NbtData.Equal(expectedRecord,saved)) throw new Exception("Transferred content differs for " + newKey);
                }
                if (oldKey != newKey) NbtData.Set(from,path,NbtData.At(to,path));
            }
        }
    }

    private static string[] Changed(Dictionary<string, string> before, Dictionary<string, string> after) =>
        before.Keys.Union(after.Keys).Where(k => !before.TryGetValue(k, out var a) || !after.TryGetValue(k, out var b) || a != b).Order().ToArray();
    private static Dictionary<string, string> Fingerprints(string root) => Directory.GetFiles(root, "*", SearchOption.AllDirectories)
        .ToDictionary(x => Path.GetRelativePath(root, x).Replace('\\', '/'), x => { using var stream = File.OpenRead(x); return Convert.ToHexString(SHA256.HashData(stream)); });
}
