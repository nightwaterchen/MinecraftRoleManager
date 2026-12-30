using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static partial class HouseTests
{
    private static readonly BackendService Service = new();
    private static object Call(object request) => Service.Execute(JsonSerializer.SerializeToElement(request, Json.Options));
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static NbtCompound Tag(string snbt, string? name = "") { var tag = (NbtCompound)NbtTag.ParseSnbt(snbt); tag.Name = name; return tag; }
    private static void Reject(string code, Action action) { try { action(); } catch (BackendException ex) when (ex.Code == code) { return; } throw new Exception("Expected " + code); }
    private static Dictionary<string, string> Hashes(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(p => Path.GetRelativePath(folder, p), p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
    public static void Run(Action<string, Action> test, string run)
    {
        var root = Path.Combine(run, "houses"); Directory.CreateDirectory(root);
        var source = BedrockWorld(Path.Combine(root, "source")); var target = BedrockWorld(Path.Combine(root, "target"));
        var before = Hashes(source); var targetBefore = Hashes(target);
        WorldTileTests(test, root, source);
        var path = Path.Combine(root, "home.mchouse");
        var box = new BlockBox(new(-2, 64, -2), new(2, 67, 2));
        var selection = new { mode = "box", bounds = box };
        test("Bedrock binary TAG_String bytes survive clone, package codec and typed views", () =>
        {
            using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
            writer.Write((byte)10); writer.Write((ushort)0); writer.Write((byte)8); writer.Write((ushort)10); writer.Write(System.Text.Encoding.UTF8.GetBytes("StorageKey"));
            writer.Write((ushort)4); writer.Write(new byte[] { 0, 171, 255, 128 }); writer.Write((byte)0);
            var bytes = stream.ToArray(); var nbt = NbtData.Read(bytes, Edition.Bedrock);
            Check(BedrockNbt.IsBinaryString(nbt["StorageKey"]!), "binary value lost");
            Check(NbtData.Write((NbtCompound)nbt.Clone(), Edition.Bedrock).SequenceEqual(bytes), "binary NBT bytes changed");
            var valid = Tag("{s:\"房屋😀\",b:255b,n:-5s,i:42,l:9223372036854775807L,f:1.5f,d:2.5d,a:[B;1b,2b],ia:[I;1,-2],list:[{a:1}],empty:[]}");
            var raw = new NbtFile(valid, NbtFlavor.Bedrock).SaveToBuffer(NbtCompression.None);
            Check(NbtData.Write(NbtData.Read(raw, Edition.Bedrock), Edition.Bedrock).SequenceEqual(raw), "valid NBT codec differs");
            var escaped = new NbtCompound("") { new NbtString("s", "\uFDD0HBRAW:bytes:not-binary") };
            var original = new NbtFile(escaped, NbtFlavor.Bedrock).SaveToBuffer(NbtCompression.None);
            Check(NbtData.Write(NbtData.Read(original, Edition.Bedrock), Edition.Bedrock).SequenceEqual(original), "reserved text prefix changed");
        });
        test("Bedrock house export retains water layer, chest contents and unknown NBT", () =>
        {
            Call(new { command = "house-export", world = source, player = "~local_player", selection, name = "测试小屋", output = path });
            var house = HouseStore.Load(path); Check(house.Manifest.Bounds == box, "wrong bounds");
            using var world = WorldSnapshot.Open(source, true); var reader = new BedrockBlocks(world, 0);
            var expected = reader.Get(new(-1, 65, -1)).Entity;
            var actual = NbtData.At(house.Structure, ["structure", "palette", "default", "block_position_data", box.Index(new(-1, 65, -1)).ToString(), "block_entity_data"]);
            Check(NbtData.Equal(expected, actual), "chest or unknown item NBT changed");
            var layers = (NbtList)NbtData.At(house.Structure, ["structure", "block_indices"])!;
            Check(NbtData.Number(((NbtList)layers[1])[box.Index(new(-1, 65, -1))]) >= 0, "secondary layer missing");
            Check(reader.Get(new(-1, 65, -1)).Name == "minecraft:chest", "negative coordinate index wrong");
            Check(reader.Get(new(1, 66, 2)).Name == "minecraft:oak_planks", "axis order wrong");
        });
        test("Around-player selection floors negative coordinates and respects independent heights", () =>
        {
            var output = Path.Combine(root, "around.mchouse");
            Call(new { command = "house-export", world = source, player = "~local_player", selection = new { mode = "around-player", radius = 1, up = 2, down = 3 }, name = "周围", output });
            Check(HouseStore.Load(output).Manifest.Bounds == new BlockBox(new(-2, 62, -2), new(0, 67, 0)), "wrong player bounds");
        });
        test("Bedrock native structure v2 integer-array layers remain intact", () =>
        {
            var house = HouseStore.Load(path); var structure = (NbtCompound)house.Structure.Clone();
            ((NbtInt)structure["format_version"]!).Value = 2;
            var arrays = ((NbtList)NbtData.At(structure, ["structure", "block_indices"])!).Select(l => new NbtIntArray((string?)null, BedrockStructures.LayerIndices(l))).ToArray();
            NbtData.Set(structure, ["structure", "block_indices"], new NbtList("block_indices", arrays));
            var output = Path.Combine(root, "native-v2.mchouse"); HouseStore.Save(house with { Structure = structure }, output);
            Check(NbtData.Equal(HouseStore.Load(output).Structure, structure), "v2 converted or lost");
            _ = HouseService.Describe(HouseStore.Load(output));
        });
        test("House import installs addon and two items without changing chunks or player identity", () =>
        {
            var output = Path.Combine(root, "imported.mcworld");
            var plan = (ImportPlan)Call(new { command = "house-plan-import", package = path, target, player = "~local_player" }); Check(plan.CanApply, string.Join(';', plan.Conflicts));
            Call(new { command = "house-import", package = path, target, player = "~local_player", output });
            using var old = WorldSnapshot.Open(target, true); using var newer = WorldSnapshot.Open(output, true);
            var a = old.ReadPlayer("~local_player"); var b = newer.ReadPlayer("~local_player");
            foreach (var tag in a.Where(t => t.Name != "Inventory")) Check(NbtData.Equal(tag, b[tag.Name!]), "player field changed " + tag.Name);
            var items = ((NbtList)b["Inventory"]!).OfType<NbtCompound>().ToArray();
            Check(items.Count(c => NbtData.Text(c["Name"])?.StartsWith("housebridge:") == true) == 1, "deployment block missing");
            Check(items.Count(c => NbtData.Text(c["Name"]) == "minecraft:stick") == 1, "selector missing");
            foreach (var record in old.Database.Records().Where(r => System.Text.Encoding.UTF8.GetString(r.Key) != "~local_player")) Check(record.Value.SequenceEqual(newer.Database.Get(record.Key)!), "unrelated database record changed");
            Check(File.Exists(Path.Combine(newer.Root, "behavior_packs", "housebridge", "scripts", "main.js")), "script missing");
            var native = Directory.GetFiles(newer.Root, "*.mcstructure", SearchOption.AllDirectories).Single(); Check(NbtData.Equal(NbtData.Read(File.ReadAllBytes(native), Edition.Bedrock), HouseStore.Load(path).Structure), "native structure differs");
        });
        test("Visual saved structure and offline selection use the same house package", () =>
        {
            var output = Path.Combine(root, "visual.mchouse");
            Call(new { command = "house-export-selection", world = source, selection = "housebridge:selection_0_123_456", name = "可视选区", output });
            Check(NbtData.Equal(HouseStore.Load(output).Structure, HouseStore.Load(path).Structure), "visual capture differs");
            var listed = JsonSerializer.SerializeToElement(Call(new { command = "house-selections", world = source }), Json.Options);
            Check(listed.GetProperty("selections")[0].GetProperty("id").GetString() == "housebridge:selection_0_123_456", "selection ID truncated");
        });
        test("Missing chunks, oversized bounds, and split double chest are rejected", () =>
        {
            new BlockBox(new(), new(255, 31, 255)).Validate();
            new BlockBox(new(), new(1, 383, 1)).Validate();
            Reject("selection_too_large", () => new BlockBox(new(), new(255, 32, 255)).Validate());
            Reject("selection_too_large", () => new BlockBox(new(), new(256, 1, 1)).Validate());
            Reject("selection_too_large", () => new BlockBox(new(), new(64, 1, 1)).Validate(Edition.Bedrock));
            using var world = WorldSnapshot.Open(source, true);
            Reject("missing_chunk", () => new BedrockBlocks(world, 0).Get(new(4096, 65, 4096)));
            var cells = new Cells(Edition.Bedrock);
            cells.Values[new(0, 0, 0)] = new(Tag("{name:\"minecraft:chest\",states:{},version:18168865}"), Entity: Tag("{id:\"Chest\",x:0,y:0,z:0,pairx:1,pairz:0,Items:[]}"));
            Reject("split_container", () => BedrockStructures.Capture(cells, new(new(), new()), true));
        });
        test("Full inventories refuse deployment items without publishing output", () =>
        {
            var full = BedrockWorld(Path.Combine(root, "full"), true);
            var plan = (ImportPlan)Call(new { command = "house-plan-import", package = path, target = full, player = "~local_player" }); Check(!plan.CanApply, "full inventory accepted");
            var output = Path.Combine(root, "should-not-exist");
            Reject("house_import_conflict", () => Call(new { command = "house-import", package = path, target = full, player = "~local_player", output })); Check(!Directory.Exists(output), "failed output exists");
        });
        test("Java Anvil extraction retains palette, inventory components and native structure import", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java")); var output = Path.Combine(root, "java.mchouse");
            Call(new { command = "house-export", world = java, player = "local", selection = new { mode = "box", bounds = new BlockBox(new(-16, 64, -16), new(-13, 67, -13)) }, name = "Java 屋", output });
            var house = HouseStore.Load(output); var blocks = (NbtList)house.Structure["blocks"]!;
            var entity = blocks.OfType<NbtCompound>().Single(b => b["nbt"] is not null);
            Check(NbtData.Text(NbtData.At(entity, ["nbt", "Items", "0", "id"])) == "example:tool", "mod item lost");
            Check(NbtData.Number(NbtData.At(entity, ["nbt", "unknown", "big"])) == long.MaxValue, "long truncated");
            var imported = Path.Combine(root, "java-import"); Call(new { command = "house-import", package = output, target = java, player = "local", output = imported });
            Check(File.Exists(Path.Combine(imported, "generated", "housebridge", "structures", "h" + house.Manifest.Id + ".nbt")), "Java native structure not installed");
            // 1.20.1 level.dat now carries the HouseBridge items; the item tests check it changes only in the inventory.
            Check(Hashes(java).Where(p => p.Key != "level.dat").All(p => Hashes(imported)[p.Key] == p.Value), "Java original files changed on import");
        });
        test("house-blocks returns viewer cells, block entities and marks unsaved chunks", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-view")); var hashes = Hashes(java);
            var result = JsonSerializer.SerializeToElement(Call(new { command = "house-blocks", world = java, player = "local", selection = new { mode = "box", bounds = new BlockBox(new(-16, 64, -16), new(1, 66, -15)) } }), Json.Options);
            var size = BlockPos.FromNbt(new NbtList { new NbtInt(result.GetProperty("size").GetProperty("x").GetInt32()), new NbtInt(result.GetProperty("size").GetProperty("y").GetInt32()), new NbtInt(result.GetProperty("size").GetProperty("z").GetInt32()) });
            var palette = result.GetProperty("palette").EnumerateArray().Select(p => p.GetString()).ToArray();
            var cells = Convert.FromBase64String(result.GetProperty("cells").GetString()!);
            Check(cells.Length == size.X * size.Y * size.Z * 2 && palette[0] == "minecraft:air", "cell buffer or palette malformed");
            ushort At(int x, int y, int z) => BinaryPrimitives.ReadUInt16LittleEndian(cells.AsSpan(((x * size.Y + y) * size.Z + z) * 2));
            Check(palette[At(1, 1, 1)] == "minecraft:chest" && At(0, 0, 0) == 0, "chest or air decoded at the wrong cell");
            Check(At(16, 0, 0) == ushort.MaxValue && At(17, 2, 1) == ushort.MaxValue && result.GetProperty("unsavedChunks").GetInt32() == 1, "unsaved chunk not marked");
            var grid = result.GetProperty("biomes");
            var biomes = grid.GetProperty("palette").EnumerateArray().Select(p => p.GetString()).ToArray();
            var biomeCells = grid.GetProperty("cells").GetBytesFromBase64();
            string? BiomeAt(int x) => biomes[BinaryPrimitives.ReadUInt16LittleEndian(biomeCells.AsSpan(((x + 1) * 3 + 1) * 2))];
            Check(grid.GetProperty("origin").GetProperty("x").GetInt32() == -5 && BiomeAt(0) == "minecraft:forest" &&
                BiomeAt(1) == "minecraft:desert" && BiomeAt(4) == "", "negative biome coordinates, packed indices or missing chunk");
            var entity = result.GetProperty("blockEntities").EnumerateArray().Single();
            Check(entity.GetProperty("x").GetInt32() == 1 && entity.GetProperty("items").GetInt32() == 1, "block entity missing");
            var middle = result.GetProperty("center");
            Check(middle.GetProperty("x").GetInt32() == -7 && middle.GetProperty("y").GetInt32() == 65 && middle.GetProperty("z").GetInt32() == -15, "box view centre is not the box middle");
            Check(Hashes(java).All(p => hashes[p.Key] == p.Value), "viewer read changed the world");
            var bedrock = JsonSerializer.SerializeToElement(Call(new { command = "house-blocks", world = source, player = "~local_player", selection }), Json.Options);
            Check(bedrock.GetProperty("biomes").ValueKind == JsonValueKind.Null, "Bedrock should use default biome tint");
            var preview = JsonSerializer.SerializeToElement(Call(new { command = "house-preview", world = source, player = "~local_player", selection }), Json.Options);
            Check(bedrock.GetProperty("blockEntities").GetArrayLength() == preview.GetProperty("blockEntities").GetInt32() && bedrock.GetProperty("palette").GetArrayLength() > 1, "Bedrock viewer data disagrees with house preview");
        });
        // The 1.21.1 jar still resolves generated/<namespace>/structures; only data pack resources moved to the singular structure.
        // The singular folder made /place template report "没有ID为…的模板" in game (2026-10-14).
        test("Java 1.21 native structure stays in the plural generated structures folder", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-1.21.1"), 3955, "1.21.1"); var output = Path.Combine(root, "java-1.21.1.mchouse");
            Call(new { command = "house-export", world = java, player = "local", selection = new { mode = "box", bounds = new BlockBox(new(-16, 64, -16), new(-13, 67, -13)) }, name = "Java 1.21 屋", output });
            var house = HouseStore.Load(output); var imported = Path.Combine(root, "java-1.21.1-import");
            Call(new { command = "house-import", package = output, target = java, player = "local", output = imported });
            Check(File.Exists(Path.Combine(imported, "generated", "housebridge", "structures", "h" + house.Manifest.Id + ".nbt")), "1.21 structure not in generated/housebridge/structures");
            Check(!Directory.Exists(Path.Combine(imported, "generated", "housebridge", "structure")), "1.21 structure written to the singular folder the game does not read");
        });
        var javaBox = new BlockBox(new(-16, 64, -16), new(-13, 67, -13));
        NbtCompound Level(string world) => NbtData.Read(File.ReadAllBytes(Path.Combine(world, "level.dat")), Edition.Java);
        NbtCompound[] Items(string world) => ((NbtList)NbtData.At(Level(world), ["Data", "Player", "Inventory"])!).OfType<NbtCompound>().ToArray();
        string JavaHouse(string world, string file, string name) { var output = Path.Combine(root, file); Call(new { command = "house-export", world, player = "local", selection = new { mode = "box", bounds = javaBox }, name, output }); return output; }
        test("Java mod selection is listed and exports the same blocks as the offline box", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-selection")); var expected = HouseStore.Load(JavaHouse(java, "java-selection-offline.mchouse", "Java 选区")).Structure;
            var id = "housebridge:selection_20261014120000_123456";
            var file = Selection(java, "selection_20261014120000_123456", ModSelection(expected, javaBox.Min, "minecraft:the_nether"));
            Selection(java, "backup_20261014120000_123456", ModSelection(expected, javaBox.Min, "minecraft:the_nether"));
            var hashes = Hashes(java);
            var listed = JsonSerializer.SerializeToElement(Call(new { command = "house-selections", world = java }), Json.Options).GetProperty("selections");
            Check(listed.GetArrayLength() == 1 && listed[0].GetProperty("id").GetString() == id, "selection missing or mod backup listed");
            var entry = listed[0]; int Get(string part, string axis) => entry.GetProperty(part).GetProperty(axis).GetInt32();
            Check(entry.GetProperty("dimension").GetString() == "minecraft:the_nether" && Get("origin", "x") == -16 && Get("origin", "y") == 64 && Get("origin", "z") == -16
                && Get("size", "x") == 4 && Get("size", "y") == 4 && Get("size", "z") == 4 && entry.GetProperty("bytes").GetInt64() == new FileInfo(file).Length, "selection summary wrong");
            var output = Path.Combine(root, "java-selection.mchouse");
            Call(new { command = "house-export-selection", world = java, selection = id, name = "游戏内选区", output });
            var house = HouseStore.Load(output);
            Check(house.Manifest.Dimension == "minecraft:the_nether" && house.Manifest.Bounds == javaBox && house.Manifest.SelectionMode == "visual" && house.Manifest.IncludesAir, "selection manifest wrong");
            Check(house.Structure["HouseBridge"] is null && SameBlocks(house.Structure, expected), "selection blocks differ from the offline export");
            var after = Hashes(java); Check(after.Count == hashes.Count && after.All(p => hashes[p.Key] == p.Value), "selection export changed the world");
        });
        test("Java mod selections without the HouseBridge tag, of another DataVersion, oversized or with unsafe ids are rejected", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-bad-selection")); var template = HouseStore.Load(JavaHouse(java, "java-bad-selection-offline.mchouse", "坏选区")).Structure;
            Selection(java, "selection_untagged", template);
            var other = ModSelection(template, javaBox.Min, "minecraft:overworld"); ((NbtInt)other["DataVersion"]!).Value = 3955; Selection(java, "selection_other_version", other);
            var large = ModSelection(template, javaBox.Min, "minecraft:overworld"); large.Remove("size"); large.Add(new BlockPos(257, 4, 4).ToNbt("size")); Selection(java, "selection_large", large);
            Selection(java, "backup_20261014120000_123456", ModSelection(template, javaBox.Min, "minecraft:overworld"));
            File.WriteAllBytes(Path.Combine(java, "generated", "housebridge", "evil.nbt"), NbtData.Write(ModSelection(template, javaBox.Min, "minecraft:overworld"), Edition.Java, NbtCompression.GZip));
            var output = Path.Combine(root, "java-bad-selection.mchouse");
            void Export(string code, string selection) { Reject(code, () => Call(new { command = "house-export-selection", world = java, selection, name = "坏选区", output })); Check(!File.Exists(output), "rejected selection wrote output"); }
            Export("invalid_selection", "housebridge:selection_untagged"); Export("version_mismatch", "housebridge:selection_other_version"); Export("selection_too_large", "housebridge:selection_large");
            Export("invalid_selection", "housebridge:selection_/../../evil"); Export("invalid_selection", "housebridge:selection_../../level"); Export("invalid_selection", "housebridge:backup_20261014120000_123456");
            Export("invalid_selection", "minecraft:selection_untagged"); Export("selection_not_found", "housebridge:selection_missing");
            var listed = JsonSerializer.SerializeToElement(Call(new { command = "house-selections", world = java }), Json.Options).GetProperty("selections");
            Check(listed.GetArrayLength() == 3 && listed.EnumerateArray().All(s => s.TryGetProperty("error", out var e) && e.GetString()!.Length > 0), "bad selections not listed with their errors");
        });
        test("Java 1.20.1 import gives one selector and one deploy item and leaves every other slot alone", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-items"), inventory: "[{Slot:0b,id:\"minecraft:bread\",Count:5b},{Slot:2b,id:\"example:tool\",Count:1b,tag:{custom:{value:23}}},{Slot:100b,id:\"minecraft:iron_boots\",Count:1b}]");
            var package = JavaHouse(java, "java-items.mchouse", "Java 部署屋"); var house = HouseStore.Load(package);
            var plan = (ImportPlan)Call(new { command = "house-plan-import", package, target = java, player = "local" });
            Check(plan.CanApply && plan.Warnings.Any(w => w.Contains("Forge 1.20.1") && w.Contains("消失")), "Forge mod warning missing");
            var imported = Path.Combine(root, "java-items-import");
            var hint = JsonSerializer.SerializeToElement(Call(new { command = "house-import", package, target = java, player = "local", output = imported }), Json.Options).GetProperty("deployment").GetString()!;
            Check(hint.Contains("「房屋部署」") && hint.Contains("/place template housebridge:h" + house.Manifest.Id), "deployment hint lacks the deploy item or /place");
            var was = Items(java); var now = Items(imported);
            Check(now.Length == was.Length + 2 && was.All(b => now.Any(a => NbtData.Equal(a, b))), "existing inventory changed");
            Check(NbtData.Equal(now.Single(a => NbtData.Text(a["id"]) == "housebridge:selector"), Tag("{Slot:1b,id:\"housebridge:selector\",Count:1b}", null)), "selector NBT differs from the contract");
            Check(NbtData.Equal(now.Single(a => NbtData.Text(a["id"]) == "housebridge:deployer"), Tag("{Slot:3b,id:\"housebridge:deployer\",Count:1b,tag:{HouseBridge:{House:\"housebridge:h" + house.Manifest.Id + "\",Name:\"Java 部署屋\",Size:[I;4,4,4]}}}", null)), "deploy item NBT differs from the contract");
            var oldLevel = Level(java); var newLevel = Level(imported); NbtData.Set(oldLevel, ["Data", "Player", "Inventory"], null); NbtData.Set(newLevel, ["Data", "Player", "Inventory"], null);
            Check(NbtData.Equal(oldLevel, newLevel), "level.dat changed outside the inventory");
            var hashes = Hashes(imported); Check(Hashes(java).Where(p => p.Key != "level.dat").All(p => hashes[p.Key] == p.Value), "other world files changed");
            var again = Path.Combine(root, "java-items-import-2");
            Call(new { command = "house-import", package = JavaHouse(java, "java-items-2.mchouse", "第二间"), target = imported, player = "local", output = again });
            var items = Items(again);
            Check(items.Count(i => NbtData.Text(i["id"]) == "housebridge:selector") == 1 && items.Count(i => NbtData.Text(i["id"]) == "housebridge:deployer") == 2 && items.Length == now.Length + 1, "second import added another selector");
        });
        test("Full Java 1.20.1 inventory still imports the structure with a warning and adds no items", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-items-full"), inventory: "[" + string.Join(',', Enumerable.Range(0, 36).Select(i => "{Slot:" + i + "b,id:\"minecraft:dirt\",Count:64b}")) + "]");
            var package = JavaHouse(java, "java-items-full.mchouse", "满背包"); var house = HouseStore.Load(package);
            var plan = (ImportPlan)Call(new { command = "house-plan-import", package, target = java, player = "local" });
            Check(plan.CanApply && plan.Warnings.Any(w => w.Contains("未放入") && w.Contains("/place")), "full inventory warning missing");
            var imported = Path.Combine(root, "java-items-full-import"); Call(new { command = "house-import", package, target = java, player = "local", output = imported });
            Check(File.Exists(Path.Combine(imported, "generated", "housebridge", "structures", "h" + house.Manifest.Id + ".nbt")), "structure not installed");
            Check(Hashes(java)["level.dat"] == Hashes(imported)["level.dat"], "full inventory was rewritten");
            Reject("house_import_conflict", () => Call(new { command = "house-install-selector", target = java, player = "local", output = Path.Combine(root, "java-items-full-selector") }));
        });
        test("Build a vanilla-only chest fixture for UI to Forge integration", () =>
        {
            var house = HouseStore.Load(Path.Combine(root, "java-items.mchouse"));
            var chest = ((NbtList)house.Structure["blocks"]!).OfType<NbtCompound>().Single(x => x["nbt"] is NbtCompound);
            NbtData.Set(chest, ["nbt", "Items", "0", "id"], new NbtString("minecraft:diamond"));
            var output = Path.Combine(root, "java-vanilla.mchouse");
            HouseStore.Save(house, output);
            Check(NbtData.Equal(house.Structure, HouseStore.Load(output).Structure), "native chest fixture did not round trip");
        });
        test("Character carries Forge house data through edit, preview, collision and repeated import", () =>
        {
            var src = Path.Combine(root, "java-items-import");
            var pack = Path.Combine(root, "capsule.mcplayer");
            var edited = Path.Combine(root, "capsule-edited.mcplayer");
            var dest = JavaWorld(Path.Combine(root, "capsule-target"));
            var result = Path.Combine(root, "capsule-result");
            string Folder(string w) => Path.Combine(w, "generated", "housebridge", "structures");
            var file = Directory.GetFiles(Folder(src), "*.nbt").Single();
            var original = NbtData.Read(File.ReadAllBytes(file), Edition.Java);
            Call(new { command = "export", world = src, player = "local", output = pack });
            Call(new { command = "edit", package = pack, edits = new[] { new EditOperation("set", ["Inventory", "0", "Count"], "2b") }, output = edited });
            var options = new ImportOptions("replace", ["inventory"]);
            var plan = (ImportPlan)Call(new { command = "plan-import", package = edited, target = dest, player = "local", options });
            Check(plan.CanApply && !Directory.Exists(Folder(dest)), "preview wrote structures or refused a valid house");
            Directory.CreateDirectory(Folder(dest));
            var occupied = Path.Combine(Folder(dest), Path.GetFileName(file));
            File.WriteAllText(occupied, "old target");
            Call(new { command = "import", package = edited, target = dest, player = "local", options, output = result });
            var item = Items(result).Single(i => NbtData.Text(i["id"]) == "housebridge:deployer");
            var name = NbtData.Text(NbtData.At(item, ["tag", "HouseBridge", "House"]))!.Split(':')[1];
            var moved = Path.Combine(Folder(result), name + ".nbt");
            Check(File.Exists(moved) && NbtData.Equal(original, NbtData.Read(File.ReadAllBytes(moved), Edition.Java)), "missing or incorrect portable house");
            Check(File.ReadAllText(Path.Combine(Folder(result), Path.GetFileName(file))) == "old target" && Directory.GetFiles(Folder(dest)).Length == 1, "existing file replaced");
            var second = Path.Combine(root, "capsule-second");
            Call(new { command = "import", package = edited, target = result, player = "local", options, output = second });
            Check(Directory.GetFiles(Folder(second)).Length == 2, "same house unnecessarily duplicated");
        });
        test("A retracted Forge capsule keeps the newest revision when merged with a different carried house", () =>
        {
            var src = Path.Combine(root, "java-items-import");
            var updated = Path.Combine(root, "retracted");
            const string key = "capsule_1234567890abcdef1234567890abcdef_2";
            string Folder(string w) => Path.Combine(w, "generated", "housebridge", "structures");
            using (var staging = WorldSnapshot.Open(src, true))
            {
                var player = staging.ReadPlayer("local");
                var item = ((NbtList)player["Inventory"]!).OfType<NbtCompound>().Single(i => NbtData.Text(i["id"]) == "housebridge:deployer");
                NbtData.Set(item, ["tag", "HouseBridge", "House"], new NbtString("housebridge:" + key));
                var file = Directory.GetFiles(Folder(staging.Root), "*.nbt").Single();
                var data = NbtData.Read(File.ReadAllBytes(file), Edition.Java);
                NbtData.Set(data, ["author"], new NbtString("revision2"));
                File.WriteAllBytes(Path.Combine(Folder(staging.Root), key + ".nbt"), NbtData.Write(data, Edition.Java, NbtCompression.GZip));
                staging.WritePlayer("local", player);
                staging.Publish(updated);
            }
            var pack = Path.Combine(root, "retracted.mcplayer");
            var output = Path.Combine(root, "both-houses");
            Call(new { command = "export", world = updated, player = "local", output = pack });
            Call(new { command = "import", package = pack, target = src, player = "local", options = new ImportOptions("merge", ["inventory"]), output });
            var houses = Items(output).Where(i => NbtData.Text(i["id"]) == "housebridge:deployer").Select(i =>
                NbtData.Text(NbtData.At(i, ["tag","HouseBridge","House"]))).Distinct().ToArray();
            Check(houses.Length == 2 && houses.Contains("housebridge:" + key), "merge changed original capsule");
            var merged = NbtData.Read(File.ReadAllBytes(Path.Combine(Folder(output), key + ".nbt")), Edition.Java);
            Check(NbtData.Text(merged["author"]) == "revision2" && Directory.GetFiles(Folder(output)).Length == 2, "wrong revision or extra file");
        });
        test("Merging a retracted capsule twice keeps independent structure files", () =>
        {
            var from = Path.Combine(root, "retracted");
            var copy = Path.Combine(root, "retracted-twice");
            var pack = Path.Combine(root, "retracted.mcplayer");
            Call(new { command = "import", package = pack, target = from, player = "local", output = copy, options = new ImportOptions("merge", ["inventory"]) });
            string[] Keys(string dir) => Items(dir).Where(i => NbtData.Text(i["id"]) == "housebridge:deployer")
                .Select(i => NbtData.Text(NbtData.At(i, ["tag","HouseBridge","House"]))!.Split(':')[1]).ToArray();
            var keys = Keys(copy);
            Check(keys.Length == 2 && keys[0] != keys[1] && Keys(from).Single() == keys[0], "shared disposable capsule file");
            string FileFor(string dir, string key) => Path.Combine(dir, "generated", "housebridge", "structures", key + ".nbt");
            var original = File.ReadAllBytes(FileFor(from, keys[0]));
            Check(keys.All(key => File.ReadAllBytes(FileFor(copy, key)).SequenceEqual(original)), "capsule contents changed");
        });
        test("Missing and expanded capsules never import dangling references or block unrelated sections", () =>
        {
            var src = Path.Combine(root, "java-items-import");
            var dest = JavaWorld(Path.Combine(root, "missing-house-target"));
            using var snapshot = WorldSnapshot.Open(src, readOnly:true);
            var p = snapshot.ReadPlayer("local");
            var item = ((NbtList)p["Inventory"]!).OfType<NbtCompound>().Single(i => NbtData.Text(i["id"]) == "housebridge:deployer");
            var info = (NbtCompound)NbtData.At(item, ["tag", "HouseBridge"])!;
            foreach (var mode in new[] { "orphan", "expanded", "invalid" })
            {
                if (mode == "expanded") info.Add(new NbtCompound("Expanded"));
                if (mode == "invalid") { info.Remove("Expanded"); NbtData.Set(info, ["House"], new NbtString("housebridge:../bad")); }
                var pack = Path.Combine(root, mode + ".mcplayer");
                PackageStore.Save(new PlayerPackage(new(1, snapshot.Info, "local", DateTimeOffset.UtcNow), p), pack);
                var options = new ImportOptions("replace", ["inventory"]);
                var plan = (ImportPlan)Call(new { command = "plan-import", package = pack, target = dest, player = "local", options });
                Check(!plan.CanApply, "invalid capsule accepted " + mode);
                if (mode == "expanded") Check(plan.Conflicts.Any(x => x.Contains("收回")), "no actionable error");
                var output = Path.Combine(root, "bad-" + mode);
                Reject("import_conflict", () => Call(new { command = "import", package = pack, target = dest, player = "local", options, output }));
                Check(!Directory.Exists(output), "partial output escaped");
                plan = (ImportPlan)Call(new { command = "plan-import", package = pack, target = dest, player = "local", options = new ImportOptions("replace", ["equipment"]) });
                Check(plan.CanApply, "inventory affected equipment-only import");
            }
        });
        test("Bedrock player carries structure, catalog and addon without duplicate deployment items", () =>
        {
            var pack = Path.Combine(root, "bedrock-house.mcplayer");
            var output = Path.Combine(root, "bedrock-carried.mcworld");
            Call(new { command = "export", world = Path.Combine(root, "imported.mcworld"), player = "~local_player", output = pack });
            var options = new ImportOptions("replace", ["inventory"]);
            Call(new { command = "import", package = pack, target, player = "~local_player", options, output });
            using var result = WorldSnapshot.Open(output, true);
            var inventory = (NbtList)result.ReadPlayer("~local_player")["Inventory"]!;
            var id = inventory.OfType<NbtCompound>().Select(i => NbtData.Text(i["Name"])).Single(n => n?.StartsWith("housebridge:") == true)!;
            var folder = Path.Combine(result.Root, "behavior_packs", "housebridge");
            Check(File.Exists(Path.Combine(folder, "structures", "housebridge", id.Split(':')[1] + ".mcstructure")), "missing Bedrock structure");
            Check(File.ReadAllText(Path.Combine(folder, "scripts", "catalog.js")).Contains(id), "missing catalog record");
            Check(File.ReadAllText(Path.Combine(result.Root, "world_behavior_packs.json")).Contains(HouseInstaller.PackId), "addon not active");
        });
        test("Bedrock directory snapshots retain HouseBridge data and respect other behavior packs", () =>
        {
            var folder = Path.Combine(root, "bedrock-with-house");
            System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(root, "imported.mcworld"), folder);
            var other = Path.Combine(folder, "behavior_packs", "other");
            Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(other, "manifest.json"), "{}");
            var pack = Path.Combine(root, "folder-house.mcplayer");
            Call(new { command = "export", world = folder, player = "~local_player", output = pack });
            Check(PackageStore.Load(pack).Structures?.Count == 1, "folder lost carried house");
            using var view = WorldSnapshot.Open(folder, readOnly:true);
            Check(!Directory.Exists(Path.Combine(view.Root, "behavior_packs", "other")), "copied unrelated pack");
            Check(File.ReadAllText(Path.Combine(other, "manifest.json")) == "{}", "original pack modified");
        });
        test("Bedrock nested capsule keeps both catalog entries and grants only the outer deployer", () =>
        {
            using var src = WorldSnapshot.Open(Path.Combine(root,"imported.mcworld"), readOnly: true);
            var child = HouseStore.Load(path);
            var nested = "housebridge:h" + child.Manifest.Id;
            var outer = HouseStore.Load(path);
            var chest = ((NbtCompound)NbtData.At(outer.Structure, ["structure","palette","default","block_position_data"])!).OfType<NbtCompound>().Single();
            NbtData.Set(chest, ["block_entity_data","Items","0","Name"], new NbtString(nested));
            NbtData.Set(chest, ["block_entity_data","Items","0","Count"], new NbtByte(1));
            outer = HouseStore.CaptureItems(src, outer with { Manifest = outer.Manifest with { Id = Guid.NewGuid().ToString("N") } });
            var archive = Path.Combine(root,"bedrock-nested.mchouse");
            HouseStore.Save(outer, archive);
            var output = Path.Combine(root,"bedrock-nested.mcworld");
            Call(new { command = "house-import", package = archive, target, player = "~local_player", output });
            using var copy = WorldSnapshot.Open(output, readOnly: true);
            var record = PortableHouses.Capture(copy, "~local_player", []);
            Check(record.Structures?.Count == 2 && NbtData.Equal(record.Structures["h" + child.Manifest.Id], child.Structure), "missing inner Bedrock structure");
            var deployer = ((NbtList)record.Player["Inventory"]!).OfType<NbtCompound>()
                .Select(i => NbtData.Text(i["Name"])).Single(id => id?.StartsWith("housebridge:") == true);
            Check(deployer == "housebridge:h" + outer.Manifest.Id, "wrong or duplicate deployment blocks");
        });
        test("Java 1.20.1 install-selector gives only the selector; 1.21.1 gets no items and refuses the selector", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-selector")); var output = Path.Combine(root, "java-selector-import");
            Call(new { command = "house-install-selector", target = java, player = "local", output });
            Check(Items(output) is [var selector] && NbtData.Equal(selector, Tag("{Slot:0b,id:\"housebridge:selector\",Count:1b}", null)), "1.20.1 selector not given");
            var newer = JavaWorld(Path.Combine(root, "java-1.21.1-items"), 3955, "1.21.1"); var package = JavaHouse(newer, "java-1.21.1-items.mchouse", "1.21 屋");
            var plan = (ImportPlan)Call(new { command = "house-plan-import", package, target = newer, player = "local" }); Check(plan.Warnings.All(w => !w.Contains("Forge 1.20.1")), "1.21.1 told to install the 1.20.1 mod");
            var imported = Path.Combine(root, "java-1.21.1-items-import"); Call(new { command = "house-import", package, target = newer, player = "local", output = imported });
            Check(Hashes(newer)["level.dat"] == Hashes(imported)["level.dat"], "1.21.1 player received items");
            try { Call(new { command = "house-install-selector", target = newer, player = "local", output = Path.Combine(root, "java-1.21.1-selector") }); throw new Exception("1.21.1 selector accepted"); }
            catch (BackendException ex) when (ex.Code == "house_import_conflict") { Check(ex.Message.Contains("Forge 1.20.1"), "refusal does not say the mod is Forge 1.20.1 only"); }
        });
        test("Java export carries in-box entities as vanilla template entities and leaves unnamed hostile mobs unless asked", () =>
        {
            var mobs = Mobs(); var java = JavaWorld(Path.Combine(root, "java-entities"), entities: mobs);
            var map = new NbtCompound("") { new NbtInt("DataVersion", 3465), new NbtCompound("data") { new NbtByteArray("colors", new byte[16384]) } };
            Directory.CreateDirectory(Path.Combine(java, "data"));
            File.WriteAllBytes(Path.Combine(java, "data", "map_3.dat"), NbtData.Write(map, Edition.Java, NbtCompression.GZip));
            var hashes = Hashes(java);
            string Bytes(NbtTag tag) { var copy = (NbtCompound)tag.Clone(); copy.Name = ""; return Convert.ToHexString(NbtData.Write(copy, Edition.Java)); }
            var package = JavaHouse(java, "java-entities.mchouse", "带实体的屋"); var house = HouseStore.Load(package);
            var entities = ((NbtList)house.Structure["entities"]!).OfType<NbtCompound>().ToArray();
            Check(entities.Length == 7 && entities.Select(e => Bytes(e["nbt"]!)).Order().SequenceEqual(new[] { 0, 1, 2, 3, 4, 6, 7 }.Select(i => Bytes(mobs[i])).Order()), "wrong entities kept or entity NBT changed");
            foreach (var e in entities)
            {
                var at = ((NbtList)NbtData.At(e, ["nbt", "Pos"])!).Select(t => ((NbtDouble)t).Value).ToArray(); var relative = ((NbtList)e["pos"]!).Select(t => ((NbtDouble)t).Value).ToArray();
                Check(e["pos"] is NbtList { ListType: NbtTagType.Double } && relative.SequenceEqual([at[0] - javaBox.Min.X, at[1] - javaBox.Min.Y, at[2] - javaBox.Min.Z]), "relative pos wrong");
                var id = NbtData.Text(NbtData.At(e, ["nbt", "id"]));
                // Vanilla records a painting by its hanging block, every other entity by the block its position falls in.
                var block = id == "minecraft:painting" ? new BlockPos(1, 1, 0) : new BlockPos((int)Math.Floor(relative[0]), (int)Math.Floor(relative[1]), (int)Math.Floor(relative[2]));
                Check(e["blockPos"] is NbtList { ListType: NbtTagType.Int } && BlockPos.FromNbt(e["blockPos"]) == block, "blockPos wrong for " + id);
            }
            var warnings = house.Manifest.Warnings;
            Check(warnings.Any(w => w.Contains("跳过 1 个")) && warnings.Any(w => w.Contains("1 个模组实体")) && !warnings.Any(w => w.Contains("没有实体存档") || w.Contains("不复制生物")), "entity warnings wrong: " + string.Join(" | ", warnings));
            var all = Path.Combine(root, "java-entities-hostile.mchouse");
            Call(new { command = "house-export", world = java, player = "local", selection = new { mode = "box", bounds = javaBox }, name = "带敌对生物", includeHostile = true, output = all });
            var hostile = HouseStore.Load(all); var kept = ((NbtList)hostile.Structure["entities"]!).OfType<NbtCompound>().ToArray();
            Check(kept.Length == 8 && kept.Count(e => NbtData.Text(NbtData.At(e, ["nbt", "id"])) == "minecraft:zombie") == 2 && !hostile.Manifest.Warnings.Any(w => w.Contains("敌对生物")), "includeHostile did not keep both zombies");
            var preview = JsonSerializer.SerializeToElement(Call(new { command = "house-preview", world = java, player = "local", selection = new { mode = "box", bounds = javaBox } }), Json.Options);
            Check(preview.GetProperty("entities").GetInt32() == 7 && preview.GetProperty("entityCounts").GetProperty("minecraft:zombie").GetInt32() == 1, "preview entity counts wrong");
            var shown = JsonSerializer.SerializeToElement(Call(new { command = "house-show", package }), Json.Options);
            Check(shown.GetProperty("entityCounts").GetProperty("minecraft:armor_stand").GetInt32() == 1 && shown.GetProperty("dependencies").EnumerateArray().Any(d => d.GetString() == "example"), "house-show entity counts or mod dependency wrong");
            var imported = Path.Combine(root, "java-entities-import"); Call(new { command = "house-import", package, target = java, player = "local", output = imported });
            var frame = entities.Single(e => NbtData.Text(NbtData.At(e, ["nbt", "id"])) == "minecraft:item_frame");
            NbtData.Set(frame, ["nbt", "Item", "tag", "map"], new NbtInt(4));
            Check(NbtData.Equal(NbtData.Read(File.ReadAllBytes(Path.Combine(imported, "generated", "housebridge", "structures", "h" + house.Manifest.Id + ".nbt")), Edition.Java), house.Structure), "installed structure lost entities");
            Check(NbtData.Equal(NbtData.Read(File.ReadAllBytes(Path.Combine(imported, "data", "map_4.dat")), Edition.Java), map), "item frame map lost");
            var after = Hashes(java); Check(after.Count == hashes.Count && after.All(p => hashes[p.Key] == p.Value), "entity export changed the world");
        });
        test("Java export without saved entity data warns per chunk and invents no entities", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-no-entities")); Directory.CreateDirectory(Path.Combine(java, "entities")); File.WriteAllBytes(Path.Combine(java, "entities", "r.-1.-1.mca"), []);
            var house = HouseStore.Load(JavaHouse(java, "java-no-entities.mchouse", "无实体"));
            Check(((NbtList)house.Structure["entities"]!).Count == 0 && house.Manifest.Warnings.Any(w => w.Contains("1 个区块没有实体存档")), "missing entity chunk not reported");
        });
        test("Java mod selection with entities exports and keeps them", () =>
        {
            var java = JavaWorld(Path.Combine(root, "java-selection-entities")); var template = (NbtCompound)HouseStore.Load(JavaHouse(java, "java-selection-entities-offline.mchouse", "选区实体")).Structure.Clone();
            // Vanilla saves a rider inside its mount's Passengers and also lists it on its own with empty nbt.
            template.Remove("entities"); template.Add(new NbtList("entities", new NbtTag[] {
                Tag("{pos:[0.5d,0.0d,0.5d],blockPos:[0,0,0],nbt:{id:\"minecraft:cow\",Pos:[-15.5d,64.0d,-15.5d],Passengers:[{id:\"minecraft:chicken\",Pos:[-15.5d,65.3d,-15.5d]}]}}", null),
                Tag("{pos:[0.5d,1.3d,0.5d],blockPos:[0,1,0],nbt:{}}", null) }));
            Selection(java, "selection_entities", ModSelection(template, javaBox.Min, "minecraft:overworld"));
            var output = Path.Combine(root, "java-selection-entities.mchouse");
            Call(new { command = "house-export-selection", world = java, selection = "housebridge:selection_entities", name = "带实体选区", output });
            var house = HouseStore.Load(output); Check(NbtData.Equal(house.Structure["entities"], template["entities"]), "selection entities lost or changed");
            var shown = JsonSerializer.SerializeToElement(HouseService.Describe(house), Json.Options);
            Check(shown.GetProperty("entities").GetInt32() == 2 && shown.GetProperty("entityCounts").GetProperty("minecraft:chicken").GetInt32() == 1, "rider not counted, or its empty record counted");
        });
        test("Heuristic suggests main house, excludes remote stray block, and exposes uncertainty", () =>
        {
            var cells = new Cells(Edition.Bedrock);
            for (var x = 0; x < 8; x++) for (var y = 0; y < 8; y++) for (var z = 0; z < 8; z++)
                if (x == 0 || x == 7 || y == 0 || y == 7 || z == 0 || z == 7) cells.Values[new(x, y, z)] = new(Tag("{name:\"minecraft:oak_planks\",states:{},version:18168865}"));
            cells.Values[new(24, 2, 2)] = new(Tag("{name:\"minecraft:oak_planks\",states:{},version:18168865}"));
            var result = JsonSerializer.SerializeToElement(HouseHeuristic.Suggest(cells, new(new(-4, -4, -4), new(27, 15, 15)), new(3, 2, 3), new()), Json.Options);
            Check(result.GetProperty("found").GetBoolean() && !result.GetProperty("ownershipVerified").GetBoolean(), "uncertainty lost");
            Check(result.GetProperty("bounds").GetProperty("max").GetProperty("x").GetInt32() < 24, "stray block included");
        });
        test("Original source and target saves remain byte-identical across house operations", () =>
        {
            Check(before.All(p => Hashes(source)[p.Key] == p.Value), "source modified"); Check(targetBefore.All(p => Hashes(target)[p.Key] == p.Value), "target modified");
        });
        GroundedHouses(test, root);
    }
    private sealed class Cells(Edition edition) : IBlockReader
    {
        public Dictionary<BlockPos, BlockCell> Values = [];
        public BlockCell Get(BlockPos p) => Values.GetValueOrDefault(p) ?? new(edition == Edition.Bedrock ? Tag("{name:\"minecraft:air\",states:{},version:18168865}") : Tag("{Name:\"minecraft:air\"}"));
    }
    private static string BedrockWorld(string root, bool full = false)
    {
        Directory.CreateDirectory(Path.Combine(root, "db")); var level = NbtData.Write(Tag("{LevelName:\"房屋测试\",lastOpenedWithVersion:[1,26,45,1,0],StorageVersion:10}"), Edition.Bedrock);
        var header = new byte[8]; BinaryPrimitives.WriteInt32LittleEndian(header, 10); BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), level.Length);
        File.WriteAllBytes(Path.Combine(root, "level.dat"), header.Concat(level).ToArray());
        using (var db = new BedrockDb(Path.Combine(root, "db"), true))
        {
            var player = Tag("{Pos:[-0.2f,65.9f,-0.1f],DimensionId:0,UniqueID:123456789L,UnknownMod:{a:42L},Inventory:[]}");
            var inv = (NbtList)player["Inventory"]!; inv.ListType = NbtTagType.Compound;
            for (var i = 0; i < 36; i++) inv.Add(Tag($"{{Name:\"{(full || i == 0 ? "minecraft:diamond" : "")}\",Count:{(full || i == 0 ? 5 : 0)}b,Slot:{i}b}}", null));
            db.Put("~local_player", NbtData.Write(player, Edition.Bedrock));
            for (var x = -1; x <= 0; x++) for (var z = -1; z <= 0; z++)
            {
                db.Put(BedrockBlocks.Key(x, z, 0, 44), [42]);
                using var buffer = new MemoryStream(); using var writer = new BinaryWriter(buffer);
                writer.Write((byte)9); writer.Write((byte)2); writer.Write((sbyte)4);
                for (var layer = 0; layer < 2; layer++)
                {
                    var bits = layer == 0 ? 3 : 0; writer.Write((byte)(bits << 1));
                    if (bits != 0)
                    {
                        var words = new uint[(4096 + 9) / 10];
                        for (var i = 0; i < 4096; i++)
                        {
                            var p = new BlockPos(x * 16 + i / 256, 64 + i % 16, z * 16 + i / 16 % 16);
                            uint id = p == new BlockPos(-1, 65, -1) ? 2u : p == new BlockPos(1, 66, 2) ? 1u : 0;
                            words[i / 10] |= id << (i % 10 * 3);
                        }
                        foreach (var word in words) writer.Write(word); writer.Write(3);
                    }
                    foreach (var name in layer == 0 ? new[] { "air", "oak_planks", "chest" } : new[] { "water" }) writer.Write(NbtData.Write(Tag($"{{name:\"minecraft:{name}\",states:{{}},version:18168865}}"), Edition.Bedrock));
                }
                db.Put(BedrockBlocks.Key(x, z, 0, 47, 4), buffer.ToArray());
            }
            db.Put(BedrockBlocks.Key(-1, -1, 0, 49), NbtData.Write(Tag("{id:\"Chest\",x:-1,y:65,z:-1,Items:[{Name:\"example:tool\",Count:3b,Slot:0b,tag:{unknown:9223372036854775807L,custom:[B;1b,2b]}}],unknown:{text:\"房屋😀\"}}"), Edition.Bedrock));
        }
        using (var snapshot = WorldSnapshot.Open(root, true))
        {
            var native = BedrockStructures.Capture(new BedrockBlocks(snapshot, 0), new(new(-2, 64, -2), new(2, 67, 2)), true);
            // Fixture represents the exact native saved-structure record created by the game API.
            using var db = new BedrockDb(Path.Combine(root, "db")); db.Put("structuretemplate_housebridge:selection_0_123_456", NbtData.Write(native, Edition.Bedrock));
        }
        return root;
    }
    // The HouseBridge Forge mod's save: a vanilla template in the game's own palette and block order plus HouseBridge:{Dimension, Origin, Player, SavedAt}.
    private static NbtCompound ModSelection(NbtCompound template, BlockPos origin, string dimension)
    {
        var root = (NbtCompound)template.Clone(); var count = ((NbtList)root["palette"]!).Count; var random = new Random(7);
        var palette = ((NbtList)root["palette"]!).Select(t => (NbtTag)t.Clone()).Reverse().ToArray();
        var blocks = ((NbtList)root["blocks"]!).Select(t => (NbtCompound)t.Clone()).OrderBy(_ => random.Next()).ToArray();
        foreach (var block in blocks) ((NbtInt)block["state"]!).Value = count - 1 - ((NbtInt)block["state"]!).Value;
        root.Remove("palette"); root.Remove("blocks"); root.Add(new NbtList("palette", palette)); root.Add(new NbtList("blocks", blocks));
        root.Add(new NbtCompound("HouseBridge") { new NbtString("Dimension", dimension), new NbtIntArray("Origin", [origin.X, origin.Y, origin.Z]), new NbtString("Player", "00000001-0000-0002-0000-000300000004"), new NbtLong("SavedAt", 1792000000000) });
        return root;
    }
    private static string Selection(string world, string name, NbtCompound structure)
    {
        var folder = Path.Combine(world, "generated", "housebridge", "structures"); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name + ".nbt"); File.WriteAllBytes(path, NbtData.Write(structure, Edition.Java, NbtCompression.GZip)); return path;
    }
    // Same cells whatever the palette and block order: position → block state and block-entity NBT.
    private static bool SameBlocks(NbtCompound a, NbtCompound b)
    {
        Dictionary<BlockPos, (NbtTag State, NbtTag? Nbt)> Map(NbtCompound s) => ((NbtList)s["blocks"]!).OfType<NbtCompound>().ToDictionary(c => BlockPos.FromNbt(c["pos"]), c => (((NbtList)s["palette"]!)[(int)NbtData.Number(c["state"])!.Value], c["nbt"]));
        var x = Map(a); var y = Map(b);
        return NbtData.Equal(a["size"], b["size"]) && NbtData.Equal(a["DataVersion"], b["DataVersion"]) && x.Count == y.Count && x.All(p => y.TryGetValue(p.Key, out var o) && NbtData.Equal(p.Value.State, o.State) && NbtData.Equal(p.Value.Nbt, o.Nbt));
    }
    // Entity chunk -1,-1 around javaBox (-16..-13): inside, on the open far edge (pig), outside (second cow), hostile with and without a name, and a mod entity.
    private static NbtCompound[] Mobs()
    {
        var named = Tag("{id:\"minecraft:zombie\",Pos:[-14.3d,64.0d,-13.1d],Health:20.0f,UUID:[I;1,2,3,11]}", null); named.Add(new NbtString("CustomName", "{\"text\":\"老王\"}"));
        return [
            Tag("{id:\"minecraft:armor_stand\",Pos:[-16.0d,64.0d,-16.0d],Rotation:[90.0f,0.0f],UUID:[I;1,2,3,5],ArmorItems:[{},{},{},{id:\"minecraft:diamond_helmet\",Count:1b,tag:{Damage:0}}],HandItems:[{id:\"example:tool\",Count:1b,tag:{custom:{value:7}}},{}],unknown:{big:9223372036854775807L}}", null),
            Tag("{id:\"minecraft:item_frame\",Pos:[-14.5d,64.5d,-15.96875d],TileX:-15,TileY:64,TileZ:-16,Facing:3b,Item:{id:\"minecraft:filled_map\",Count:1b,tag:{map:3}},UUID:[I;1,2,3,6]}", null),
            Tag("{id:\"minecraft:painting\",Pos:[-14.0d,66.0d,-15.96875d],TileX:-15,TileY:65,TileZ:-16,facing:3b,variant:\"minecraft:pool\",UUID:[I;1,2,3,7]}", null),
            Tag("{id:\"minecraft:cow\",Pos:[-13.5d,64.0d,-13.5d],Health:10.0f,UUID:[I;1,2,3,8]}", null),
            Tag("{id:\"minecraft:item\",Pos:[-13.9d,64.2d,-15.1d],Item:{id:\"minecraft:apple\",Count:3b},Age:100s,UUID:[I;1,2,3,9]}", null),
            Tag("{id:\"minecraft:zombie\",Pos:[-15.2d,64.0d,-15.7d],Health:20.0f,UUID:[I;1,2,3,10]}", null),
            named,
            Tag("{id:\"example:robot\",Pos:[-15.5d,66.0d,-14.5d],UUID:[I;1,2,3,12]}", null),
            Tag("{id:\"minecraft:pig\",Pos:[-12.0d,64.5d,-14.0d],UUID:[I;1,2,3,13]}", null),
            Tag("{id:\"minecraft:cow\",Pos:[-10.5d,64.0d,-10.5d],UUID:[I;1,2,3,14]}", null)];
    }
    private static void Region(string path, NbtCompound chunk)
    {
        var payload = NbtData.Write(chunk, Edition.Java, NbtCompression.ZLib); var sectors = (payload.Length + 5 + 4095) / 4096; var region = new byte[(2 + sectors) * 4096];
        var slot = (31 + 31 * 32) * 4; region[slot + 2] = 2; region[slot + 3] = (byte)sectors;
        BinaryPrimitives.WriteInt32BigEndian(region.AsSpan(8192), payload.Length + 1); region[8196] = 2; payload.CopyTo(region, 8197);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, region);
    }
    private static string JavaWorld(string root, int dataVersion = 3465, string version = "1.20.1", string inventory = "[]", NbtCompound[]? entities = null)
    {
        if (entities is not null) Region(Path.Combine(root, "entities", "r.-1.-1.mca"), new NbtCompound("") { new NbtInt("DataVersion", dataVersion), new NbtIntArray("Position", [-1, -1]), new NbtList("Entities", entities.Select(e => (NbtTag)e.Clone())) });
        Directory.CreateDirectory(Path.Combine(root, "region"));
        File.WriteAllBytes(Path.Combine(root, "level.dat"), NbtData.Write(Tag("{Data:{LevelName:\"Java房屋测试\",DataVersion:" + dataVersion + ",Version:{Name:\"" + version + "\"},Player:{Pos:[-15.0d,65.0d,-15.0d],Dimension:\"minecraft:overworld\",UUID:[I;1,2,3,4],Inventory:" + inventory + "}}}"), Edition.Java, NbtCompression.GZip));
        var chunk = Tag("{DataVersion:" + dataVersion + ",xPos:-1,zPos:-1,Status:\"minecraft:full\",sections:[{Y:4b,block_states:{palette:[{Name:\"minecraft:air\"},{Name:\"minecraft:chest\",Properties:{facing:\"north\",type:\"single\",waterlogged:\"false\"}}]}}],block_entities:[{id:\"minecraft:chest\",x:-15,y:65,z:-15,Items:[{id:\"example:tool\",Count:2b,Slot:0b,tag:{custom:{value:23}}}],unknown:{big:9223372036854775807L}}]}");
        var data = new long[256]; var index = 1 * 256 + 1 * 16 + 1; data[index / 16] |= 1L << (index % 16 * 4);
        ((NbtCompound)NbtData.At(chunk, ["sections", "0", "block_states"])!).Add(new NbtLongArray("data", data));
        ((NbtCompound)NbtData.At(chunk, ["sections", "0"])!).Add(new NbtCompound("biomes")
        {
            new NbtList("palette", new NbtTag[] { new NbtString("minecraft:plains"), new NbtString("minecraft:forest"), new NbtString("minecraft:desert") }),
            new NbtLongArray("data", [9L, 0L]) // first two 4³ cells use indices 1 and 2
        });
        Region(Path.Combine(root, "region", "r.-1.-1.mca"), chunk); return root;
    }
}
