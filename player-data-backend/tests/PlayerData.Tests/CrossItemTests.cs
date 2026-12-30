using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class CrossItemTests
{
    internal static void Run(Action<string, Action> test, string run, string javaTarget, string bedrockTarget)
    {
        const string local = "~local_player";
        var folder = Path.Combine(run, "cross-items");
        using var service = new BackendService(folder);
        JsonElement Call(object request) =>
            JsonSerializer.SerializeToElement(service.Execute(JsonSerializer.SerializeToElement(request, Json.Options)), Json.Options);
        static void Check(bool ok, string failure) { if (!ok) throw new Exception(failure); }
        void Reject(string code, object request)
        {
            try { Call(request); } catch (BackendException e) when (e.Code == code) { return; }
            throw new Exception("Expected " + code);
        }
        static NbtCompound Read(string path, string player)
        {
            using var view = WorldSnapshot.Open(path, readOnly: true);
            return view.ReadPlayer(player);
        }
        static NbtCompound JavaSlot(NbtCompound player, int number) => ((NbtList)player["Inventory"]!)
            .OfType<NbtCompound>().Single(x => NbtData.Number(x["Slot"]) == number);
        var java = JavaVersionCatalog.Blank("源", "1.21.1").Manifest.Source;
        var bedrock = new WorldInfo("目标", Edition.Bedrock, "1.21.120.0.0", null);
        var all = new ImportOptions("replace", ["inventory", "equipment", "enderChest"], BackupTarget: true);
        test("跨平台保存副本再迁回 Java，保留所选快捷栏、护甲、副手、末影箱、附魔和容器内物品", () =>
        {
            var source = JavaVersionCatalog.Blank("远行", "1.21.1");
            NbtData.Set(source.Player, ["SelectedItemSlot"], new NbtInt(3));
            NbtData.Set(source.Player, ["Inventory"], NbtTag.ParseSnbt("""
                [{Slot:3b,id:"minecraft:diamond_sword",count:1,components:{"minecraft:damage":73,"minecraft:enchantments":{levels:{"minecraft:sharpness":4}}}},
                 {Slot:9b,id:"minecraft:map",count:2},{Slot:35b,id:"minecraft:oak_door",count:5},
                 {Slot:100b,id:"minecraft:iron_boots",count:1},{Slot:101b,id:"minecraft:iron_leggings",count:1},
                 {Slot:102b,id:"minecraft:elytra",count:1},{Slot:103b,id:"minecraft:iron_helmet",count:1},
                 {Slot:150b,id:"minecraft:shield",count:1}]
                """));
            NbtData.Set(source.Player, ["EnderItems"], NbtTag.ParseSnbt("""
                [{Slot:26b,id:"minecraft:shulker_box",count:1,components:{"minecraft:container":[
                  {slot:6,item:{id:"minecraft:splash_potion",count:1,components:{"minecraft:potion_contents":{potion:"minecraft:healing"}}}},
                  {slot:11,item:{id:"minecraft:map",count:3}}]}}]
                """));
            var file = Path.Combine(run, "traveller.mcplayer");
            PackageStore.Save(source, file);
            var original = File.ReadAllBytes(file);
            var oldBe = Read(bedrockTarget, local);
            var oldJava = Read(javaTarget, "local");
            var output = Path.Combine(run, "traveller.mcworld");
            var preview = Call(new { command = "plan-import", package = file, target = bedrockTarget, player = local, options = all });
            Check(preview.GetProperty("canApply").GetBoolean() && preview.ToString().Contains("minecraft:empty_map"), preview.ToString());
            var applied = Call(new { command = "import", package = file, target = bedrockTarget, player = local, options = all, output });
            var saved = PackageStore.Load(applied.GetProperty("backup").GetString()!);
            Check(NbtData.Equal(saved.Player, oldBe), "backup must hold the original target player");
            var be = Read(output, local);
            Check(NbtData.Number(be["SelectedInventorySlot"]) == 3 && NbtData.Number(NbtData.At(be, ["Mainhand", "0", "tag", "Damage"])) == 73, "selected stack");
            Check(NbtData.Number(NbtData.At(be, ["Inventory", "3", "tag", "ench", "0", "id"])) == 9, "sharpness");
            Check(NbtData.Text(NbtData.At(be, ["Armor", "0", "Name"])) == "minecraft:iron_helmet" &&
                NbtData.Text(NbtData.At(be, ["Armor", "3", "Name"])) == "minecraft:iron_boots" &&
                NbtData.Text(NbtData.At(be, ["Offhand", "0", "Name"])) == "minecraft:shield", "armor order");
            Check(NbtData.Number(NbtData.At(be, ["EnderChestInventory", "26", "tag", "Items", "0", "Damage"])) == 21, "nested potion");
            Check(NbtData.Equal(be["UniqueID"], oldBe["UniqueID"]) && NbtData.Equal(be["Pos"], oldBe["Pos"]), "Bedrock identity");
            Call(new { command = "role-open", world = output, player = local });
            var back = Path.Combine(run, "traveller-java");
            Call(new { command = "role-import", target = javaTarget, player = "local", options = all, output = back });
            var restored = Read(back, "local");
            foreach (var key in new[] { "UUID", "Pos", "Health", "XpTotal", "UnknownMod" })
                Check(NbtData.Equal(restored[key], oldJava[key]), "overwrote " + key);
            foreach (var slot in new[] {3,9,35,100,101,102,103,150})
                Check(NbtData.Text(JavaSlot(restored, slot)["id"]) == NbtData.Text(JavaSlot(source.Player, slot)["id"]), "wrong Java slot " + slot);
            Check(NbtData.Number(NbtData.At(JavaSlot(restored, 3), ["tag","Enchantments","0","lvl"])) == 4 &&
                NbtData.Number(NbtData.At(JavaSlot(restored, 3), ["tag","Damage"])) == 73, "lost enchantment or damage");
            Check(NbtData.Text(NbtData.At(restored, ["EnderItems","0","tag","BlockEntityTag","Items","0","tag","Potion"])) == "minecraft:healing" &&
                NbtData.Number(NbtData.At(restored, ["EnderItems","0","tag","BlockEntityTag","Items","1","Count"])) == 3, "lost shulker contents");
            Check(File.ReadAllBytes(file).SequenceEqual(original) && NbtData.Equal(oldJava, Read(javaTarget, "local")) &&
                NbtData.Equal(oldBe, Read(bedrockTarget, local)), "source package or original worlds changed");
            Call(new { command = "role-close" });
        });
        test("仓库跨版取回、换位失败、草稿退回和分组提交保持原始物品", () =>
        {
            Call(new { command = "role-new", version = "1.12.2", name = "老存档" });
            Call(new { command = "role-edit", op = "add", resourceId = "minecraft:map", count = 2, slot = 8 });
            Call(new { command = "vault-store", path = new[] { "Inventory", "0" } });
            var entry = Call(new { command = "library-list" }).GetProperty("vault")[0];
            var name = entry.GetProperty("name").GetString();
            var file = entry.GetProperty("path").GetString()!;
            var original = File.ReadAllBytes(file);
            Call(new { command = "role-new", edition = "bedrock", version = "1.26.70.0.0", name = "新存档" });
            var offered = Call(new { command = "library-list", scope = "vault" }).GetProperty("vault")[0];
            Check(offered.GetProperty("conversion").GetProperty("id").GetString() == "minecraft:empty_map", "wrong vault preview");
            Call(new { command = "role-edit", op = "add", resourceId = "minecraft:iron_helmet", count = 1, container = "Armor", slot = 0 });
            var before = Call(new { command = "role-show" });
            Reject("invalid_slot", new { command = "vault-swap", name, container = "Armor", slot = 0 });
            Check(JsonElement.DeepEquals(before, Call(new { command = "role-show" })) && original.SequenceEqual(File.ReadAllBytes(file)), "failed swap");
            var take = new { command = "vault-take", name, container = "EnderChestInventory", slot = 21 };
            Call(take);
            Check(!File.Exists(file), "vault entry still available");
            Call(new { command = "role-import", target = javaTarget, player = "local",
                options = new ImportOptions("replace", ["equipment"]), output = Path.Combine(run, "cross-equipment") });
            Call(new { command = "role-close" });
            Check(original.SequenceEqual(File.ReadAllBytes(file)), "uncommitted converted stack did not return");
            Call(new { command = "role-new", edition = "bedrock", version = "1.20.80.0.0", name = "基岩" });
            Call(take);
            var copy = Path.Combine(run, "cross-chest");
            Call(new { command = "role-import", target = javaTarget, player = "local", options = new ImportOptions("replace", ["enderChest"]), output = copy });
            Call(new { command = "role-close" });
            Check(!File.Exists(file) && !File.Exists(file + ".pending"), "committed withdrawal restored");
            var chest = Read(copy, "local");
            Check(NbtData.Text(NbtData.At(chest, ["EnderItems","0","id"])) == "minecraft:map" &&
                NbtData.Number(NbtData.At(chest, ["EnderItems","0","Count"])) == 2, "map conversion failed");
        });
        test("转换只处理勾选分组，不能转换的嵌套引用禁止写入", () =>
        {
            var role = JavaVersionCatalog.Blank("箱子", "1.21.1");
            NbtData.Set(role.Player, ["EnderItems"], NbtTag.ParseSnbt("""
                [{Slot:0b,id:"minecraft:shulker_box",count:1,components:{"minecraft:container":[
                  {slot:1,item:{id:"minecraft:filled_map",count:1,components:{"minecraft:map_id":999}}}]}},
                 {Slot:26b,id:"minecraft:spectral_arrow",count:1}]
                """));
            var dest = Read(bedrockTarget, local);
            Check(Migration.Prepare(role, bedrock, dest, new ImportOptions("replace", ["inventory"])).Plan.CanApply, "irrelevant group blocked");
            var bad = Migration.Prepare(role, bedrock, dest, all);
            Check(!bad.Plan.CanApply && bad.Plan.Conflicts.Any(x => x.Contains("末影箱") && x.Contains("地图")) &&
                bad.Plan.Conflicts.Any(x => x.Contains("27") && x.Contains("spectral_arrow")) &&
                NbtData.Equal(bad.Player, dest), "silently lost nested map");
            var file = Path.Combine(run, "cross-bad.mcplayer");
            PackageStore.Save(role, file);
            var output = Path.Combine(run, "must-not-exist.mcworld");
            Reject("import_conflict", new { command = "import", package = file, target = bedrockTarget, player = local, options = all, output });
            Check(!File.Exists(output), "published partial world");
        });
        test("药箭、方块默认状态和基岩版不同版本转换", () =>
        {
            var arrow = (NbtCompound)NbtTag.ParseSnbt("""{Name:"minecraft:arrow",Count:5b,Damage:22s}""");
            var tipped = VanillaItems.ConvertStack(bedrock, java, arrow);
            Check(tipped["id"]!.StringValue == "minecraft:tipped_arrow" &&
                NbtData.Text(NbtData.At(tipped, ["components","minecraft:potion_contents","potion"])) == "minecraft:healing", "arrow type");
            var back = VanillaItems.ConvertStack(java, bedrock, tipped);
            Check(back["Name"]!.StringValue == "minecraft:arrow" && back["Damage"]!.ShortValue == 22, "arrow data value");
            var log = (NbtCompound)NbtTag.ParseSnbt("""{Name:"minecraft:oak_log",Count:6b,Damage:0s,Block:{name:"minecraft:oak_log",states:{pillar_axis:"y"}}}""");
            Check(VanillaItems.ConvertStack(bedrock, java, log)["id"]!.StringValue == "minecraft:oak_log", "default state");
            var old = bedrock with { Version = "1.20.0.0.0" };
            var stone = (NbtCompound)NbtTag.ParseSnbt("""{Name:"minecraft:stone",Count:3b,Damage:1s}""");
            Check(VanillaItems.ConvertStack(old, bedrock, stone)["Name"]!.StringValue == "minecraft:granite", "old stone variant");
            NbtData.Set(log, ["Block", "states", "pillar_axis"], new NbtString("x"));
            try { VanillaItems.ConvertStack(bedrock, java, log); }
            catch (BackendException e) when (e.Code == "item_format") { return; }
            throw new Exception("non-default block state was lost");
        });
    }
}
