using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using fNbt;
using PlayerData.Core;

if (args is ["--live", var liveWorld, var liveOutput]) return LiveVerification.Run(liveWorld, liveOutput);
if (args is ["--house-engine", var engineFixture, var engineRoot]) return HouseEngine.Prepare(engineFixture, engineRoot);
if (args is ["--read-house-engine", var savedEngine]) return HouseEngine.Read(savedEngine);
if (args is ["--house-live", var houseWorld, var houseOutput]) return HouseLive.Run(houseWorld, houseOutput);
if (args is ["--java-live", var javaWorld, var javaOutput]) return JavaLive.Run(javaWorld, javaOutput);
if (args is ["--java-nearest-container", var searchWorld, var searchChunks])
{
    Console.WriteLine(JsonSerializer.Serialize(new { bounds = JavaLive.NearestContainerBox(searchWorld, int.Parse(searchChunks)) }, Json.Options));
    return 0;
}
if (args is ["--java-house-compare", var placedWorld, var placedHouse, var placedDimension, var px, var py, var pz, var compareOutput])
    return JavaLive.CompareHouse(placedWorld, placedHouse, placedDimension, new(int.Parse(px), int.Parse(py), int.Parse(pz)), compareOutput);
if (args is ["--java-entities-near", var nearWorld, var nearChunks])
{
    Console.WriteLine(JsonSerializer.Serialize(JavaLive.NearbyEntities(nearWorld, int.Parse(nearChunks)), Json.Options));
    return 0;
}
if (args is ["--java-entity-compare", var entityWorld, var entityHouse, var entityDimension, var ex, var ey, var ez, var entityOutput])
    return JavaLive.CompareEntities(entityWorld, entityHouse, entityDimension, new(int.Parse(ex), int.Parse(ey), int.Parse(ez)), entityOutput);

var isolated = args.FirstOrDefault() == "--save-safety";
if (isolated && (args.Length != 2 || string.IsNullOrWhiteSpace(args[1])))
    throw new ArgumentException("请为 --save-safety 指定一个全新的临时目录。");
var run = Path.GetFullPath(isolated ? args[1] : args.FirstOrDefault() ?? Path.Combine("test-results", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")));
if (isolated)
{
    if (Directory.Exists(run) || File.Exists(run)) throw new IOException("存档安全测试需要全新的临时目录。");
    Environment.SetEnvironmentVariable("MC_PLAYER_LIBRARY", Path.Combine(run, "library"));
}
Directory.CreateDirectory(run);
var service = new BackendService();
var results = new List<object>();
var failed = 0;
var sourcePlayer = JavaPlayer(1, "minecraft:diamond", 3);
var targetPlayer = JavaPlayer(10, "minecraft:bread", 5);
var javaSource = JavaWorld("java-source", sourcePlayer);
var javaTarget = JavaWorld("java-target", targetPlayer);
var sourceBefore = Files(javaSource);
var targetBefore = Files(javaTarget);
var packagePath = Path.Combine(run, "source.mcplayer");
var editedPath = Path.Combine(run, "edited.mcplayer");

Test("Java export preserves unknown types, long values, empty-list type and Unicode", () =>
{
    Call(new { command = "export", world = javaSource, player = "local", output = packagePath });
    var package = PackageStore.Load(packagePath);
    Check(NbtData.Equal(package.Player, sourcePlayer), "export changed NBT");
    Check(((NbtList)((NbtCompound)package.Player["UnknownMod"]!)["Empty"]!).ListType == NbtTagType.Long, "empty list type lost");
});
Test("Typed edit changes only requested count", () =>
{
    Call(new { command = "edit", package = packagePath, output = editedPath, edits = new[] { new EditOperation("set", ["Inventory", "0", "Count"], "16b") } });
    var edited = PackageStore.Load(editedPath);
    var expected = (NbtCompound)sourcePlayer.Clone(); NbtData.Set(expected, ["Inventory", "0", "Count"], new NbtByte(16));
    Check(NbtData.Equal(edited.Player, expected), "unrelated tag changed");
});
Test("Type mismatch is rejected without output", () =>
{
    var output = Path.Combine(run, "invalid.mcplayer");
    Expect("type_mismatch", () => Call(new { command = "edit", package = packagePath, output, edits = new[] { new EditOperation("set", ["Inventory", "0", "Count"], "16") } }));
    Check(!File.Exists(output), "invalid output created");
});
Test("Java preview and import preserve identity, equipment, coordinates and world files", () =>
{
    var output = Path.Combine(run, "java-imported");
    var options = new ImportOptions("replace", ["inventory"]);
    var preview = (ImportPlan)Call(new { command = "plan-import", package = editedPath, target = javaTarget, player = "local", options });
    Check(preview.CanApply && preview.Changes.Length > 0, "missing preview");
    Call(new { command = "import", package = editedPath, target = javaTarget, player = "local", options, output });
    using var world = WorldSnapshot.Open(output);
    var player = world.ReadPlayer("local");
    foreach (var key in new[] { "UUID", "Pos", "XpTotal", "Health", "UnknownMod", "EnderItems" }) Check(NbtData.Equal(player[key], targetPlayer[key]), "unexpected change: " + key);
    var inventory = (NbtList)player["Inventory"]!;
    Check(inventory.OfType<NbtCompound>().Any(x => NbtData.Text(x["id"]) == "minecraft:diamond" && NbtData.Number(x["Count"]) == 16), "edited item missing");
    Check(NbtData.Equal(inventory.OfType<NbtCompound>().Single(x => NbtData.Number(x["Slot"]) == 100), ((NbtList)targetPlayer["Inventory"]!)[1]), "armor changed");
    var mirrored = NbtData.Read(File.ReadAllBytes(Path.Combine(output, "playerdata", WorldSnapshot.Uuid(targetPlayer) + ".dat")), Edition.Java);
    Check(NbtData.Equal(player, mirrored), "local player mirror stale");
    foreach (var key in targetBefore.Keys.Where(x => x != "level.dat" && x != "playerdata/" + WorldSnapshot.Uuid(targetPlayer) + ".dat"))
        Check(File.ReadAllBytes(Path.Combine(output, key)).SequenceEqual(targetBefore[key]), "world file changed: " + key);
});
Test("Merge preserves target items, equipment and selected slot", () =>
{
    var source = PackageStore.Load(packagePath);
    var prepared = Migration.Prepare(source, source.Manifest.Source, targetPlayer, new ImportOptions("merge", ["inventory"]));
    Check(prepared.Plan.CanApply, "merge refused");
    var items = ((NbtList)prepared.Player["Inventory"]!).OfType<NbtCompound>().ToArray();
    Check(items.Length == 3 && NbtData.Text(items.Single(x => NbtData.Number(x["Slot"]) == 0)["id"]) == "minecraft:bread", "target overwritten");
    Check(NbtData.Text(items.Single(x => NbtData.Number(x["Slot"]) == 1)["id"]) == "minecraft:diamond", "free slot not used");
    Check(NbtData.Equal(prepared.Player["SelectedItemSlot"], targetPlayer["SelectedItemSlot"]), "selection changed");
});
Test("Full inventory produces a conflict and no world output", () =>
{
    var full = (NbtCompound)targetPlayer.Clone();
    NbtData.Set(full, ["Inventory"], new NbtList("Inventory", Enumerable.Range(0, 36).Select(i => JavaItem(i, "minecraft:stone", 64))));
    var target = JavaWorld("java-full", full);
    var output = Path.Combine(run, "must-not-exist");
    Expect("import_conflict", () => Call(new { command = "import", package = packagePath, target, player = "local", options = new ImportOptions("merge", ["inventory"]), output }));
    Check(!Directory.Exists(output), "partial world published");
});
Test("Version mismatch and duplicate slots are rejected", () =>
{
    var package = PackageStore.Load(packagePath);
    var other = package.Manifest.Source with { DataVersion = 4189 };
    Check(!Migration.Prepare(package, other, targetPlayer, new ImportOptions("replace", ["inventory"])).Plan.CanApply, "cross version accepted");
    var duplicate = (NbtCompound)targetPlayer.Clone(); ((NbtList)duplicate["Inventory"]!).Add(JavaItem(0, "minecraft:dirt", 1));
    Check(!Migration.Prepare(package, package.Manifest.Source, duplicate, new ImportOptions("replace", ["inventory"])).Plan.CanApply, "duplicate slots accepted");
});
Test("Modern Java components survive a same-version transfer", () =>
{
    var player = JavaPlayer(30, "minecraft:diamond_sword", 1);
    NbtData.Set(player, ["DataVersion"], new NbtInt(4189));
    var item = ((NbtList)player["Inventory"]!)[0] as NbtCompound;
    item!.Remove("Count"); item.Add(new NbtInt("count", 1));
    item.Add(Tag("{\"minecraft:damage\":7,\"example:custom\":{payload:[L;9223372036854775807L]}}", "components"));
    var world = new WorldInfo("fixture", Edition.Java, "1.21.4", 4189);
    var package = new PlayerPackage(new PackageManifest(1, world, "local", DateTimeOffset.UtcNow), player);
    var prepared = Migration.Prepare(package, world, player, new ImportOptions("replace", ["inventory"]));
    Check(prepared.Plan.CanApply && NbtData.Equal(((NbtList)prepared.Player["Inventory"]!)[1]["components"], item["components"]), "components changed");
});
Test("Curios adapter copies items while preserving target slot metadata", () =>
{
    var from = (NbtCompound)sourcePlayer.Clone(); var to = (NbtCompound)targetPlayer.Clone();
    from.Add(Tag("{\"curios:inventory\":{Curios:[{Identifier:\"ring\",StacksHandler:{SavedBaseSize:1,Stacks:{Size:1,Items:[{Slot:0,id:\"example:ring\",Count:1b}]},Cosmetics:{Size:1,Items:[]},Visible:1b}}]},\"other:cap\":{v:10}}", "ForgeCaps"));
    to.Add(Tag("{\"curios:inventory\":{Curios:[{Identifier:\"ring\",StacksHandler:{SavedBaseSize:1,Stacks:{Size:1,Items:[]},Cosmetics:{Size:1,Items:[]},Visible:0b}}]},\"other:cap\":{v:20}}", "ForgeCaps"));
    var info = PackageStore.Load(packagePath).Manifest.Source;
    var package = new PlayerPackage(new PackageManifest(1, info, "local", DateTimeOffset.UtcNow), from);
    var prepared = Migration.Prepare(package, info, to, new ImportOptions("replace", ["curios"]));
    Check(prepared.Plan.CanApply, "Curios rejected");
    string[] path = ["ForgeCaps", "curios:inventory", "Curios", "0", "StacksHandler"];
    Check(NbtData.Number(NbtData.At(prepared.Player, [.. path, "Visible"])) == 0, "target metadata replaced");
    Check(NbtData.Text(NbtData.At(prepared.Player, [.. path, "Stacks", "Items", "0", "id"])) == "example:ring", "ring missing");
    NbtData.Set(to, [.. path, "Stacks", "Size"], new NbtInt(2));
    Check(!Migration.Prepare(package, info, to, new ImportOptions("replace", ["curios"])).Plan.CanApply, "slot mismatch accepted");
});
Test("Trinkets adapter preserves metadata and unrelated components", () =>
{
    var from = (NbtCompound)sourcePlayer.Clone(); var to = (NbtCompound)targetPlayer.Clone();
    from.Add(Tag("{\"trinkets:trinkets\":{hand:{ring:{Metadata:{marker:1},Items:[{id:\"example:ring\",Count:1b}]}}},\"example:other\":{x:2}}", "cardinal_components"));
    to.Add(Tag("{\"trinkets:trinkets\":{hand:{ring:{Metadata:{marker:99},Items:[{}]}}},\"example:other\":{x:9}}", "cardinal_components"));
    var info = PackageStore.Load(packagePath).Manifest.Source;
    var prepared = Migration.Prepare(new PlayerPackage(new PackageManifest(1, info, "local", DateTimeOffset.UtcNow), from), info, to, new ImportOptions("replace", ["trinkets"]));
    Check(prepared.Plan.CanApply, "Trinkets rejected");
    Check(NbtData.Number(NbtData.At(prepared.Player, ["cardinal_components", "trinkets:trinkets", "hand", "ring", "Metadata", "marker"])) == 99, "metadata changed");
    Check(NbtData.Equal(NbtData.At(prepared.Player, ["cardinal_components", "example:other"]), NbtData.At(to, ["cardinal_components", "example:other"])), "other component changed");
});

var bedrockSource = BedrockWorld("bedrock-source", 100, "minecraft:diamond");
var bedrockTarget = BedrockWorld("bedrock-target", 200, "minecraft:bread");
var bedrockSourceBefore = Files(bedrockSource);
var bedrockTargetBefore = Files(bedrockTarget);
var bedrockPackage = Path.Combine(run, "bedrock.mcplayer");
Test("Bedrock native LevelDB export and import alter only the selected player record", () =>
{
    Call(new { command = "export", world = bedrockSource, player = "~local_player", output = bedrockPackage });
    var output = Path.Combine(run, "bedrock-result.mcworld");
    Call(new { command = "import", package = bedrockPackage, target = bedrockTarget, player = "~local_player", options = new ImportOptions("replace", ["inventory", "equipment"]), output });
    using var before = WorldSnapshot.Open(bedrockTarget);
    using var after = WorldSnapshot.Open(output);
    var target = before.ReadPlayer("~local_player"); var migrated = after.ReadPlayer("~local_player");
    Check(NbtData.Equal(target["UniqueID"], migrated["UniqueID"]), "identity changed");
    Check(NbtData.Equal(target["Pos"], migrated["Pos"]), "position changed");
    Check(NbtData.Equal(target["UnknownMod"], migrated["UnknownMod"]), "unknown target state changed");
    var origin = PackageStore.Load(bedrockPackage).Player;
    foreach (var key in new[] { "Inventory", "Armor", "Offhand", "Mainhand", "SelectedInventorySlot" }) Check(NbtData.Equal(origin[key], migrated[key]), "missing field " + key);
    Check(NbtData.Equal(before.ReadPlayer("player_server_other"), after.ReadPlayer("player_server_other")), "other player changed");
    Check(File.ReadAllBytes(Path.Combine(before.Root, "level.dat")).SequenceEqual(File.ReadAllBytes(Path.Combine(after.Root, "level.dat"))), "level changed");
    var extracted = Path.Combine(run, "bedrock-unzipped"); ZipFile.ExtractToDirectory(output, extracted);
    Check(File.ReadAllText(Path.Combine(extracted, "behavior_packs", "test", "manifest.json")) == "{\"test\":true}", "pack changed");
    // Independent database reopen checks physical persistence and the non-player chunk payload.
    using var db = new BedrockDb(Path.Combine(extracted, "db"));
    Check(db.Get("opaque_chunk")!.SequenceEqual(new byte[] { 1, 9, 0, 255 }), "chunk changed");
    Check(db.Records().Count() == 3, "record set changed");
});
Test("Bedrock merge uses empty slots without overwriting target items", () =>
{
    var package = PackageStore.Load(bedrockPackage);
    using var target = WorldSnapshot.Open(bedrockTarget);
    var prepared = Migration.Prepare(package, target.Info, target.ReadPlayer("~local_player"), new ImportOptions("merge", ["inventory"]));
    Check(prepared.Plan.CanApply, "Bedrock merge refused");
    Check(NbtData.Text(NbtData.At(prepared.Player, ["Inventory", "0", "Name"])) == "minecraft:bread", "target item overwritten");
    Check(NbtData.Text(NbtData.At(prepared.Player, ["Inventory", "1", "Name"])) == "minecraft:diamond", "source item missing");
});
Test("Cross-edition import converts vanilla items but cannot overwrite character state", () =>
{
    var package = PackageStore.Load(bedrockPackage);
    var info = PackageStore.Load(packagePath).Manifest.Source;
    var ready = Migration.Prepare(package, info, targetPlayer, new ImportOptions("replace", ["inventory"]));
    Check(ready.Plan.CanApply && ready.Plan.Slots!.Any(s => s.After?.Id == "minecraft:diamond"), "cross-edition inventory");
    Check(!Migration.Prepare(package, info, targetPlayer, new ImportOptions("replace", ["inventory", "experience"])).Plan.CanApply, "cross-edition player data accepted");
    Check(!Migration.Prepare(package, info, targetPlayer, new ImportOptions("replace", [], [["Pos"]])).Plan.CanApply, "cross-edition custom path accepted");
});
Test("Zip wrapper directory and traversal protection", () =>
{
    var zipPath = Path.Combine(run, "wrapped.zip");
    ZipFile.CreateFromDirectory(javaSource, zipPath, CompressionLevel.Fastest, true);
    using (var world = WorldSnapshot.Open(zipPath)) Check(world.Players().Length == 2, "wrapped world discovery failed");
    var bad = Path.Combine(run, "traversal.zip");
    using (var zip = ZipFile.Open(bad, ZipArchiveMode.Create)) { using var stream = zip.CreateEntry("../../escape.txt").Open(); stream.WriteByte(1); }
    Expect("unsafe_archive", () => { using var world = WorldSnapshot.Open(bad); });
});
Test("Custom path import preserves sibling fields", () =>
{
    var package = PackageStore.Load(packagePath);
    var result = Migration.Prepare(package, package.Manifest.Source, targetPlayer, new ImportOptions("replace", [], [["UnknownMod", "Owner"]]));
    Check(result.Plan.CanApply && NbtData.Equal(result.Player["Inventory"], targetPlayer["Inventory"]), "custom path affected inventory");
    Check(NbtData.Equal(NbtData.At(result.Player, ["UnknownMod", "Owner"]), NbtData.At(sourcePlayer, ["UnknownMod", "Owner"])), "custom value missing");
    Check(!Migration.Prepare(package, package.Manifest.Source, targetPlayer, new ImportOptions("replace", [], [["UUID"]])).Plan.CanApply, "identity custom import accepted");
});
Test("Source world lock prevents snapshot while in use", () =>
{
    var path = Path.Combine(javaSource, "session.lock");
    using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        Expect("world_in_use", () => { using var world = WorldSnapshot.Open(javaSource); });
    File.Delete(path);
});
Test("Existing output is never overwritten", () =>
{
    var before = File.ReadAllBytes(packagePath);
    Expect("output_exists", () => PackageStore.Save(PackageStore.Load(packagePath), packagePath));
    Check(before.SequenceEqual(File.ReadAllBytes(packagePath)), "package overwritten");
});
// Test the same directory walker without probing any local launcher folders.
Test("Discovery reads the full Bedrock preset version from level.dat without opening the database", () =>
{
    using var locked = File.Open(Path.Combine(bedrockSource, "db", "LOCK"), FileMode.Open, FileAccess.Read, FileShare.None);
    var worlds = JsonSerializer.SerializeToElement(BackendService.DiscoverRoots([javaSource, bedrockSource]), Json.Options);
    Check(worlds.GetArrayLength() == 2, "discovery missing worlds");
    var found = worlds.EnumerateArray().Single(w => w.GetProperty("path").GetString() == bedrockSource);
    Check(found.GetProperty("version").GetString() == "1.21.120.0.0", "missing Bedrock version");
});
Test("Discovery lists a world with a corrupt level.dat instead of failing", () =>
{
    var parent = Path.Combine(run, "discover-broken");
    Directory.CreateDirectory(Path.Combine(parent, "zero-filled")); Directory.CreateDirectory(Path.Combine(parent, "bad-gzip-body"));
    File.WriteAllBytes(Path.Combine(parent, "zero-filled", "level.dat"), new byte[64]);
    File.WriteAllBytes(Path.Combine(parent, "bad-gzip-body", "level.dat"), [0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 0, 0, 0xff, 0xff, 0xff, 0xff]);
    Directory.CreateDirectory(Path.Combine(parent, "broken-bedrock", "db"));
    File.WriteAllBytes(Path.Combine(parent, "broken-bedrock", "level.dat"), new byte[7]);
    var text = JsonSerializer.Serialize(BackendService.DiscoverRoots([parent]), Json.Options);
    Check(text.Contains("zero-filled") && text.Contains("bad-gzip-body") && text.Contains("broken-bedrock"), "corrupt world missing from discovery");
});
Test("Java read-only snapshot reads in place and refuses writes", () =>
{
    using var world = WorldSnapshot.Open(javaSource, true, readOnly: true);
    Check(string.Equals(world.Root, Path.GetFullPath(javaSource), StringComparison.OrdinalIgnoreCase), "read-only Java snapshot copied the world");
    foreach (var write in new Action[] { () => world.WritePlayer("local", world.ReadPlayer("local")), () => world.Publish(Path.Combine(run, "never-published")) })
    {
        try { write(); throw new Exception("read-only snapshot accepted a write"); } catch (InvalidOperationException) { }
    }
    Check(!Directory.Exists(Path.Combine(run, "never-published")), "read-only snapshot published");
});
Test("Imports stage beside the output and leave no partial folders", () =>
{
    var parent = Path.Combine(run, "staged"); var output = Path.Combine(parent, "imported");
    using (var world = WorldSnapshot.Open(javaTarget, true, stagingFor: output))
        Check(world.Root.StartsWith(output + ".partial-", StringComparison.OrdinalIgnoreCase), "copy not staged beside output");
    Check(!Directory.EnumerateFileSystemEntries(parent).Any(), "abandoned staging folder left behind");
    Call(new { command = "import", package = editedPath, target = javaTarget, player = "local", options = new ImportOptions("replace", ["inventory"]), output });
    Check(Directory.EnumerateFileSystemEntries(parent).SequenceEqual([output]), "output missing or staging left behind");
    using var imported = WorldSnapshot.Open(output);
    Check(((NbtList)imported.ReadPlayer("local")["Inventory"]!).OfType<NbtCompound>().Any(x => NbtData.Text(x["id"]) == "minecraft:diamond" && NbtData.Number(x["Count"]) == 16), "staged import lost the edit");
});
Test("Bedrock imports into non-ASCII output paths", () =>
{
    // The pinned LevelDB opens files with ANSI APIs, so Bedrock must not be staged under the (possibly Chinese) output path.
    foreach (var output in new[] { Path.Combine(run, "导入输出", "基岩.mcworld"), Path.Combine(run, "导入输出", "基岩文件夹") })
    {
        Call(new { command = "import", package = bedrockPackage, target = bedrockTarget, player = "~local_player", options = new ImportOptions("replace", ["inventory"]), output });
        using var imported = WorldSnapshot.Open(output);
        Check(NbtData.Equal(imported.ReadPlayer("~local_player")["Inventory"], PackageStore.Load(bedrockPackage).Player["Inventory"]), "non-ASCII Bedrock import lost the inventory");
    }
});
Test("Output reached through a junction inside the target is refused without touching it", () =>
{
    var aliasTarget = JavaWorld("alias-target", targetPlayer); var before = Files(aliasTarget); var entries = Directory.GetFileSystemEntries(aliasTarget).Length;
    var link = Path.Combine(run, "alias-link");
    using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{aliasTarget}\"") { UseShellExecute = false, RedirectStandardOutput = true }))
        mklink!.WaitForExit();
    Check(Directory.Exists(Path.Combine(link, "region")), "junction not created");
    Expect("invalid_output", () => Call(new { command = "import", package = editedPath, target = aliasTarget, player = "local", options = new ImportOptions("replace", ["inventory"]), output = Path.Combine(link, "inside") }));
    Check(Directory.GetFileSystemEntries(aliasTarget).Length == entries, "target gained entries through the alias");
    Unchanged(aliasTarget, before);
});
if (!isolated) Test("Discovery skips unfinished .partial staging folders", () =>
{
    var parent = Path.Combine(run, "discover-partial"); var partial = Path.Combine(parent, "world.partial-" + Guid.NewGuid().ToString("N"));
    WorldSnapshot.CopyDirectory(javaTarget, partial, _ => true);
    Check(!JsonSerializer.Serialize(BackendService.Discover([parent]), Json.Options).Contains(".partial-"), "partial staging folder listed as a world");
});
if (!isolated) Test("Launcher settings yield PCL and HMCL game folders", () =>
{
    var pcl = BackendService.PclFolders(@"example>F:\mc\example\.minecraft\|all>F:\mc\|broken>relative\path|").ToArray();
    Check(pcl.SequenceEqual([@"F:\mc\example\.minecraft\", @"F:\mc\"]), "PCL folders parsed incorrectly");
    var launcher = Path.Combine(run, "hmcl-launcher");
    Directory.CreateDirectory(Path.Combine(launcher, ".hmcl"));
    var config = Path.Combine(launcher, ".hmcl", "hmcl.json");
    File.WriteAllText(config, """{"configurations":{"Default":{"gameDir":".minecraft"},"Home":{"gameDir":"D:\\Games\\.minecraft"},"Broken":{"gameDir":5}}}""");
    var hmcl = BackendService.HmclFolders(config, launcher).ToArray();
    Check(hmcl.SequenceEqual([Path.Combine(launcher, ".minecraft"), @"D:\Games\.minecraft"]), "HMCL folders parsed incorrectly");
    File.WriteAllText(config, "{ not json");
    Check(!BackendService.HmclFolders(config, launcher).Any(), "corrupt HMCL config not ignored");
    Check(!BackendService.HmclFolders(Path.Combine(launcher, "missing.json"), launcher).Any(), "missing HMCL config not ignored");
});
Test("All original Java and Bedrock source/target files remain byte-identical", () =>
{
    Unchanged(javaSource, sourceBefore); Unchanged(javaTarget, targetBefore);
    Unchanged(bedrockSource, bedrockSourceBefore); Unchanged(bedrockTarget, bedrockTargetBefore);
});

HouseTests.Run(Test, run);
RoleTests.Run(Test, run, javaSource, javaTarget, bedrockSource);
if (!isolated) AppearanceTests.Run(Test, run, javaSource, bedrockSource);
ExternalItemTests.Run(Test, run, javaSource, javaTarget);
VaultRecoveryTests.Run(Test, run, javaTarget);
VanillaRuleTests.Run(Test, run);
ItemIdTests.Run(Test);
ItemTagTests.Run(Test);
CrossItemTests.Run(Test, run, javaTarget, bedrockTarget);
BackupTests.Run(Test, run, javaSource, javaTarget, bedrockSource);
if (!isolated) WorldMapTests.Run(Test, run);
File.WriteAllText(Path.Combine(run, "report.json"), JsonSerializer.Serialize(new { passed = results.Count - failed, failed, tests = results }, Json.Options));
Console.WriteLine($"RESULT: {results.Count - failed}/{results.Count} passed. Report: {Path.Combine(run, "report.json")}");
return failed == 0 ? 0 : 1;

object Call(object request) => service.Execute(JsonSerializer.SerializeToElement(request, Json.Options));
void Test(string name, Action action)
{
    try { action(); results.Add(new { name, passed = true }); Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failed++; results.Add(new { name, passed = false, error = ex.ToString() }); Console.WriteLine("FAIL " + name + ": " + ex); }
}
void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
void Expect(string code, Action action)
{
    try { action(); } catch (BackendException ex) when (ex.Code == code) { return; }
    throw new Exception("Expected error: " + code);
}
Dictionary<string, byte[]> Files(string root) => Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(p => Path.GetRelativePath(root, p).Replace('\\', '/'), File.ReadAllBytes);
void Unchanged(string path, Dictionary<string, byte[]> before)
{
    var after = Files(path); Check(before.Count == after.Count, "file count changed");
    foreach (var (key, bytes) in before) Check(after[key].SequenceEqual(bytes), "original changed: " + key);
}
NbtCompound Tag(string snbt, string name = "") { var tag = (NbtCompound)NbtTag.ParseSnbt(snbt); tag.Name = name; return tag; }
NbtCompound JavaItem(int slot, string id, byte count) => new((string?)null) { new NbtByte("Slot", (byte)slot), new NbtString("id", id), new NbtByte("Count", count) };
NbtCompound JavaPlayer(int identity, string item, byte count)
{
    var result = new NbtCompound("")
    {
        new NbtInt("DataVersion", 3465), new NbtIntArray("UUID", [identity, 2, 3, 4]),
        new NbtList("Inventory", new[] { JavaItem(0, item, count), JavaItem(100, "minecraft:iron_boots", 1) }),
        new NbtInt("SelectedItemSlot", 0), new NbtInt("XpLevel", 5), new NbtInt("XpTotal", 100), new NbtFloat("XpP", 0.2f),
        new NbtFloat("Health", 20), new NbtInt("foodLevel", 20), new NbtFloat("foodSaturationLevel", 5), new NbtFloat("foodExhaustionLevel", 0),
        new NbtList("Pos", new NbtTag[] { new NbtDouble(identity), new NbtDouble(64), new NbtDouble(0) }),
        new NbtList("EnderItems", NbtTagType.Compound),
        new NbtCompound("UnknownMod") { new NbtString("Owner", "玩家" + identity + "\0😀"), new NbtLong("Large", long.MaxValue), new NbtByteArray("Bytes", [0, 127, 128, 255]), new NbtIntArray("Ints", [int.MinValue, int.MaxValue]), new NbtLongArray("Longs", [long.MinValue, long.MaxValue]), new NbtList("Empty", NbtTagType.Long) }
    };
    return result;
}
string JavaWorld(string name, NbtCompound player)
{
    var path = Path.Combine(run, name); Directory.CreateDirectory(Path.Combine(path, "playerdata")); Directory.CreateDirectory(Path.Combine(path, "region"));
    var level = Tag("{Data:{LevelName:\"测试世界\",DataVersion:3465,Version:{Name:\"1.20.1\"},RandomSeed:123456789L}}", "");
    NbtData.Set(level, ["Data", "Player"], player);
    File.WriteAllBytes(Path.Combine(path, "level.dat"), NbtData.Write(level, Edition.Java, NbtCompression.GZip));
    File.WriteAllBytes(Path.Combine(path, "playerdata", WorldSnapshot.Uuid(player) + ".dat"), NbtData.Write(player, Edition.Java, NbtCompression.GZip));
    File.WriteAllBytes(Path.Combine(path, "playerdata", "ffffffff-ffff-ffff-ffff-ffffffffffff.dat"), NbtData.Write(JavaPlayer(999, "minecraft:dirt", 1), Edition.Java, NbtCompression.GZip));
    File.WriteAllBytes(Path.Combine(path, "region", "r.0.0.mca"), [11, 22, 33, 44]);
    File.WriteAllText(Path.Combine(path, "notes.txt"), "keep me"); return path;
}
string BedrockWorld(string name, long identity, string itemName)
{
    var path = Path.Combine(run, name); Directory.CreateDirectory(Path.Combine(path, "db"));
    var level = Tag("{LevelName:\"基岩测试\",lastOpenedWithVersion:[1,21,120,0,0],StorageVersion:10}");
    var nbt = NbtData.Write(level, Edition.Bedrock); var bytes = new byte[nbt.Length + 8];
    BinaryPrimitives.WriteInt32LittleEndian(bytes, 10); BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), nbt.Length); nbt.CopyTo(bytes, 8);
    File.WriteAllBytes(Path.Combine(path, "level.dat"), bytes);
    var inventory = new NbtList("Inventory", NbtTagType.Compound);
    for (var i = 0; i < 36; i++) inventory.Add(new NbtCompound((string?)null) { new NbtString("Name", i == 0 ? itemName : ""), new NbtByte("Count", i == 0 ? (byte)3 : (byte)0), new NbtShort("Damage", 0), new NbtByte("Slot", (byte)i) });
    var player = Tag("{Pos:[1.0f,64.0f,2.0f],Armor:[{Name:\"minecraft:iron_helmet\",Count:1b},{},{},{}],Offhand:[{}],Mainhand:[{}],SelectedInventorySlot:0,UnknownMod:{value:42L}}", "");
    player.Add(new NbtLong("UniqueID", identity)); player.Add(inventory);
    using (var db = new BedrockDb(Path.Combine(path, "db"), true))
    {
        db.Put("~local_player", NbtData.Write(player, Edition.Bedrock));
        db.Put("player_server_other", NbtData.Write(Tag("{UniqueID:999L,Inventory:[]}"), Edition.Bedrock));
        db.Put("opaque_chunk", [1, 9, 0, 255]);
    }
    Directory.CreateDirectory(Path.Combine(path, "behavior_packs", "test"));
    File.WriteAllText(Path.Combine(path, "behavior_packs", "test", "manifest.json"), "{\"test\":true}");
    return path;
}
