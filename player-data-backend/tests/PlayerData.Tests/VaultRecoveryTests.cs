using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class VaultRecoveryTests
{
    public static void Run(Action<string, Action> test, string run, string target)
    {
        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        static JsonElement Call(BackendService service, object request) =>
            JsonSerializer.SerializeToElement(service.Execute(JsonSerializer.SerializeToElement(request, Json.Options)), Json.Options);
        static JsonElement[] Vault(BackendService service) =>
            Call(service, new { command = "library-list" }).GetProperty("vault").EnumerateArray().ToArray();
        static void Reject(string code, Action action)
        {
            try { action(); } catch (BackendException e) when (e.Code == code) { return; }
            throw new Exception("Expected " + code);
        }
        var blank = new { command = "role-new", name = "甲", version = "1.20.1" };
        var close = new { command = "role-close" };
        var store = new { command = "vault-store", path = new[] { "Inventory", "0" } };
        var add = new { command = "role-edit", op = "add", resourceId = "minecraft:diamond", count = 3, slot = 0 };
        test("Unsaved withdrawals return to the vault on new role, close or process exit, once only", () =>
        {
            var folder = Path.Combine(run, "withdrawals");
            using var service = new BackendService(folder);
            Call(service, blank); Call(service, add); Call(service, store);
            var original = Vault(service).Single();
            var file = original.GetProperty("path").GetString()!;
            var bytes = File.ReadAllBytes(file);
            var take = new { command = "vault-take", name = original.GetProperty("name").GetString() };
            Call(service, take);
            using var observer = new BackendService(folder);
            Check(Vault(service).Length == 0 && Vault(observer).Length == 0, "a held withdrawal was available twice");
            Call(service, blank);
            Check(File.ReadAllBytes(file).SequenceEqual(bytes), "new role lost an item");
            Call(service, take); Call(service, close);
            Check(Vault(service).Length == 1 && File.ReadAllBytes(file).SequenceEqual(bytes), "closing lost an item");
            using (var other = new BackendService(folder)) { Call(other, blank); Call(other, take); }
            Check(Vault(service).Length == 1, "exiting lost an item");
            File.Move(file, file + ".pending"); // Simulate a process killed with a pending withdrawal.
            Check(Vault(service).Length == 1 && File.ReadAllBytes(file).SequenceEqual(bytes), "interrupted withdrawal lost");
            Call(service, blank); Call(service, take); Call(service, store); Call(service, close);
            Check(Vault(service).Length == 1, "re-deposit duplicated an item");
            var next = Vault(service).Single().GetProperty("name").GetString();
            Call(service, blank); Call(service, new { command = "vault-take", name = next });
            Call(service, new { command = "preset-save", name = "已保存" }); Call(service, close);
            Check(Vault(service).Length == 0, "saved item reappeared");
            Call(service, blank); Call(service, add); Call(service, store);
            Call(service, new { command = "vault-take", name = Vault(service).Single().GetProperty("name").GetString() });
            Call(service, new { command = "role-edit", op = "remove", path = store.path });
            Call(service, close);
            Check(Vault(service).Length == 0, "deleted withdrawal came back");
        });
        test("Withdrawal follows moves and swaps, only published sections consume it", () =>
        {
            using var service = new BackendService(Path.Combine(run, "partial-withdrawals"));
            Call(service, blank); Call(service, add); Call(service, store);
            var name = Vault(service).Single().GetProperty("name").GetString();
            Call(service, new { command = "vault-take", name });
            Call(service, new { command = "role-edit", op = "swap", path = store.path, container = "EnderItems", slot = 2 });
            var options = new ImportOptions("replace", ["inventory"]);
            Call(service, new { command = "role-import", target, player = "local", options, output = Path.Combine(run,"withdrawal-partial") });
            Call(service, close);
            Check(Vault(service).Length == 1, "unselected chest consumed the item");
            Call(service, blank); Call(service, new { command = "vault-take", name, container = "EnderItems", slot = 2 });
            Call(service, new { command = "role-edit", op = "move", path = new[] { "EnderItems", "0" }, slot = 4 });
            Call(service, new { command = "role-import", target, player = "local", options, output = Path.Combine(run,"withdrawal-complete") });
            Call(service, close);
            Check(Vault(service).Length == 0, "imported item reappeared");
        });
        test("A withdrawal swapped into Curios is confirmed only by the accessories group, with its map intact", () =>
        {
            using var service = new BackendService(Path.Combine(run, "curios-vault"));
            var open = new { command = "role-open", world = Path.Combine(run, "items-modern"), player = "local" };
            var role = Call(service, open);
            var path = role.GetProperty("containers").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "back/Stacks")
                .GetProperty("items")[0].GetProperty("path");
            Call(service, new { command = "vault-store", path });
            var entry = Vault(service).Single();
            var file = entry.GetProperty("path").GetString()!;
            var bytes = File.ReadAllBytes(file);
            foreach (var section in new[] { "equipment", "curios" })
            {
                Call(service, open);
                Call(service, new { command = "vault-take", name = entry.GetProperty("name"), container = "Inventory", slot = 150 });
                Call(service, new { command = "role-edit", op = "swap", path, container = "Inventory", slot = 150 });
                var output = Path.Combine(run, "curios-vault-" + section);
                Call(service, new { command = "role-import", target = Path.Combine(run, "items-modern-target"), player = "local",
                    options = new ImportOptions("replace", [section], BackupTarget: true), output });
                Call(service, close);
                if (section == "equipment")
                    Check(Vault(service).Length == 1 && File.ReadAllBytes(file).SequenceEqual(bytes), "unpublished Curios backpack lost");
                else
                {
                    using var world = WorldSnapshot.Open(output, readOnly: true);
                    var saved = PortableHouses.Capture(world, "local", []);
                    Check(Vault(service).Length == 0 && saved.ItemData?.ContainsKey("map_4") == true, "Curios withdrawal or map not saved");
                }
            }
        });
        test("Trinkets withdrawals survive an equipment-only import and commit with Trinkets", () =>
        {
            using var service = new BackendService(Path.Combine(run, "trinket-vault"));
            var from = Path.Combine(run, "trinket-world");
            using (var world = WorldSnapshot.Open(target, full: true))
            {
                var player = world.ReadPlayer("local");
                NbtData.Set(player, ["cardinal_components"], NbtTag.ParseSnbt("""
                    {"trinkets:trinkets":{hand:{ring:{Items:[{id:"example:ring",Count:1b}]}}}}
                    """));
                world.WritePlayer("local", player);
                world.Publish(from);
            }
            Call(service, blank); Call(service, add); Call(service, store);
            var name = Vault(service).Single().GetProperty("name").GetString();
            foreach (var section in new[] { "equipment", "trinkets" })
            {
                Call(service, new { command = "role-open", world = from, player = "local" });
                Call(service, new { command = "vault-take", name, container = "Inventory", slot = 150 });
                string[] path = ["cardinal_components", "trinkets:trinkets", "hand", "ring", "Items", "0"];
                Call(service, new { command = "role-edit", op = "swap", path, container = "Inventory", slot = 150 });
                var output = Path.Combine(run, "trinket-" + section);
                Call(service, new { command = "role-import", target = from, player = "local", options = new ImportOptions("replace", [section]), output });
                Call(service, close);
                using var copy = WorldSnapshot.Open(output, readOnly: true);
                var id = NbtData.Text(NbtData.At(copy.ReadPlayer("local"), [.. path, "id"]));
                Check(section == "equipment" ? Vault(service).Length == 1 && id == "example:ring" :
                    Vault(service).Length == 0 && id == "minecraft:diamond", "wrong Trinkets commit group");
            }
        });
        test("Duplicate house conflicts never deposit an extra displaced stack", () =>
        {
            var from = Path.Combine(run, "items-nested-house");
            var other = Path.Combine(run, "withdrawal-conflict");
            WorldSnapshot.CopyDirectory(from, other, _ => true);
            var structure = Path.Combine("generated","housebridge","structures","h1234567890abcdef1234567890abcdef.nbt");
            File.Copy(Path.Combine(run,"items-conflicting-house",structure), Path.Combine(other,structure), true);
            using var service = new BackendService(Path.Combine(run, "conflicting-vault"));
            Call(service, new { command = "role-open", world = from, player = "local" });
            Call(service, store);
            var name = Vault(service).Single().GetProperty("name").GetString();
            var before = Call(service, new { command = "role-open", world = other, player = "local" });
            for (var i = 0; i < 2; i++)
                Reject("duplicate_house", () => Call(service, new { command = "vault-swap", name, slot = 2 }));
            Check(Vault(service).Single().GetProperty("name").GetString() == name, "failed swap changed the vault");
            Check(JsonElement.DeepEquals(before, Call(service, new { command = "role-show" })), "failed swap changed the player");
        });
        test("Java add, count, move, swap and import reject invalid stacks, slots and legacy IDs", () =>
        {
            using var service = new BackendService(Path.Combine(run, "guarded-inventory"));
            Call(service, blank);
            Reject("invalid_item", () => Call(service, new { command = "role-edit", op = "add", resourceId = "minecraft:log", count = 1 }));
            Reject("invalid_count", () => Call(service, new { command = "role-edit", op = "add", resourceId = "minecraft:diamond_sword", count = 64 }));
            Call(service, add);
            Reject("invalid_count", () => Call(service, new { command = "role-edit", op = "count", path = store.path, count = 65 }));
            Call(service, new { command = "role-edit", op = "count", path = store.path, count = 1 });
            Reject("invalid_slot", () => Call(service, new { command = "role-edit", op = "move", path = store.path, slot = 103 }));
            Reject("invalid_slot", () => Call(service, new { command = "role-edit", op = "swap", path = store.path, slot = 100 }));
            var bad = JavaVersionCatalog.Blank("旧预设", "1.20.1");
            ((NbtList)bad.Player["Inventory"]!).Add(new NbtCompound { new NbtString("id","minecraft:bread"), new NbtByte("Count",1), new NbtByte("Slot",103) });
            ((NbtList)bad.Player["EnderItems"]!).Add(new NbtCompound { new NbtString("id","minecraft:log"), new NbtByte("Count",1), new NbtByte("Slot",0) });
            var package = Path.Combine(run, "invalid-legacy.mcplayer");
            PackageStore.Save(bad, package);
            foreach (var section in new[] { "equipment", "enderChest", "inventory" })
            {
                var options = new ImportOptions("replace", [section]);
                var plan = Call(service, new { command = "plan-import", package, target, options, player = "local" });
                Check(plan.GetProperty("canApply").GetBoolean() == (section == "inventory"), "wrong validation scope: " + section);
            }
        });
    }
}
