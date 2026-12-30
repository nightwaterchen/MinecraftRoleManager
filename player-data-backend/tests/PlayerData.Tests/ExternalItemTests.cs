using System.IO.Compression;
using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class ExternalItemTests
{
    static void Check(bool ok, string problem) { if (!ok) throw new Exception(problem); }
    static NbtCompound Tag(string snbt) { var data = (NbtCompound)NbtTag.ParseSnbt(snbt); data.Name = ""; return data; }
    static NbtCompound Read(string dir, string file = "level") =>
        NbtData.Read(File.ReadAllBytes(Path.Combine(dir, file + ".dat")), Edition.Java);
    static void Write(string dir, string file, NbtCompound value) =>
        File.WriteAllBytes(Path.Combine(dir, file + ".dat"), NbtData.Write(value, Edition.Java, NbtCompression.GZip));
    static NbtCompound Player(string dir) => (NbtCompound)NbtData.At(Read(dir), ["Data", "Player"])!;
    static NbtList Rows(string dir) => (NbtList)NbtData.At(Read(dir, Bags), ["data", "backpackContents"])!;
    const string Bags = "data/sophisticatedbackpacks";
    const string Id = "sophisticatedbackpacks:diamond_backpack";
    const string Friend = "ffffffff-ffff-ffff-ffff-ffffffffffff";
    static readonly string[] Back = ["neoforge:attachments","curios:inventory","Curios","0","StacksHandler","Stacks","Items"];
    static readonly string[] Nested = ["contents","inventory","Items"];

    public static void Run(Action<string, Action> test, string run, string source, string target)
    {
        var lib = Path.Combine(run, "items-library");
        var service = new BackendService(lib);
        JsonElement Call(object request) => JsonSerializer.SerializeToElement(service.Execute(JsonSerializer.SerializeToElement(request, Json.Options)), Json.Options);
        void Reject(string code, object request)
        {
            try { Call(request); } catch (BackendException e) when (e.Code == code) { return; }
            throw new Exception("Expected " + code);
        }
        string Copy(string dir, string name)
        {
            var copy = Path.Combine(run, name);
            WorldSnapshot.CopyDirectory(dir, copy, _ => true);
            Directory.CreateDirectory(Path.Combine(copy, "data"));
            return copy;
        }
        void Map(string dir, int number, int version, byte color)
        {
            var map = Tag("{data:{dimension:\"minecraft:overworld\",locked:0b,extra:77}}");
            ((NbtCompound)map["data"]!).Add(new NbtByteArray("colors", Enumerable.Repeat(color, 16384).ToArray()));
            map.Add(new NbtInt("DataVersion", version));
            Write(dir, "data/map_" + number, map);
        }
        var origin = Copy(source, "items-source");
        var dest = Copy(target, "items-target");
        var level = Read(origin);
        NbtData.Set(level, ["Data","Player","Inventory"], NbtTag.ParseSnbt("""
            [{id:"sophisticatedbackpacks:diamond_backpack",Slot:0b,Count:1b,tag:{contentsUuid:[I;1,2,3,-4]}},
             {id:"minecraft:filled_map",Slot:2b,Count:1b,tag:{map:3}}]
            """));
        Write(origin, "level", level);
        Write(origin, Bags, Tag("""
            {DataVersion:3465,data:{accessLogRecords:[{playerName:"Private"}],backpackContents:[
             {uuid:[I;1,2,3,-4],contents:{inventory:{Size:27,Items:[
               {id:"example:rare",Slot:0,Count:2b,realCount:300},
               {id:"minecraft:filled_map",Slot:1,Count:1b,tag:{map:3}}]},settings:{remember:1b}}},
             {uuid:[I;9,8,7,6],contents:{OtherPlayer:1b}}]}}
            """));
        Map(origin, 3, 3465, 22);
        Map(origin, 4, 3465, 99);
        Write(dest, Bags, Tag("""
            {DataVersion:3465,data:{accessLogRecords:[{playerName:"KeepMe"}],backpackContents:[
              {uuid:[I;1,2,3,-4],contents:{keep:45}}],other:37}}
            """));
        Map(dest, 3, 3465, 66);
        Map(dest, 8, 3465, 77);
        Write(dest, "data/idcounts", Tag("{DataVersion:3465,data:{map:5,other:99}}"));
        var options = new ImportOptions("replace", ["inventory"]);
        var archive = Path.Combine(run, "items.mcplayer");
        test("Export follows only referenced storage and maps, without access logs", () =>
        {
            Call(new { command = "role-open", world = origin, player = "local" });
            Call(new { command = "role-save", output = archive });
            using var zip = ZipFile.OpenRead(archive);
            var data = zip.Entries.Where(e => e.FullName.StartsWith("items/")).ToArray();
            Check(data.Length == 2 && data.Any(e => e.FullName == "items/map_3.nbt"), "wrong selection");
            var bag = data.Single(e => e.FullName.StartsWith("items/backpack_"));
            using var input = bag.Open(); using var bytes = new MemoryStream(); input.CopyTo(bytes);
            var row = NbtData.Read(bytes.ToArray(), Edition.Java);
            Check(row.Count == 2 && NbtData.Equal(row["contents"], ((NbtCompound)Rows(origin)[0])["contents"]), "unrelated data or truncated");
        });
        test("Re-import rewrites colliding links only in the selected player's copy and advances stale map counter", () =>
        {
            var output = Path.Combine(run, "items-copy");
            Call(new { command = "role-open", package = archive });
            var before = Read(dest, Bags);
            var plan = Call(new { command = "role-plan", target = dest, player = Friend, options });
            var again = Call(new { command = "role-plan", target = dest, player = Friend, options });
            Check(plan.GetRawText() == again.GetRawText(), "preview changed draft");
            Check(plan.GetProperty("checks").EnumerateArray().Any(x => x.GetProperty("id").GetString() == "example:rare"), "nested registry check");
            var result = Call(new { command = "role-import", target = dest, player = Friend, options, output });
            Check(JsonElement.DeepEquals(result.GetProperty("plan"), plan), "different preview");
            var saved = Read(output, "playerdata/" + Friend);
            var bag = (NbtCompound)Rows(output)[1];
            var slots = ((NbtList)saved["Inventory"]!).OfType<NbtCompound>().ToDictionary(i => (int)NbtData.Number(i["Slot"])!);
            Check(!NbtData.Equal(bag["uuid"], ((NbtCompound)Rows(origin)[0])["uuid"]) &&
                NbtData.Equal(bag["uuid"], NbtData.At(slots[0], ["tag","contentsUuid"])), "wrong bag UUID");
            Check(NbtData.Number(NbtData.At(bag, [.. Nested,"0","realCount"])) == 300, "stack extension lost");
            Check(NbtData.Number(NbtData.At(bag, [.. Nested,"1","tag","map"])) == 9 &&
                NbtData.Number(NbtData.At(slots[2], ["tag","map"])) == 9, "wrong nested map id");
            var counts = Read(output, "data/idcounts");
            Check(NbtData.Number(NbtData.At(counts, ["data","map"])) == 9 && NbtData.Number(NbtData.At(counts, ["data","other"])) == 99, "count");
            Check(NbtData.Equal(Read(output, "data/map_9"), Read(origin, "data/map_3")), "map changed");
            Check(NbtData.Equal(Player(output), Player(dest)) && NbtData.Equal(Read(dest, Bags), before) && Rows(dest).Count == 1, "original changed");
            Check(NbtData.Equal(Rows(output)[0], Rows(dest)[0]) && NbtData.Equal(Read(output, "data/map_3"), Read(dest, "data/map_3")) &&
                NbtData.Equal(NbtData.At(before, ["data","accessLogRecords"]), NbtData.At(Read(output, Bags), ["data","accessLogRecords"])), "destination changed");
            Check(NbtData.Equal(PackageStore.Load(archive).Player["Inventory"], Player(origin)["Inventory"]), "draft mutated");
        });
        test("Old package cannot accidentally bind to the target's namesake storage, unrelated sections still work", () =>
        {
            var old = Path.Combine(run, "items-old.mcplayer");
            using (var world = WorldSnapshot.Open(origin, readOnly: true))
                PackageStore.Save(new(new(1, world.Info, "local", DateTimeOffset.UtcNow), world.ReadPlayer("local")), old);
            Call(new { command = "role-open", package = old });
            var plan = Call(new { command = "role-plan", target = dest, player = "local", options });
            Check(!plan.GetProperty("canApply").GetBoolean() && plan.GetProperty("conflicts").EnumerateArray().Any(x => x.GetString()!.Contains("重新导出")), "old package silently bound");
            Reject("missing_item_data", new { command = "vault-store", path = new[] { "Inventory", "0" } });
            var xp = Call(new { command = "role-plan", target = dest, player = "local", options = new ImportOptions("replace", ["experience"]) });
            Check(xp.GetProperty("canApply").GetBoolean(), "independent section rejected");
        });
        test("Storing, taking once and reloading a preset retains distinct backpack contents and maps", () =>
        {
            Call(new { command = "role-open", package = archive });
            string[] path = ["Inventory", "0"];
            Reject("invalid_count", new { command = "role-edit", op = "count", count = 2, path });
            Reject("invalid_item", new { command = "role-edit", op = "add", resourceId = "minecraft:filled_map", count = 1 });
            var after = Call(new { command = "vault-store", path });
            Check(after.GetProperty("manifest").GetProperty("itemFiles").GetArrayLength() == 1, "orphan backpack persisted");
            var file = Directory.GetFiles(Path.Combine(lib, "仓库"), "*.mcitem").Single();
            var name = Path.GetFileNameWithoutExtension(file);
            var saved = PackageStore.Load(file);
            Check(saved.ItemData?.Count == 2 && saved.Manifest.StoredItem?.Id == Id, "vault only saved outer item");
            Call(new { command = "role-open", package = archive });
            Call(new { command = "vault-store", path });
            var secondFile = Directory.GetFiles(Path.Combine(lib, "仓库"), "*.mcitem").Single(candidate => candidate != file);
            var secondName = Path.GetFileNameWithoutExtension(secondFile);
            Call(new { command = "role-open", world = target, player = "local" });
            Call(new { command = "vault-take", name, slot = 1 });
            Call(new { command = "vault-take", name = secondName, slot = 2 });
            Check(!File.Exists(file) && !File.Exists(secondFile), "taken vault item was not consumed");
            Call(new { command = "preset-save", name = "行囊" });
            Call(new { command = "role-close" });
            Call(new { command = "role-open", preset = "行囊" });
            var output = Path.Combine(run, "items-twice");
            Call(new { command = "role-import", target, player = "local", options, output });
            var records = Rows(output).OfType<NbtCompound>().ToArray();
            Check(records.Length == 2 && !NbtData.Equal(records[0]["uuid"], records[1]["uuid"]), "shared UUID");
            var ids = records.Select(r => NbtData.Number(NbtData.At(r, [.. Nested, "1", "tag", "map"]))).ToHashSet();
            Check(ids.SetEquals([3, 4]) && NbtData.Equal(Read(output, "data/map_4"), Read(origin, "data/map_3")), "nested maps aliased");
        });
        test("Missing nested map, unreadable target or incomplete package never publishes a partial world", () =>
        {
            var broken = Copy(origin, "items-broken-source");
            File.Delete(Path.Combine(broken, "data", "map_3.dat"));
            var role = Call(new { command = "role-open", world = broken, player = "local" });
            Check(role.GetProperty("warnings").GetArrayLength() > 0, "no warning about missing map");
            var output = Path.Combine(run, "items-cancelled");
            Reject("import_conflict", new { command = "role-import", target, player = "local", options, output });
            Reject("missing_item_data", new { command = "vault-store", path = new[] { "Inventory","0" } });
            Check(!Directory.Exists(output), "partial world");
            var corrupt = Copy(dest, "items-broken-target");
            File.WriteAllBytes(Path.Combine(corrupt, "data", "sophisticatedbackpacks.dat"), [31,139,1,0]);
            Call(new { command = "role-open", package = archive });
            var plan = Call(new { command = "role-plan", target = corrupt, player = "local", options });
            Check(!plan.GetProperty("canApply").GetBoolean(), "rewrote corrupt storage");
            Reject("import_conflict", new { command = "role-import", target = corrupt, player = "local", options, output });
            Check(!Directory.Exists(output), "published partial world");
            var bad = Path.Combine(run, "items-truncated.mcplayer");
            File.Copy(archive, bad);
            using (var zip = ZipFile.Open(bad, ZipArchiveMode.Update)) zip.GetEntry("items/map_3.nbt")!.Delete();
            Reject("invalid_package", new { command = "role-open", package = bad });
        });
        test("Java visual selections, house packages, player capsules and vault round trip a chest-held backpack", () =>
        {
            var world = Copy(origin, "items-selection");
            var house = Path.Combine(run, "items-house.mchouse");
            var folder = Path.Combine(world, "generated", "housebridge", "structures");
            Directory.CreateDirectory(folder);
            var template = Tag("""
              {DataVersion:3465,HouseBridge:{Dimension:"minecraft:overworld",Origin:[I;0,64,0]},
               size:[1,1,1],palette:[{Name:"minecraft:chest"}],entities:[],blocks:[{state:0,pos:[0,0,0],
               nbt:{id:"minecraft:chest",Items:[{Slot:0b,id:"sophisticatedbackpacks:diamond_backpack",Count:1b,tag:{contentsUuid:[I;1,2,3,-4]}}]}}]}
              """);
            File.WriteAllBytes(Path.Combine(folder, "selection_travel.nbt"), NbtData.Write(template, Edition.Java, NbtCompression.GZip));
            Call(new { command = "house-export-selection", world, selection = "housebridge:selection_travel", name = "行李", output = house });
            var packed = HouseStore.Load(house);
            Check(packed.Manifest.SchemaVersion == 2 && packed.ItemData?.Count == 2, "missing house attachments");
            var direct = Path.Combine(run, "items-house-copy");
            Call(new { command = "house-import", package = house, target = dest, player = "local", output = direct });
            void CheckInstalled(string output)
            {
                var structure = NbtData.Read(File.ReadAllBytes(Path.Combine(output,"generated","housebridge","structures","h" + packed.Manifest.Id + ".nbt")), Edition.Java);
                var uuid = NbtData.At(structure, ["blocks","0","nbt","Items","0","tag","contentsUuid"]);
                var record = Rows(output).OfType<NbtCompound>().Single(x => NbtData.Equal(x["uuid"], uuid));
                Check(!NbtData.Equal(uuid, ((NbtCompound)Rows(dest)[0])["uuid"]) &&
                    NbtData.Number(NbtData.At(record,[.. Nested,"1","tag","map"])) == 9, "chest or inner item still links to old data");
                Check(NbtData.Equal(Read(output,"data/map_9"), Read(origin,"data/map_3")), "house map");
            }
            CheckInstalled(direct);
            Call(new { command = "role-open", world = target, player = "local" });
            var attached = Call(new { command = "role-attach-house", package = house });
            var capsule = attached.GetProperty("containers").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "Inventory")
                .GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetString() == "housebridge:deployer");
            Call(new { command = "vault-store", path = capsule.GetProperty("path") });
            var name = Directory.GetFiles(Path.Combine(lib,"仓库"),"*.mcitem").Single(f => PackageStore.Load(f).Manifest.StoredItem?.Id == "housebridge:deployer");
            Call(new { command = "vault-take", name = Path.GetFileNameWithoutExtension(name) });
            var output = Path.Combine(run, "items-capsule-copy");
            Call(new { command = "role-import", target = dest, player = "local", options, output });
            CheckInstalled(output);
            var recovery = Path.Combine(run, "items-recovered.mcplayer");
            Call(new { command = "export", world = output, player = "local", output = recovery });
            Check(PackageStore.Load(recovery).ItemData?.Count == 2, "recapture lost external records");
        });
        test("Twilight Forest map types share the counter with vanilla and retain mod data", () =>
        {
            var world = Copy(source, "items-twilight");
            var root = Read(world);
            NbtData.Set(root, ["Data","Player","Inventory"], NbtTag.ParseSnbt("""
                [{id:"twilightforest:filled_magic_map",Slot:0b,Count:1b,tag:{map:5}},
                 {id:"twilightforest:filled_maze_map",Slot:1b,Count:1b,tag:{map:6}},
                 {id:"twilightforest:filled_ore_map",Slot:2b,Count:1b,tag:{map:7}}]
                """));
            Write(world, "level", root);
            foreach (var name in new[] { "magicmap_5", "mazemap_6","mazemap_7" })
            {
                var map = Read(origin, "data/map_3");
                NbtData.Set(map, ["data","features"], new NbtByteArray([1,2,4]));
                Write(world, "data/" + name, map);
            }
            var to = Copy(dest, "items-twilight-target");
            Write(to, "data/magicmap_12", Read(world,"data/magicmap_5"));
            Call(new { command = "role-open", world, player = "local" });
            var output = Path.Combine(run, "items-twilight-copy");
            Call(new { command = "role-import", target = to, player = "local", options, output });
            var maps = ((NbtList)Player(output)["Inventory"]!).OfType<NbtCompound>().Where(i => NbtData.Number(i["Slot"]) < 3)
                .Select(v => NbtData.Number(NbtData.At(v, ["tag","map"]))).ToArray();
            Check(maps.SequenceEqual(new long?[] { 13,14,15 }) && NbtData.Number(NbtData.At(Read(output,"data/idcounts"), ["data","map"])) == 15, "map numbers");
            Check(NbtData.Equal(Read(output,"data/magicmap_13"),Read(world,"data/magicmap_5")) &&
                NbtData.Equal(Read(output,"data/mazemap_14"),Read(world,"data/mazemap_6")) &&
                NbtData.Equal(Read(output,"data/mazemap_15"),Read(world,"data/mazemap_7")), "lost map features");
        });
        test("Registry can flag only a backpack's contents, vaulting the whole item removes that conflict", () =>
        {
            var to = Copy(target, "items-registry");
            var root = Read(to);
            NbtData.Set(root, ["fml"], NbtTag.ParseSnbt("""
                {Registries:{"minecraft:item":{ids:[{K:"sophisticatedbackpacks:diamond_backpack",V:21}]}}}
                """));
            Write(to, "level", root);
            var shown = Call(new { command = "role-open", world = origin, player = "local" });
            var details = shown.GetProperty("containers")[0].GetProperty("items")[0].GetProperty("contents");
            Check(details.GetProperty("stacks")[0].GetProperty("count").GetInt32() == 300 && details.GetProperty("maps")[0].GetInt32() == 3, "description");
            var prepare = new { command = "role-plan", target = to, player = "local", options };
            var plan = Call(prepare);
            Check(!plan.GetProperty("canApply").GetBoolean() && plan.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("status").GetString() == "unregistered").GetProperty("id").GetString() == "example:rare", "registry nested");
            Call(new { command = "vault-store", path = new[] { "Inventory","0" } });
            Check(Call(prepare).GetProperty("canApply").GetBoolean(), "orphaned dependency");
        });
        test("Opening legacy references warns immediately and taking a matching vault item cannot repair them by accident", () =>
        {
            var before = Call(new { command = "role-open", package = Path.Combine(run, "items-old.mcplayer") });
            Check(before.GetProperty("warnings").EnumerateArray().Any(w => w.GetString()!.Contains("重新导出")), "no warning on open");
            var file = Directory.GetFiles(Path.Combine(lib,"仓库"),"*.mcitem").First(f => PackageStore.Load(f).Manifest.StoredItem?.Id == Id);
            var taken = Call(new { command = "vault-take", name = Path.GetFileNameWithoutExtension(file), slot = 5 });
            var items = taken.GetProperty("containers")[0].GetProperty("items");
            Check(items[0].GetProperty("contents").GetProperty("problems").GetArrayLength() > 0 &&
                items[2].GetProperty("contents").GetProperty("stacks").GetArrayLength() == 2, "legacy id hijacked");
            var path = new[] { "Inventory","0" };
            Call(new { command = "role-edit", op = "remove", path });
            var fixedRole = Call(new { command = "role-edit", op = "remove", path });
            Check(fixedRole.GetProperty("warnings").GetArrayLength() == 0, "stale warning");
            var plan = Call(new { command = "role-plan", target, player = "local", options });
            Check(plan.GetProperty("canApply").GetBoolean(), "remaining vault item is valid");
        });
        test("Legacy house with an unresolved chest item cannot borrow a matching target record", () =>
        {
            var loaded = HouseStore.Load(Path.Combine(run, "items-house.mchouse"));
            var legacy = Path.Combine(run, "items-old.mchouse");
            HouseStore.Save(new HousePackage(loaded.Manifest with { SchemaVersion = 1, ItemFiles = null }, loaded.Structure), legacy);
            var plan = Call(new { command = "house-plan-import", package = legacy, target = dest, player = "local" });
            Check(!plan.GetProperty("canApply").GetBoolean() && plan.GetProperty("conflicts").EnumerateArray().Any(x => x.GetString()!.Contains("重新导出")), "old house not blocked");
            Call(new { command = "role-open", world = dest, player = "local" });
            Reject("missing_item_data", new { command = "role-attach-house", package = legacy });
        });
        test("A capsule inside a mod backpack follows its renamed structure when the destination already owns that house ID", () =>
        {
            const string house = "h1234567890abcdef1234567890abcdef";
            var world = Copy(origin,"items-nested-house");
            var to = Copy(dest,"items-conflicting-house");
            var structure = HouseStore.Load(Path.Combine(run,"items-house.mchouse")).Structure;
            NbtData.Set(structure, ["blocks","0","nbt","Items"], new NbtList("Items", NbtTagType.Compound));
            var table = Read(world,Bags);
            NbtData.Set(table, ["data","backpackContents","0",.. Nested,"0"], NbtTag.ParseSnbt("""
                {id:"housebridge:deployer",Slot:0,Count:1b,tag:{HouseBridge:{House:"housebridge:h1234567890abcdef1234567890abcdef",Name:"行李屋"}}}
                """));
            Write(world,Bags,table);
            string Template(string dir, string key)
            {
                var folder = Path.Combine(dir,"generated","housebridge","structures");
                Directory.CreateDirectory(folder);
                return Path.Combine(folder,key + ".nbt");
            }
            var sourceBytes = NbtData.Write(structure,Edition.Java,NbtCompression.GZip);
            File.WriteAllBytes(Template(world,house),sourceBytes);
            NbtData.Set(structure, ["palette","0","Name"], new NbtString("minecraft:barrel"));
            var targetBytes = NbtData.Write(structure,Edition.Java,NbtCompression.GZip);
            File.WriteAllBytes(Template(to,house),targetBytes);
            var opened = Call(new { command = "role-open", world, player = "local" });
            Check(opened.GetProperty("manifest").GetProperty("houses").GetArrayLength() == 1, "hidden capsule missed");
            var output = Path.Combine(run,"items-nested-house-copy");
            Call(new { command = "role-import", target = to, player = "local", options, output });
            var key = NbtData.Text(NbtData.At((NbtCompound)Rows(output)[1],[.. Nested,"0","tag","HouseBridge","House"]))!.Split(':')[1];
            Check(key != house && File.ReadAllBytes(Template(output,key)).SequenceEqual(sourceBytes) &&
                File.ReadAllBytes(Template(output,house)).SequenceEqual(targetBytes), "stored capsule still links to the old template");
        });
        test("A nested capsule survives house, vault, preset, player backup and remapping of both houses and chest storage", () =>
        {
            var from = Copy(origin, "nested-source");
            var to = Copy(dest, "nested-destination");
            var folder = Path.Combine("generated", "housebridge", "structures");
            const string inner = "capsule_1234567890abcdef1234567890abcdef_3";
            var outer = Tag("""
              {DataVersion:3465,HouseBridge:{Dimension:"minecraft:overworld",Origin:[I;0,64,0]},
               size:[1,1,1],palette:[{Name:"minecraft:chest"}],entities:[],blocks:[{state:0,pos:[0,0,0],
               nbt:{id:"minecraft:chest",Items:[{Slot:0b,id:"housebridge:deployer",Count:1b,tag:{HouseBridge:{
               House:"housebridge:capsule_1234567890abcdef1234567890abcdef_3",Name:"内层",StandingOffset:1}}}]}}]}
              """);
            var child = HouseStore.Load(Path.Combine(run,"items-house.mchouse")).Structure;
            Directory.CreateDirectory(Path.Combine(from, folder));
            Directory.CreateDirectory(Path.Combine(to, folder));
            File.WriteAllBytes(Path.Combine(from,folder,"selection_outer.nbt"), NbtData.Write(outer, Edition.Java, NbtCompression.GZip));
            var childPath = Path.Combine(from,folder,inner + ".nbt");
            var house = Path.Combine(run,"nested.mchouse");
            var request = new { command = "house-export-selection", world = from, selection = "housebridge:selection_outer", name = "外层", output = house };
            Reject("missing_house", request);
            Check(!File.Exists(house), "saved an incomplete nested house");
            File.WriteAllBytes(childPath, NbtData.Write(child, Edition.Java, NbtCompression.GZip));
            Call(request);
            var loaded = HouseStore.Load(house);
            var parent = "h" + loaded.Manifest.Id;
            Check(loaded.Manifest.SchemaVersion == 3 && loaded.Structures!.ContainsKey(inner) && loaded.ItemData?.Count == 2, "nested archive missing data");
            Reject("nested_house", new { command = "house-native", package = house, output = Path.Combine(run, "incomplete.nbt") });
            var collision = Path.Combine(to, folder, inner + ".nbt");
            File.WriteAllText(collision, "keep");
            void Verify(string output, bool parentRenamed)
            {
                using var copy = WorldSnapshot.Open(output, readOnly: true);
                var warnings = new List<string>();
                var p = PortableHouses.Capture(copy, "local", warnings);
                var id = ((NbtList)p.Player["Inventory"]!).OfType<NbtCompound>().Single(x => NbtData.Text(x["id"]) == "housebridge:deployer");
                var key = NbtData.Text(NbtData.At(id, ["tag","HouseBridge","House"]))!.Split(':')[1];
                Check((key != parent) == parentRenamed && warnings.Count == 0 && p.Structures?.Count == 2, "unresolved parent or child");
                var innerKey = NbtData.Text(NbtData.At(p.Structures![key], ["blocks","0","nbt","Items","0","tag","HouseBridge","House"]))!.Split(':')[1];
                Check(innerKey != inner && p.Structures.ContainsKey(innerKey) && p.Manifest.Houses!.Single(l => l.Key == innerKey).StandingOffset == 1,
                    "nested reference was not rewritten in the outer file");
                Check(p.ItemData?.ContainsKey("map_9") == true && NbtData.Equal(p.ItemData["map_9"], Read(origin, "data/map_3")), "deep map missing");
                Check(File.ReadAllText(Path.Combine(output,folder,inner + ".nbt")) == "keep", "overwrote target child");
            }
            var direct = Path.Combine(run,"nested-direct");
            Call(new { command = "house-import", package = house, target = to, player = "local", output = direct });
            Verify(direct, false);
            File.WriteAllText(Path.Combine(to,folder,parent + ".nbt"), "keep parent");
            Call(new { command = "role-open", world = target, player = "local" });
            var draft = Call(new { command = "role-attach-house", package = house });
            var item = draft.GetProperty("containers")[0].GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetString() == "housebridge:deployer");
            Call(new { command = "vault-store", path = item.GetProperty("path") });
            var stored = Directory.GetFiles(Path.Combine(lib,"仓库"),"*.mcitem").Single(f => PackageStore.Load(f).Structures?.Count == 2);
            Call(new { command = "vault-take", name = Path.GetFileNameWithoutExtension(stored) });
            Call(new { command = "preset-save", name = "内外两栋" });
            Call(new { command = "role-open", preset = "内外两栋" });
            var plan = Call(new { command = "role-plan", target = to, player = "local", options });
            Check(plan.GetProperty("canApply").GetBoolean(), "nested import refused");
            var output = Path.Combine(run,"nested-role");
            Call(new { command = "role-import", target = to, player = "local", options, output });
            Verify(output, true);
            Call(new { command = "role-open", world = target, player = "local" });
            var replaced = Call(new { command = "role-import", target = output, player = "local",
                options = options with { BackupTarget = true }, output = Path.Combine(run,"nested-replaced") });
            var backup = PackageStore.Load(replaced.GetProperty("backup").GetString()!);
            Check(backup.Structures?.Count == 2 && backup.ItemData?.ContainsKey("map_9") == true, "backup missing nested data");
            var incomplete = Copy(output, "nested-incomplete");
            var childKey = backup.Manifest.Houses!.Single(link => link.StandingOffset == 1).Key;
            File.Delete(Path.Combine(incomplete, folder, childKey + ".nbt"));
            var blocked = Path.Combine(run,"nested-blocked");
            Reject("backup_failed", new { command = "role-import", target = incomplete, player = "local", options = options with { BackupTarget = true }, output = blocked });
            Check(!Directory.Exists(blocked), "incomplete backup allowed publishing");
        });
        test("NeoForge 1.21.1 Curios and modern backpack/map components round trip across worlds", () =>
        {
            var from = Copy(source, "items-modern");
            var to = Copy(target, "items-modern-target");
            foreach (var dir in new[] { from, to })
            {
                var root = Read(dir);
                NbtData.Set(root, ["Data","DataVersion"], new NbtInt(3955));
                NbtData.Set(root, ["Data","Version","Name"], new NbtString("1.21.1"));
                NbtData.Set(root, ["Data","Player","DataVersion"], new NbtInt(3955));
                NbtData.Set(root, ["Data","Player",Back[0]], Tag("""
                    {"curios:inventory":{Curios:[{Identifier:"back",StacksHandler:{Visible:0b,Stacks:{Size:1,Items:[]}}}]}}
                    """));
                if (dir == from)
                    NbtData.Set(root, ["Data","Player",.. Back], NbtTag.ParseSnbt("""
                        [{Slot:0,id:"sophisticatedbackpacks:netherite_backpack",count:1,components:{"sophisticatedcore:storage_uuid":[I;1,2,3,-4]}}]
                        """));
                Write(dir, "level", root);
            }
            Write(from, Bags, Tag("""
                {DataVersion:3955,data:{backpackContents:[{uuid:[I;1,2,3,-4],contents:{inventory:{Size:9,Items:[
                {Slot:0,id:"minecraft:filled_map",count:1,components:{"minecraft:map_id":3}}]}}}]}}
                """));
            Map(from, 3, 3955, 12);
            var role = Call(new { command = "role-open", world = from, player = "local" });
            Check(role.GetProperty("containers").EnumerateArray().Any(x => x.GetProperty("adapter").GetString() == "curios-1.21.1"), "missing adapter");
            var output = Path.Combine(run, "items-modern-copy");
            var result = Call(new { command = "role-import", target = to, player = "local", options = new ImportOptions("replace", ["curios"]), output });
            var slot = result.GetProperty("plan").GetProperty("slots").EnumerateArray().Single();
            Check(slot.GetProperty("container").GetString() == "back/Stacks" && slot.GetProperty("slot").GetInt32() == 0, "unreported accessory replacement");
            Check(NbtData.Equal(Rows(output), Rows(from)) && NbtData.Equal(NbtData.At(Player(output), Back), NbtData.At(Player(from), Back)), "new storage");
            Check(NbtData.Equal(Read(output, "data/map_3"), Read(from, "data/map_3")), "modern map lost");
        });
        test("Version changes reject attachments and preserve the original draft and nested payloads", () =>
        {
            foreach (var (from, version) in new[] { (origin, "1.21.1"), (Path.Combine(run, "items-modern"), "1.20.1") })
            {
                var before = Call(new { command = "role-open", world = from, player = "local" });
                Reject("item_data_version", new { command = "role-convert", version });
                Check(JsonElement.DeepEquals(before, Call(new { command = "role-show" })), "conversion altered draft");
                var saved = Path.Combine(run, "items-original-" + version + ".mcplayer");
                Call(new { command = "role-save", output = saved });
                Call(new { command = "role-close" });
                var reopened = Call(new { command = "role-open", package = saved });
                Check(JsonElement.DeepEquals(before.GetProperty("manifest"), reopened.GetProperty("manifest")) &&
                    PackageStore.Load(saved).ItemData?.Count == 2, "original attachments lost");
            }
            Call(new { command = "role-open", package = Path.Combine(run, "items-old.mcplayer") });
            Reject("item_data_version", new { command = "role-convert", version = "1.21.1" });

            Call(new { command = "role-open", package = archive });
            Call(new { command = "role-edit", op = "remove", path = new[] { "Inventory", "1" } });
            Reject("item_data_version", new { command = "role-convert", version = "1.21.1" });
            Check(Call(new { command = "role-show" }).GetProperty("manifest").GetProperty("itemFiles").GetArrayLength() == 2,
                "nested maps no longer bound");

            using (var world = WorldSnapshot.Open(origin, readOnly: true))
            {
                var player = world.ReadPlayer("local");
                NbtData.Set(player, ["Inventory"], new NbtList("Inventory", NbtTagType.Compound));
                NbtData.Set(player, ["EnderItems"], NbtTag.ParseSnbt("""
                    [{id:"minecraft:shulker_box",Slot:0b,Count:1b,tag:{BlockEntityTag:{Items:[
                    {id:"minecraft:filled_map",Slot:0b,Count:1b,tag:{map:3}}]}}}]
                    """));
                var nested = Path.Combine(run, "items-old-ender.mcplayer");
                PackageStore.Save(new(new(1, world.Info, "local", DateTimeOffset.UtcNow), player), nested);
                Call(new { command = "role-open", package = nested });
                Reject("item_data_version", new { command = "role-convert", version = "1.21.1" });
            }
            Call(new { command = "role-new", name = "empty bag", version = "1.20.1" });
            Call(new { command = "role-edit", op = "add", resourceId = Id, count = 1 });
            var converted = Call(new { command = "role-convert", version = "1.21.1" });
            Check(converted.GetProperty("warnings").EnumerateArray().Any(w => w.GetString()!.Contains(Id)), "mod item warning lost");
        });
        test("Old incorrectly converted backpacks warn on reopen and cannot be imported in either direction", () =>
        {
            foreach (var (from, to, suffix) in new[] {
                (origin, Path.Combine(run, "items-modern-target"), "modern"),
                (Path.Combine(run, "items-modern"), dest, "legacy") })
            {
                using var sourceWorld = WorldSnapshot.Open(from, readOnly: true);
                using var targetWorld = WorldSnapshot.Open(to, readOnly: true);
                var player = sourceWorld.ReadPlayer("local");
                var bag = PortableHouses.Compounds(player).First(c => NbtData.Text(c["id"]) is string id && id.StartsWith("sophisticatedbackpacks:"));
                var stack = (NbtCompound)bag.Clone();
                NbtData.Set(stack, ["Slot"], new NbtByte(0));
                var oldPlayer = (NbtCompound)targetWorld.ReadPlayer("local").Clone();
                NbtData.Set(oldPlayer, ["Inventory"], new NbtList("Inventory", NbtTagType.Compound) { stack });
                var old = Path.Combine(run, "items-misconverted-" + suffix + ".mcplayer");
                PackageStore.Save(new(new(1, targetWorld.Info, "local", DateTimeOffset.UtcNow), oldPlayer), old);
                var opened = Call(new { command = "role-open", package = old });
                Check(opened.GetProperty("warnings").EnumerateArray().Any(w => w.GetString()!.Contains("版本不符")), "reference silently ignored");
                var plan = Call(new { command = "role-plan", target = to, player = "local", options });
                Check(!plan.GetProperty("canApply").GetBoolean(), "old conversion silently imported");
                var output = Path.Combine(run, "items-misconverted-copy-" + suffix);
                Reject("import_conflict", new { command = "role-import", target = to, player = "local", options, output });
                Check(!Directory.Exists(output), "published invalid copy");
            }
        });
        test("Mismatched Curios slots only block when occupied and can be moved without clearing the target", () =>
        {
            var from = Path.Combine(run, "items-modern");
            var to = Copy(Path.Combine(run, "items-modern-target"), "items-curios-conflict");
            var level = Read(to);
            NbtData.Set(level, ["Data","Player",.. Back[..^1],"Size"], new NbtInt(2));
            NbtData.Set(level, ["Data","Player",.. Back], NbtTag.ParseSnbt("[{Slot:1,id:\"example:cape\",count:1}]"));
            Write(to, "level", level);
            Call(new { command = "role-open", world = from, player = "local" });
            var both = new ImportOptions("replace", ["inventory","curios"]);
            var plan = Call(new { command = "role-plan", target = to, player = "local", options = both });
            Check(!plan.GetProperty("canApply").GetBoolean() && plan.GetProperty("incompatibleAccessories")[0].GetString() == "back/Stacks", "lost mismatch");
            Call(new { command = "role-edit", op = "move", path = Back.Append("0").ToArray() });
            var output = Path.Combine(run, "items-curios-resolved");
            Call(new { command = "role-import", target = to, player = "local", options = both, output });
            var after = Player(output);
            Check(NbtData.Equal(NbtData.At(after, Back), NbtData.At(Player(to), Back)), "different target slot cleared");
            var bag = ((NbtList)after["Inventory"]!).OfType<NbtCompound>().Single(i => NbtData.Text(i["id"]) == "sophisticatedbackpacks:netherite_backpack");
            Check(bag["Slot"] is NbtByte && NbtData.Equal(NbtData.At(bag, ["components","sophisticatedcore:storage_uuid"]), ((NbtCompound)Rows(output)[0])["uuid"]), "backpack move");
        });
    }
}
