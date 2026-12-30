using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class BackupTests
{
    public static void Run(Action<string, Action> test, string run, string source, string target, string bedrock)
    {
        var root = Path.Combine(run, "backup-tests");
        var service = new BackendService(Path.Combine(root, "library"));
        JsonElement Call(object request) => JsonSerializer.SerializeToElement(service.Execute(JsonSerializer.SerializeToElement(request, Json.Options)), Json.Options);
        static void Check(bool ok, string problem) { if (!ok) throw new Exception(problem); }
        static NbtCompound Read(string dir, string id)
        {
            using var world = WorldSnapshot.Open(dir, readOnly: true);
            return world.ReadPlayer(id);
        }
        const string friend = "ffffffff-ffff-ffff-ffff-ffffffffffff";
        var options = new ImportOptions("replace", ["inventory"], BackupTarget: true);
        JsonElement List() => Call(new { command = "library-list", scope = "roles" }).GetProperty("backups");
        void MustFail(object request, string path)
        {
            var count = List().GetArrayLength();
            try { Call(request); throw new Exception("accepted failed backup"); }
            catch (BackendException ex) when (ex.Code == "backup_failed") { }
            Check(!Directory.Exists(path) && !File.Exists(path) && !Directory.EnumerateFileSystemEntries(root, Path.GetFileName(path) + ".partial-*").Any(), "partial output");
            Check(List().GetArrayLength() == count, "published incomplete backup");
        }

        test("A replacement saves only the selected friend's entire pre-import player and reopens it independently", () =>
        {
            var old = Read(target, friend);
            var local = Read(target, "local");
            Call(new { command = "role-open", world = source, player = "local" });
            var draft = Call(new { command = "role-show" });
            var plan = Call(new { command = "role-plan", target, player = friend, options });
            Check(plan.GetProperty("canApply").GetBoolean() && List().GetArrayLength() == 0, "plan created backup");
            var output = Path.Combine(root, "friends");
            var result = Call(new { command = "role-import", target, player = friend, options, output });
            var path = result.GetProperty("backup").GetString()!;
            var backup = PackageStore.Load(path);
            Check(backup.Manifest.PlayerId == friend && NbtData.Equal(old, backup.Player), "not the selected player");
            Check(NbtData.Equal(local, Read(output, "local")) && NbtData.Equal(old, Read(target, friend)), "wrong player changed");
            Check(!NbtData.Equal(old["Inventory"], Read(output, friend)["Inventory"]), "replacement not applied");
            Check(List()[0].GetProperty("path").GetString() == path, "not indexed");
            var appearance = Call(new { command = "package-appearance", package = path });
            Check(appearance.GetProperty("armor").GetArrayLength() == 4 && !appearance.GetProperty("textures").TryGetProperty("icons", out _), "portrait payload");
            Check(JsonElement.DeepEquals(draft, Call(new { command = "role-show" })), "preview changed draft");
            var bytes = File.ReadAllBytes(path);
            var second = Call(new { command = "role-import", target, player = friend, options, output = Path.Combine(root, "friends-2") });
            Check(second.GetProperty("backup").GetString() != path && List().GetArrayLength() == 2 && File.ReadAllBytes(path).SequenceEqual(bytes), "overwrote backup");
            var restored = Path.Combine(root, "restored");
            var fresh = new BackendService(Path.Combine(root, "library"));
            fresh.Execute(JsonSerializer.SerializeToElement(new { command = "role-open", package = path }));
            fresh.Execute(JsonSerializer.SerializeToElement(new { command = "role-import", target = output, player = friend, options = options with { BackupTarget = false }, output = restored }, Json.Options));
            // Java's list order can change when only inventory is imported. Slot and full item NBT must match.
            static NbtCompound[] Slots(NbtCompound player) => ((NbtList)player["Inventory"]!).OfType<NbtCompound>()
                .OrderBy(item => NbtData.Number(item["Slot"])).ToArray();
            var expected = Slots(old);
            var actual = Slots(Read(restored, friend));
            Check(expected.Length == actual.Length && expected.Zip(actual).All(p => NbtData.Equal(p.First, p.Second)), "could not restore original slots");
        });
        test("Merge, an unchecked replacement and rejected plans never create an automatic package", () =>
        {
            var count = List().GetArrayLength();
            Call(new { command = "role-open", world = source, player = "local" });
            foreach (var mode in new[] { "merge", "replace" })
            {
                var result = Call(new { command = "role-import", target, player = "local", options = options with { Mode = mode, BackupTarget = mode == "merge" }, output = Path.Combine(root, mode) });
                Check(result.GetProperty("backup").ValueKind == JsonValueKind.Null, "unrequested backup");
            }
            try { Call(new { command = "role-import", target, player = "local", options = options with { Sections = ["bad"] }, output = Path.Combine(root, "conflict") }); throw new Exception("accepted invalid plan"); }
            catch (BackendException e) when (e.Code == "import_conflict") { }
            Check(List().GetArrayLength() == count, "unexpected package");
        });
        test("Automatic backups include capsule structures, nested backpacks and maps", () =>
        {
            var world = Path.Combine(run, "items-capsule-copy");
            Call(new { command = "role-open", world = source, player = "local" });
            var result = Call(new { command = "role-import", target = world, player = "local", options, output = Path.Combine(root, "capsule") });
            var saved = PackageStore.Load(result.GetProperty("backup").GetString()!);
            using var original = WorldSnapshot.Open(world, readOnly: true);
            var expected = PortableHouses.Capture(original, "local", []);
            Check(saved.Structures?.Count == 1 && saved.ItemData?.Count >= 2, "lost house or attachments");
            Check(expected.Structures!.All(e => NbtData.Equal(e.Value, saved.Structures![e.Key])) &&
                  expected.ItemData!.All(e => NbtData.Equal(e.Value, saved.ItemData![e.Key])), "changed attachments");
        });
        test("An incomplete backup or unavailable library blocks output, even if the missing data is outside the selected groups", () =>
        {
            Call(new { command = "role-open", world = source, player = "local" });
            var broken = Path.Combine(run, "items-broken-source");
            var experience = options with { Sections = ["experience"] };
            var preview = Call(new { command = "role-plan", target = broken, player = "local", options = experience });
            Check(!preview.GetProperty("canApply").GetBoolean() && preview.GetProperty("conflicts")[0].GetString()!.Contains("备份"), "missing backup warning");
            var output = Path.Combine(root, "blocked");
            MustFail(new { command = "role-import", target = broken, player = "local", options = experience, output }, output);
            var previous = service;
            var file = Path.Combine(root, "library-file");
            File.WriteAllText(file, "unavailable");
            service = new BackendService(file);
            try
            {
                Call(new { command = "role-open", world = source, player = "local" });
                // A premature full copy would fail with a sharing violation before trying the library.
                using var probe = new FileStream(Path.Combine(target,"copy-order-probe"), FileMode.CreateNew,
                    FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);
                MustFail(new { command = "role-import", target, player = "local", options, output }, output);
            }
            finally { service = previous; }
        });
        test("Bedrock replacement backs up the original LevelDB player and publishes an independent mcworld", () =>
        {
            var world = Path.Combine(run, "bedrock-target");
            var before = Read(world, "~local_player");
            Call(new { command = "role-open", world = bedrock, player = "~local_player" });
            var output = Path.Combine(root, "result.mcworld");
            var result = Call(new { command = "role-import", target = world, player = "~local_player", options, output });
            var saved = PackageStore.Load(result.GetProperty("backup").GetString()!);
            Check(saved.Manifest.PlayerId == "~local_player" && NbtData.Equal(before, saved.Player) && NbtData.Equal(before, Read(world, "~local_player")), "wrong Bedrock backup");
            Check(!NbtData.Equal(before["Inventory"], Read(output, "~local_player")["Inventory"]), "Bedrock import skipped");
        });
    }
}
