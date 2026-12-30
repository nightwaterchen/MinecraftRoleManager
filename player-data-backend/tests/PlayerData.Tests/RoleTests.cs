using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class RoleTests
{
    public static void Run(Action<string, Action> test, string run, string source, string target, string bedrock)
    {
        var library = Path.Combine(run, "library");
        var service = new BackendService(library);
        JsonElement Call(object request) => JsonSerializer.SerializeToElement(service.Execute(JsonSerializer.SerializeToElement(request, Json.Options)), Json.Options);
        static void Check(bool ok, string problem) { if (!ok) throw new Exception(problem); }
        void Reject(string code, object request)
        {
            try { Call(request); } catch (BackendException e) when (e.Code == code) { return; }
            throw new Exception("Expected " + code);
        }
        NbtCompound Read(string world, string id = "local")
        {
            using var view = WorldSnapshot.Open(world, readOnly: true);
            return view.ReadPlayer(id);
        }
        string[] path = ["Inventory", "0"];
        var options = new ImportOptions("replace", ["inventory", "effects", "vitals"]);
        test("Vanilla role presets cover the five selected Java versions and convert only stack format", () =>
        {
            var catalog = Call(new { command = "vanilla-items" });
            Check(catalog.GetProperty("versions").GetArrayLength() == 5, "Java preset version matrix");
            foreach (var version in new[] { "1.12.2", "1.16.5", "1.18.2", "1.20.1", "1.21.1" })
            {
                var created = Call(new { command = "role-new", name = "预设 " + version, version });
                Check(created.GetProperty("manifest").GetProperty("source").GetProperty("version").GetString() == version, version + " new role");
            }
            Call(new { command = "role-new", name = "转换测试", version = "1.12.2" });
            Call(new { command = "role-edit", op = "add", resourceId = "minecraft:diamond", count = 3, slot = 0, container = "Inventory" });
            Call(new { command = "role-convert", version = "1.21.1" });
            var converted = Call(new { command = "role-show" });
            var item = converted.GetProperty("containers").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "Inventory").GetProperty("items")[0];
            Check(item.GetProperty("data").GetProperty("children").GetProperty("count").GetProperty("type").GetString() == "Int", "modern count conversion");
            Call(new { command = "role-new", name = "模组提醒", version = "1.12.2" });
            Call(new { command = "role-edit", op = "add", resourceId = "example:tool", count = 1, slot = 0, container = "Inventory" });
            var warned = Call(new { command = "role-convert", version = "1.20.1" });
            Check(warned.GetProperty("warnings").EnumerateArray().Any(x => x.GetString()!.Contains("整合包物品")), "mod item warning");
            Call(new { command = "role-close" });
        });
        foreach (var isBedrock in new[] {false,true})
        {
            test($"{(isBedrock ? "Bedrock" : "Forge")} shelves a house on a full bag, then gives it the final empty slot", () =>
            {
                var houses = Path.Combine(run,"houses");
                var world = Path.Combine(houses, isBedrock ? "full" : "java-items-full");
                var package = Path.Combine(houses, isBedrock ? "home.mchouse" : "java-vanilla.mchouse");
                var player = isBedrock ? "~local_player" : "local";
                var before = Read(world,player);
                var folder = Path.Combine(run, "house-shelf-"+isBedrock);
                var isolated = new BackendService(folder);
                JsonElement Do(object request) => JsonSerializer.SerializeToElement(isolated.Execute(JsonSerializer.SerializeToElement(request,Json.Options)),Json.Options);
                Do(new {command="role-open",world,player});
                var response = Do(new {command="role-attach-house",package});
                var file = response.GetProperty("shelved").GetString()!;
                Check(Path.GetDirectoryName(file)==Path.Combine(folder,"房屋方块"),"house was not in its own shelf");
                var original = HouseStore.Load(package);
                Check(NbtData.Equal(original.Structure,HouseStore.Load(file).Structure),"shelf lost structure");
                Check(File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(package)),"shelf rewrote the validated archive");
                Check(Do(new {command="vault-house",package}).GetProperty("output").GetString()==file,"duplicate copy");
                var listing = Do(new {command="library-list",scope="vault"});
                Check(listing.GetProperty("homes").GetArrayLength()==1 && listing.GetProperty("vault").GetArrayLength()==0,"shelf mixed into main inventory");
                var output = Path.Combine(folder,"full.mcplayer");
                Do(new {command="role-save",output});
                var full = PackageStore.Load(output);
                Check(NbtData.Equal(before["Inventory"],full.Player["Inventory"]) && full.Manifest.Houses is not {Length:>0},"full bag or draft changed");
                Do(new {command="role-edit",op="remove",path});
                Do(new {command="role-attach-house",package=file});
                var taken = Path.Combine(folder,"taken.mcplayer");
                Do(new {command="role-save",output=taken});
                var draft = PackageStore.Load(taken);
                Check(draft.Manifest.Houses?.Single().Name==original.Manifest.Name && NbtData.Equal(draft.Structures!.Single().Value,original.Structure),
                    "last slot did not get the correct house");
                Check(((NbtList)draft.Player["Inventory"]!).Count==36 && File.Exists(file) && NbtData.Equal(Read(world,player),before),
                    "taking a house lost items, original house or source data");
            });
        }
        test("The picker resolves server names by UUID and ignores an unreadable launcher cache", () =>
        {
            var server = Path.Combine(run, "server");
            var world = Path.Combine(server, "world");
            WorldSnapshot.CopyDirectory(target, world, _ => true);
            var friend = "ffffffff-ffff-ffff-ffff-ffffffffffff";
            File.WriteAllText(Path.Combine(server, "usercache.json"), "[");
            File.WriteAllText(Path.Combine(server, "usernamecache.json"), JsonSerializer.Serialize(new Dictionary<string, string>
                { [friend.ToUpperInvariant()] = "小明" }));
            var players = Call(new { command = "inspect", world }).GetProperty("players").EnumerateArray().ToArray();
            var row = players.Single(x => x.GetProperty("id").GetString() == friend);
            Check(row.GetProperty("name").GetString() == "小明", "friend name lost");
            Check(players.Single(x => x.GetProperty("id").GetString() == "local").GetProperty("name").ValueKind == JsonValueKind.Null, "wrong cache match");
        });
        test("Role packages and new copies cannot be written inside another world", () =>
        {
            Call(new { command = "role-open", world = source, player = "local" });
            var folder = Path.Combine(bedrock, "nested");
            Reject("invalid_output", new { command = "role-save", output = Path.Combine(folder, "test.mcplayer") });
            Reject("invalid_output", new { command = "role-import", target, player = "local", options, output = folder });
            Check(!Directory.Exists(folder), "existing world changed");
        });
        test("Named presets, status, item edits and offline friend transfer affect only the selected player", () =>
        {
            var friend = "ffffffff-ffff-ffff-ffff-ffffffffffff";
            var old = Read(target, friend);
            var original = Read(source);
            Call(new { command = "role-open", world = source, player = "local" });
            Call(new { command = "preset-save", name = "生存" });
            Reject("output_exists", new { command = "preset-save", name = "生存" });
            Reject("invalid_name", new { command = "preset-save", name = "../test" });
            Reject("invalid_count", new { command = "role-edit", op = "count", path, count = 0 });
            Call(new { command = "role-edit", op = "count", path, count = 17 });
            Call(new { command = "role-edit", op = "move", path, slot = 8 });
            Reject("occupied_slot", new { command = "role-edit", op = "add", slot = 8, resourceId = "minecraft:bread", count = 1 });
            Call(new { command = "role-edit", op = "add", slot = 12, resourceId = "minecraft:bread", count = 5 });
            Call(new { command = "role-edit", op = "vitals", health = 6, food = 2 });
            Call(new { command = "role-edit", op = "effect", resourceId = "weakness", level = 2, seconds = 180 });
            Reject("invalid_effect", new { command = "role-edit", op = "effect", resourceId = "weakness", level = 2, seconds = -1 });
            Call(new { command = "preset-save", name = "困难" });
            Call(new { command = "role-close" });
            Reject("no_role", new { command = "role-show" });
            Check(Call(new { command = "library-list" }).GetProperty("presets").GetArrayLength() == 2, "preset list");
            var normal = Call(new { command = "role-open", preset = "生存" });
            Check(normal.GetProperty("status").GetProperty("health").GetInt32() == 20, "original preset was edited");
            Call(new { command = "role-open", preset = "困难" });
            var plan = Call(new { command = "role-plan", target, player = friend, options });
            Check(plan.GetProperty("canApply").GetBoolean(), plan.ToString());
            var changes = plan.GetProperty("slots").EnumerateArray().ToArray();
            var moved = changes.Single(c => c.GetProperty("slot").GetInt32() == 8);
            Check(moved.GetProperty("before").ValueKind == JsonValueKind.Null && moved.GetProperty("after").GetProperty("count").GetInt32() == 17, "preview lost moved stack");
            Check(changes.All(c => c.GetProperty("slot").GetInt32() < 36), "unchanged armor appeared in preview");
            var output = Path.Combine(run, "friends-copy");
            Call(new { command = "role-import", target, player = friend, options, output });
            var result = Read(output, friend);
            Check(NbtData.Equal(Read(output), Read(target)), "other player modified");
            Check(NbtData.Equal(Read(source), original) && NbtData.Equal(Read(target, friend), old), "world changed");
            foreach (var key in new[] { "Pos", "UUID", "UnknownMod", "XpTotal" }) Check(NbtData.Equal(old[key], result[key]), key);
            var items = ((NbtList)result["Inventory"]!).OfType<NbtCompound>().ToArray();
            Check(items.Any(x => NbtData.Number(x["Slot"]) == 8 && NbtData.Number(x["Count"]) == 17), "moved count");
            Check(items.Any(x => NbtData.Number(x["Slot"]) == 12 && NbtData.Text(x["id"]) == "minecraft:bread"), "added stack");
            Check(((NbtFloat)result["Health"]!).Value == 6 && NbtData.Number(result["foodLevel"]) == 2 && ((NbtFloat)result["foodSaturationLevel"]!).Value == 2, "vitals");
            Check(NbtData.Number(NbtData.At(result, ["ActiveEffects", "0", "Duration"])) == 3600 && NbtData.Number(NbtData.At(result, ["ActiveEffects", "0", "Amplifier"])) == 1, "effect duration");
        });
        test("Dragging an occupied slot swaps it and dragging to an empty slot moves it", () =>
        {
            Call(new { command = "role-open", world = source, player = "local" });
            var breadAdded = Call(new { command = "role-edit", op = "add", resourceId = "minecraft:bread", count = 3 });
            var appleAdded = Call(new { command = "role-edit", op = "add", resourceId = "minecraft:apple", count = 2 });
            string[] ItemPath(JsonElement response, string id) => response.GetProperty("containers")[0].GetProperty("items").EnumerateArray()
                .Single(x => x.GetProperty("id").GetString() == id).GetProperty("path").EnumerateArray().Select(x => x.GetString()!).ToArray();
            int ItemSlot(JsonElement response, string id) => response.GetProperty("containers")[0].GetProperty("items").EnumerateArray()
                .Single(x => x.GetProperty("id").GetString() == id).GetProperty("slot").GetInt32();
            var breadPath = ItemPath(breadAdded, "minecraft:bread");
            var appleSlot = ItemSlot(appleAdded, "minecraft:apple");
            var occupied = appleAdded.GetProperty("containers")[0].GetProperty("items").EnumerateArray().Select(x => x.GetProperty("slot").GetInt32()).ToHashSet();
            var emptySlot = Enumerable.Range(0, 36).First(slot => !occupied.Contains(slot));
            Call(new { command = "role-edit", op = "swap", path = breadPath, container = "Inventory", slot = appleSlot });
            var current = Call(new { command = "role-show" }).GetProperty("containers")[0].GetProperty("items").EnumerateArray().ToArray();
            Check(current.Any(x => x.GetProperty("slot").GetInt32() == appleSlot && x.GetProperty("id").GetString() == "minecraft:bread"), "swap target slot");
            var breadPathAfter = current.Single(x => x.GetProperty("id").GetString() == "minecraft:bread").GetProperty("path").EnumerateArray().Select(x => x.GetString()!).ToArray();
            Call(new { command = "role-edit", op = "swap", path = breadPathAfter, container = "Inventory", slot = emptySlot });
            var swapped = Call(new { command = "role-show" }).GetProperty("containers")[0].GetProperty("items").EnumerateArray().ToArray();
            Check(swapped.Any(x => x.GetProperty("slot").GetInt32() == emptySlot && x.GetProperty("id").GetString() == "minecraft:bread"), "empty slot move");
        });
        test("Dragging a vault item onto an occupied slot swaps the displaced item back to the vault", () =>
        {
            var isolated = new BackendService(Path.Combine(run, "vault-swap-library"));
            JsonElement SwapCall(object request) => JsonSerializer.SerializeToElement(isolated.Execute(JsonSerializer.SerializeToElement(request, Json.Options)), Json.Options);
            SwapCall(new { command = "role-open", world = source, player = "local" });
            var added = SwapCall(new { command = "role-edit", op = "add", resourceId = "minecraft:apple", count = 2 });
            var apple = added.GetProperty("containers")[0].GetProperty("items").EnumerateArray()
                .Single(x => x.GetProperty("id").GetString() == "minecraft:apple");
            SwapCall(new { command = "vault-store", path = apple.GetProperty("path").EnumerateArray().Select(x => x.GetString()!).ToArray() });
            var before = SwapCall(new { command = "library-list" }).GetProperty("vault").EnumerateArray().Single();
            var name = before.GetProperty("name").GetString();
            var file = before.GetProperty("path").GetString()!;
            SwapCall(new { command = "vault-swap", name, container = "Inventory", slot = 0 });
            var current = SwapCall(new { command = "role-show" }).GetProperty("containers")[0].GetProperty("items").EnumerateArray();
            Check(current.Any(x => x.GetProperty("slot").GetInt32() == 0 && x.GetProperty("id").GetString() == "minecraft:apple"), "vault item did not replace target slot");
            var remaining = SwapCall(new { command = "library-list" }).GetProperty("vault").EnumerateArray().Single();
            Check(remaining.GetProperty("manifest").GetProperty("storedItem").GetProperty("id").GetString() == "minecraft:diamond" && !File.Exists(file), "displaced item was not stored or source vault file remained");
            var carrot = SwapCall(new { command = "role-edit", op = "add", resourceId = "minecraft:carrot", count = 1 })
                .GetProperty("containers")[0].GetProperty("items").EnumerateArray()
                .Single(x => x.GetProperty("id").GetString() == "minecraft:carrot");
            SwapCall(new { command = "vault-store", path = carrot.GetProperty("path").EnumerateArray().Select(x => x.GetString()!).ToArray() });
            var beforeOrder = SwapCall(new { command = "library-list" }).GetProperty("vault").EnumerateArray().ToArray();
            SwapCall(new { command = "vault-reorder", source = beforeOrder[0].GetProperty("name").GetString(), target = beforeOrder[1].GetProperty("name").GetString() });
            var afterOrder = SwapCall(new { command = "library-list" }).GetProperty("vault").EnumerateArray().ToArray();
            Check(afterOrder[0].GetProperty("name").GetString() == beforeOrder[1].GetProperty("name").GetString() &&
                afterOrder[1].GetProperty("name").GetString() == beforeOrder[0].GetProperty("name").GetString(), "仓库格拖动没有交换显示顺序");
            var deletePath = afterOrder[0].GetProperty("path").GetString()!;
            SwapCall(new { command = "vault-delete", name = afterOrder[0].GetProperty("name").GetString() });
            Check(!File.Exists(deletePath) && SwapCall(new { command = "library-list" }).GetProperty("vault").GetArrayLength() == 1, "拖到删除格后仓库物品仍在");
        });
        test("Fresh sessions reuse a starter without leaking edits between players or changing a saved preset", () =>
        {
            const string friend = "ffffffff-ffff-ffff-ffff-ffffffffffff";
            var fresh = new BackendService(library);
            void Use(object message) => fresh.Execute(JsonSerializer.SerializeToElement(message, Json.Options));
            var first = Path.Combine(run, "starter-first");
            var second = Path.Combine(run, "starter-second");
            var third = Path.Combine(run, "starter-third");
            var status = new ImportOptions("replace", ["effects", "vitals"], Effects: ["weakness"]);
            Use(new { command = "role-open", preset = "困难" });
            Use(new { command = "role-import", target, player = "local", options = status, output = first });
            Use(new { command = "role-edit", op = "effect", resourceId = "weakness", level = 0 });
            Use(new { command = "role-import", target = first, player = "local", options = status, output = second });
            Use(new { command = "role-open", preset = "困难" });
            Use(new { command = "role-import", target = second, player = friend, options = status, output = third });
            var initial = Read(first);
            var local = Read(third);
            var remote = Read(third, friend);
            Check(NbtData.Number(NbtData.At(initial, ["ActiveEffects", "0", "Duration"])) == 3600, "local effect lost");
            Check(local["ActiveEffects"] is null && NbtData.Equal(initial["ActiveEffects"], remote["ActiveEffects"]), "preset edited in place");
            Check(NbtData.Equal(local["Inventory"], Read(target)["Inventory"]) && NbtData.Equal(remote["Inventory"], Read(target, friend)["Inventory"]), "inventory changed");
            Check(NbtData.Equal(Read(first, friend), Read(target, friend)) && NbtData.Equal(local, Read(second)), "changed other player");
        });
        test("A starter can equip armor and offhand without changing Java slot IDs or adding a Bedrock Slot tag", () =>
        {
            var gearOnly = new ImportOptions("replace", ["equipment"]);
            Call(new { command = "role-open", world = source, player = "local" });
            Reject("invalid_count", new { command = "role-edit", op = "add", slot = 103, resourceId = "minecraft:iron_helmet", count = 2 });
            Reject("occupied_slot", new { command = "role-edit", op = "add", slot = 99, resourceId = "minecraft:stone", count = 1 });
            Call(new { command = "role-edit", op = "add", slot = 4, resourceId = "minecraft:iron_helmet", count = 1 });
            Call(new { command = "role-edit", op = "move", path = new[] { "Inventory", "2" }, slot = 103 });
            Call(new { command = "role-edit", op = "add", slot = 102, resourceId = "minecraft:iron_chestplate", count = 1 });
            Call(new { command = "role-edit", op = "add", slot = 101, resourceId = "minecraft:iron_leggings", count = 1 });
            Call(new { command = "role-edit", op = "add", slot = 150, resourceId = "minecraft:shield", count = 1 });
            var output = Path.Combine(run, "java-equipped");
            Call(new { command = "role-import", target, player = "local", output, options = gearOnly });
            var inv = ((NbtList)Read(output)["Inventory"]!).OfType<NbtCompound>()
                .ToDictionary(i => NbtData.Number(i["Slot"])!.Value, i => NbtData.Text(i["id"]));
            Check(inv.Count == 6 && inv[0] == "minecraft:bread" && inv[103] == "minecraft:iron_helmet" && inv[150] == "minecraft:shield", "Java equipment layout");

            Call(new { command = "role-open", world = bedrock, player = "~local_player" });
            Call(new { command = "role-edit", op = "move", path = new[] { "Armor", "0" }, slot = 2 });
            Call(new { command = "role-edit", op = "move", path = new[] { "Inventory", "2" }, container = "Armor", slot = 0 });
            Call(new { command = "role-edit", op = "add", container = "Offhand", slot = 0, resourceId = "minecraft:shield", count = 1 });
            output = Path.Combine(run, "bedrock-equipped.mcworld");
            Call(new { command = "role-import", target = bedrock, player = "~local_player", output, options = gearOnly });
            var player = Read(output, "~local_player");
            Check(NbtData.Equal(player["Armor"], Read(bedrock, "~local_player")["Armor"]), "Bedrock helmet changed");
            Check(NbtData.Text(NbtData.At(player, ["Offhand","0","Name"])) == "minecraft:shield" &&
                NbtData.At(player, ["Offhand","0","Slot"]) is null, "Bedrock offhand serialized as inventory");
        });
        test("Vault keeps item metadata and capsule attachment, takes into a free slot and rejects cross-edition", () =>
        {
            var src = Path.Combine(run, "houses", "java-items-import");
            Call(new { command = "role-open", world = src, player = "local" });
            var items = (NbtList)Read(src)["Inventory"]!;
            var capsule = items.OfType<NbtCompound>().Single(x => NbtData.Text(x["id"]) == "housebridge:deployer");
            var stored = Call(new { command = "vault-store", path = new[] { "Inventory", items.IndexOf(capsule).ToString() } });
            Check(stored.GetProperty("manifest").GetProperty("houses").GetArrayLength() == 0, "unused house retained in draft");
            var entry = Call(new { command = "library-list" }).GetProperty("vault")[0].GetProperty("name").GetString();
            var itemFile = Directory.GetFiles(Path.Combine(library, "仓库")).Single();
            Check(PackageStore.Load(itemFile).Player.Count == 1, "private unrelated player data in vault");
            Call(new { command = "role-open", world = bedrock, player = "~local_player" });
            Reject("version_mismatch", new { command = "vault-take", name = entry });
            Call(new { command = "role-open", world = source, player = "local" });
            Call(new { command = "vault-take", name = entry });
            var output = Path.Combine(run, "vault-result");
            Call(new { command = "role-import", target, player = "local", options, output });
            var taken = ((NbtList)Read(output)["Inventory"]!).OfType<NbtCompound>().Single(x => NbtData.Text(x["id"]) == "housebridge:deployer");
            Check(NbtData.Number(taken["Slot"]) == 1 && NbtData.Equal(taken["tag"], capsule["tag"]), "vault contents");
            Check(Directory.EnumerateFiles(Path.Combine(output, "generated", "housebridge", "structures")).Count() == 1, "lost house");
            Check(!File.Exists(itemFile), "taken vault item was not consumed");
        });
        test("Registry check uses selected sections and distinguishes absent, present and unknown", () =>
        {
            var folder = Path.Combine(run, "registry-target");
            WorldSnapshot.CopyDirectory(target, folder, _ => true);
            var level = Path.Combine(folder, "level.dat");
            var tag = NbtData.Read(File.ReadAllBytes(level), Edition.Java);
            NbtData.Set(tag, ["fml"], NbtTag.ParseSnbt("{Registries:{\"minecraft:item\":{ids:[{K:\"example:widget\",V:159}]}}}"));
            File.WriteAllBytes(level, NbtData.Write(tag, Edition.Java, NbtCompression.GZip));
            Call(new { command = "role-open", world = source, player = "local" });
            Call(new { command = "role-edit", op = "add", slot = 1, resourceId = "example:widget", count = 5 });
            Call(new { command = "role-edit", op = "add", slot = 2, resourceId = "other:thing", count = 3 });
            var plan = Call(new { command = "role-plan", target = folder, player = "local", options });
            Check(!plan.GetProperty("canApply").GetBoolean(), "unregistered item passed");
            var denied = Path.Combine(run, "missing-registry-copy");
            Reject("import_conflict", new { command = "role-import", target = folder, player = "local", options, output = denied });
            Check(!Directory.Exists(denied), "blocked import wrote a world");
            var checks = plan.GetProperty("checks");
            Check(checks.GetArrayLength() == 2 && checks[0].GetProperty("status").GetString() == "registered" &&
                checks[1].GetProperty("status").GetString() == "unregistered", "saved registry mismatch");
            var preview = Call(new { command = "role-plan", target, player = "local", options });
            Check(preview.GetProperty("checks")[0].GetProperty("status").GetString() == "unknown", "no registry mistaken for missing");
            Call(new { command = "vault-store", path = new[] { "Inventory", "3" } });
            Check(Call(new { command = "role-plan", target = folder, player = "local", options }).GetProperty("canApply").GetBoolean(), "stashed item still blocks");
        });
        test("Bedrock uses fixed slots, attribute Current values and per-difficulty effects; modern Java uses lowercase fields", () =>
        {
            Call(new { command = "role-open", world = bedrock, player = "~local_player" });
            Call(new { command = "role-edit", op = "move", path, slot = 9 });
            Call(new { command = "role-edit", op = "effect", resourceId = "hunger", level = 3, seconds = 600 });
            var output = Path.Combine(run, "bedrock-preset.mcplayer");
            Call(new { command = "role-save", output });
            var pack = PackageStore.Load(output);
            var inv = (NbtList)pack.Player["Inventory"]!;
            Check(inv.Count == 36 && NbtData.Number(NbtData.At(inv, ["0", "Count"])) == 0 &&
                NbtData.Number(NbtData.At(inv, ["9", "Slot"])) == 9, "fixed slot mismatch");
            Check(NbtData.Number(NbtData.At(pack.Player, ["ActiveEffects", "0", "DurationHard"])) == 12000, "Bedrock time");
            NbtData.Set(pack.Player, ["Attributes"], NbtTag.ParseSnbt("[{Name:\"minecraft:health\",Current:20f,Max:20f},{Name:\"minecraft:player.hunger\",Current:19f,Max:20f}]"));
            var before = (NbtCompound)pack.Player.Clone();
            PlayerStatus.SetVitals(pack.Player, pack.Manifest.Source, 8, 3);
            var result = Migration.Prepare(pack, pack.Manifest.Source, before, new ImportOptions("replace", ["effects", "vitals"]));
            Check(result.Plan.CanApply && NbtData.At(result.Player, ["Attributes", "0", "Current"]) is NbtFloat { Value: 8 }, "Bedrock health");
            var info = new WorldInfo("测试", Edition.Java, "1.21.1", 3955);
            var modern = new PlayerPackage(new(1, info, "local", DateTimeOffset.UtcNow), new NbtCompound(""));
            PlayerStatus.SetEffect(modern.Player, info, "poison", 2, 3);
            var original = (NbtCompound)NbtTag.ParseSnbt("{active_effects:[{id:\"mod:blessing\",duration:200}]}");
            var changed = Migration.Prepare(modern, info, original, new ImportOptions("replace", ["effects"]));
            Check(NbtData.Text(NbtData.At(changed.Player, ["active_effects", "0", "id"])) == "mod:blessing" &&
                NbtData.Number(NbtData.At(changed.Player, ["active_effects", "1", "duration"])) == 60, "lost custom effect or wrong time");
        });
        test("Bedrock starter uses its own item IDs and keeps the exact world version on rejected edits", () =>
        {
            const string edition = "bedrock", name = "基岩开局";
            string[] Items(string version) => Call(new { command = "vanilla-items", edition, version })
                .GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!).ToArray();
            var ids = Items("1.26.45.1.0");
            Check(ids.Contains("minecraft:empty_map") && !ids.Contains("minecraft:map") && ids.Contains("minecraft:shield") &&
                ids.Contains("minecraft:mace") && !Items("1.20.0.0.0").Contains("minecraft:mace"), "wrong picker");
            Check(ids.Distinct().Count() == ids.Length, "duplicate Bedrock ID");
            Check(BedrockVersionCatalog.ItemName("empty_map") == "空地图", "missing localized fallback");
            Call(new { command = "role-new", edition, name, version = "1.26.71.1.0" });
            Call(new { command = "role-new", edition, name, version = "1.21.120.1.0" });
            Reject("invalid_edition", new { command = "role-new", name, edition = "other", version = "1.20.1" });
            foreach (var version in new[] { "unknown", "1.20.1", "1.21.120.0.-1", "1.21.120.0.0.0" })
                Reject("unsupported_version", new { command = "role-new", name, edition, version });
            Reject("unsupported_version", new { command = "role-convert", version = "1.20.1" });
            var info = Call(new { command = "role-show" }).GetProperty("manifest").GetProperty("source");
            Check(info.GetProperty("version").GetString() == "1.21.120.1.0" && info.GetProperty("edition").GetString() == edition, "draft lost");
            var plan = Call(new { command = "role-plan", target = bedrock, player = "~local_player", options = new ImportOptions("replace", ["inventory"]) });
            Check(plan.GetProperty("canApply").GetBoolean() && plan.ToString().Contains("1.21.120.1.0"), "revision conversion missing");
            Call(new { command = "role-close" });
        });
        test("Blank Bedrock starter survives editing, saving, reopening and importing to a world copy", () =>
        {
            const string name = "基岩开局", player = "~local_player";
            var before = Read(bedrock, player);
            var created = Call(new { command = "role-new", edition = "bedrock", name, version = "1.21.120.0.0" });
            Check(created.GetProperty("status").GetProperty("health").GetInt32() == 20 &&
                created.GetProperty("status").GetProperty("food").GetInt32() == 20, "bad default vitals");
            object Add(string container, int slot, string id, int count = 1) =>
                new { command = "role-edit", op = "add", container, slot, resourceId = "minecraft:" + id, count };
            Reject("invalid_count", Add("Inventory", 0, "diamond_sword", 2));
            Reject("invalid_slot", Add("Armor", 0, "diamond_boots"));
            Call(Add("Inventory", 0, "bread", 5));
            Reject("invalid_count", new { command = "role-edit", op = "count", path, count = 65 });
            Reject("invalid_slot", new { command = "vault-store", path = new[] { "Mainhand", "0" } });
            var moved = Call(new { command = "role-edit", op = "move", path, slot = 1 });
            var hand = moved.GetProperty("containers").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "Mainhand");
            Check(hand.GetProperty("items")[0].GetProperty("count").GetInt32() == 0, "stale mainhand after moving bread");
            Call(new { command = "role-edit", op = "move", path = new[] { "Inventory", "1" }, slot = 0 });
            Call(Add("Inventory", 35, "diamond_helmet"));
            Call(new { command = "role-edit", op = "swap", path = new[] { "Inventory", "35" }, container = "Armor", slot = 0 });
            Call(Add("Offhand", 0, "shield"));
            Call(Add("EnderChestInventory", 26, "ender_pearl", 16));
            Call(new { command = "role-edit", op = "vitals", health = 9, food = 4 });
            Call(new { command = "role-edit", op = "effect", resourceId = "weakness", level = 2, seconds = 60 });
            var file = Call(new { command = "preset-save", name }).GetProperty("output").GetString()!;
            var pack = PackageStore.Load(file);
            var p = pack.Player;
            Check(p["UniqueID"] == null && p["UUID"] == null && p["DataVersion"] == null, "synthetic identity or Java version");
            var withVitals = (NbtCompound)before.Clone();
            NbtData.Set(withVitals, ["Attributes"], NbtTag.ParseSnbt("[{Name:\"minecraft:health\",Current:20f,Max:24f},{Name:\"minecraft:player.hunger\",Current:20f,Max:20f}]"));
            var vitals = Migration.Prepare(pack, pack.Manifest.Source, withVitals, new ImportOptions("replace", ["vitals"]));
            Check(vitals.Plan.CanApply && NbtData.At(vitals.Player, ["Attributes", "0", "Current"]) is NbtFloat { Value: 9 } &&
                NbtData.At(vitals.Player, ["Attributes", "0", "Max"]) is NbtFloat { Value: 24 } &&
                NbtData.At(vitals.Player, ["Attributes", "1", "Current"]) is NbtFloat { Value: 4 }, "lost target limits or preset vitals");
            foreach (var (key, size) in new[] { ("Inventory", 36), ("EnderChestInventory", 27), ("Armor", 4), ("Offhand", 1), ("Mainhand", 1) })
            {
                var slots = (NbtList)p[key]!;
                Check(slots.Count == size, key + " size");
                for (var i = 0; i < size; i++)
                {
                    var slot = (NbtCompound)slots[i];
                    Check(size > 4 ? NbtData.Number(slot["Slot"]) == i : slot["Slot"] == null, key + " slot");
                    Check(slot["Name"] is NbtString && slot["Count"] is NbtByte && slot["Damage"] is NbtShort, key + " types");
                }
            }
            Check(NbtData.Text(NbtData.At(p, ["Armor", "0", "Name"])) == "minecraft:diamond_helmet" &&
                NbtData.Text(NbtData.At(p, ["Mainhand", "0", "Name"])) == "minecraft:bread" &&
                NbtData.Number(NbtData.At(p, ["Mainhand", "0", "Count"])) == 5, "wrong equipment");
            Call(new { command = "role-close" });
            var reopened = Call(new { command = "role-open", preset = name });
            Check(reopened.GetProperty("status").GetProperty("health").GetInt32() == 9 &&
                reopened.GetProperty("status").GetProperty("food").GetInt32() == 4, "lost vitals");
            var sections = new ImportOptions("replace", ["inventory", "equipment", "enderChest", "experience", "effects"]);
            var plan = Call(new { command = "role-plan", target = bedrock, player, options = sections });
            Check(plan.GetProperty("canApply").GetBoolean(), plan.ToString());
            var output = Path.Combine(run, "bedrock-starter.mcworld");
            Call(new { command = "role-import", target = bedrock, player, options = sections, output });
            var result = Read(output, player);
            foreach (var key in new[] { "Inventory", "EnderChestInventory", "Armor", "Offhand", "Mainhand", "PlayerLevel", "PlayerLevelProgress", "ActiveEffects" })
                Check(NbtData.Equal(result[key], p[key]), "lost " + key);
            foreach (var key in new[] { "UniqueID", "Pos", "UnknownMod" }) Check(NbtData.Equal(before[key], result[key]), key);
            Check(NbtData.Equal(before, Read(bedrock, player)), "original player modified");
            Call(new { command = "role-close" });
        });
    }
}
