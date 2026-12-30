using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class VanillaRuleTests
{
    public static void Run(Action<string, Action> test, string run)
    {
        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        static void Reject(string code, Action action)
        {
            try { action(); } catch (BackendException e) when (e.Code == code) { return; }
            throw new Exception("Expected " + code);
        }
        static WorldInfo World(string version)
        {
            var option = JavaVersionCatalog.Resolve(version);
            return new WorldInfo("rule test", Edition.Java, version, option.DataVersion);
        }
        static PlayerPackage Role(string version, string id, int count, short damage = 0)
        {
            var role = JavaVersionCatalog.Blank("rules", version);
            var item = new NbtCompound { new NbtString("id", "minecraft:" + id), new NbtByte("Slot", 0) };
            item.Add(version == "1.21.1" ? new NbtInt("count", count) : new NbtByte("Count", (byte)count));
            if (version == "1.12.2") item.Add(new NbtShort("Damage", damage));
            ((NbtList)role.Player["Inventory"]!).Add(item);
            return role;
        }
        static NbtCompound ConvertItem(PlayerPackage role, string version) =>
            (NbtCompound)((NbtList)JavaVersionCatalog.Convert(role, version, out _).Player["Inventory"]!)[0];
        test("Vanilla picker uses exact item registry membership for all five versions", () =>
        {
            var catalog = JsonSerializer.SerializeToElement(JavaVersionCatalog.Describe(), Json.Options);
            var displayed = catalog.GetProperty("items").EnumerateArray().ToArray();
            foreach (var option in JavaVersionCatalog.Options)
            {
                var old = option.Version == "1.12.2";
                var selection = displayed.Where(item => item.GetProperty("versions").EnumerateArray().Any(v => v.GetString() == option.Version))
                    .Select(item => item.GetProperty("id").GetString()).ToHashSet();
                Check(selection.Contains("minecraft:log") == old && selection.Contains("minecraft:planks") == old && selection.Contains("minecraft:fish") == old, option.Version + " obsolete IDs");
                Check(selection.Contains("minecraft:oak_log") != old && selection.Contains("minecraft:cod") != old, option.Version + " missing new IDs");
                Check(selection.Contains("minecraft:grass") == (option.Version != "1.21.1"), option.Version + " grass rename");
                Check(selection.Contains("minecraft:short_grass") == (option.Version == "1.21.1"), option.Version + " grass missing");
            }
            Check(JavaVanillaRules.Items["1.12.2"].Count == 410 && JavaVanillaRules.Items["1.21.1"].Count == 1332, "incomplete registry");
        });
        test("Vanilla items enforce stack sizes and corresponding armor slots", () =>
        {
            foreach (var option in JavaVersionCatalog.Options)
            {
                var world = World(option.Version);
                void Validate(string id, int count, int slot = 0, string container = "Inventory") => JavaVersionCatalog.ValidateItem(world, id, count, container, slot);
                Validate("minecraft:bread", 64);
                Validate("minecraft:ender_pearl", 16, 150);
                Validate("minecraft:iron_boots", 1, 100);
                Validate("minecraft:diamond_leggings", 1, 101);
                Validate("minecraft:elytra", 1, 102);
                Validate("minecraft:diamond_helmet", 1, 103);
                Validate(option.Version == "1.12.2" ? "minecraft:pumpkin" : "minecraft:carved_pumpkin", 1, 103);
                Validate(option.Version == "1.12.2" ? "minecraft:skull" : "minecraft:player_head", 1, 103);
                Validate("example:helmet", 99, 100);
                Reject("invalid_count", () => Validate("minecraft:bow", 2));
                Reject("invalid_count", () => Validate("minecraft:ender_pearl", 17));
                Reject("invalid_count", () => Validate("minecraft:bread", 65, 0, "EnderItems"));
                Reject("invalid_slot", () => Validate("minecraft:iron_boots", 1, 103));
                Reject("invalid_slot", () => Validate("minecraft:bread", 1, 100));
                Reject("invalid_item", () => Validate("minecraft:does_not_exist", 1));
            }
        });
        test("Vanilla conversion maps legacy metadata and modern grass IDs, rejects unavailable items", () =>
        {
            var oldFish = Role("1.12.2", "fish", 2, 2);
            Check(ConvertItem(oldFish, "1.21.1")["id"]!.StringValue == "minecraft:tropical_fish", "legacy clownfish");
            var oldWood = Role("1.12.2", "planks", 4, 2);
            var modernWood = ConvertItem(oldWood, "1.20.1");
            Check(modernWood["id"]!.StringValue == "minecraft:birch_planks" && modernWood["Damage"] is null, "legacy wood Damage was not mapped");
            Check(ConvertItem(Role("1.12.2", "grass", 1), "1.20.1")["id"]!.StringValue == "minecraft:grass_block", "old block");
            Check(ConvertItem(Role("1.20.1", "grass", 1), "1.21.1")["id"]!.StringValue == "minecraft:short_grass", "modern grass");
            Check(ConvertItem(Role("1.21.1", "short_grass", 1), "1.20.1")["id"]!.StringValue == "minecraft:grass", "modern grass reverse");
            var oldLog = ConvertItem(Role("1.21.1", "dark_oak_log", 2), "1.12.2");
            Check(oldLog["id"]!.StringValue == "minecraft:log2" && oldLog["Damage"]!.ShortValue == 1, "modern wood metadata");
            Reject("invalid_item", () => ConvertItem(Role("1.21.1", "mace", 1), "1.20.1"));
            Reject("invalid_count", () => ConvertItem(Role("1.20.1", "diamond_sword", 2), "1.21.1"));
            var worn = ConvertItem(Role("1.12.2", "diamond_sword", 1, 53), "1.21.1");
            Check(NbtData.Number(NbtData.At(worn, ["components", "minecraft:damage"])) == 53, "legacy wear lost");
            var enchanted = Role("1.20.1", "diamond_sword", 1);
            ((NbtCompound)((NbtList)enchanted.Player["Inventory"]!)[0]).Add(new NbtCompound("tag") { new NbtInt("Damage", 53) });
            Check(NbtData.Number(NbtData.At(ConvertItem(enchanted, "1.21.1"), ["components", "minecraft:damage"])) == 53, "wear lost");
            ((NbtCompound)NbtData.At(enchanted.Player, ["Inventory", "0", "tag"])!).Add(new NbtString("unknown", "keep"));
            Reject("item_format", () => ConvertItem(enchanted, "1.21.1"));
        });
    }
}
