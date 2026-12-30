using fNbt;
using PlayerData.Core;

internal static class ItemTagTests
{
    private static readonly WorldInfo Legacy = new("测试", Edition.Java, "1.12.2", 1343);
    private static readonly WorldInfo Java = new("测试", Edition.Java, "1.20.1", 3465);
    private static readonly WorldInfo Components = new("测试", Edition.Java, "1.21.1", 3955);
    private static readonly WorldInfo Bedrock = new("测试", Edition.Bedrock, "1.21.50.0.0", null);

    public static void Run(Action<string, Action> test)
    {
        test("跨版本转换保留旧版武器耐久、附魔、名称及修复耗费", () =>
        {
            var source = Stack(Legacy, "diamond_sword");
            source["Damage"] = new NbtShort("Damage", 83);
            source.Add(new NbtCompound("tag")
            {
                new NbtInt("RepairCost", 3),
                new NbtCompound("display") { new NbtString("Name", "试验剑") },
                Enchant("ench", new NbtShort("id", 16), 4)
            });
            var before = (NbtCompound)source.Clone();
            var modern = Convert(Legacy, Components, source);
            Equal(83, modern, "components", "minecraft:damage");
            Equal(3, modern, "components", "minecraft:repair_cost");
            Equal(4, modern, "components", "minecraft:enchantments", "levels", "minecraft:sharpness");

            var bedrock = Convert(Components, Bedrock, modern);
            Equal(0, bedrock, "Damage");
            Equal(83, bedrock, "tag", "Damage");
            Equal(9, bedrock, "tag", "ench", "0", "id");
            Equal(4, bedrock, "tag", "ench", "0", "lvl");
            Require(NbtData.Text(NbtData.At(bedrock, ["tag", "display", "Name"])) == "试验剑");
            var restored = Convert(Bedrock, Legacy, bedrock);
            Require(NbtData.Equal(source, restored) && NbtData.Equal(before, source));
        });

        test("耐久和旧版物品变体分别使用各自的字段", () =>
        {
            var wool = Stack(Legacy, "wool");
            wool["Damage"] = new NbtShort("Damage", 14);
            var redWool = Convert(Legacy, Components, wool, "red_wool");
            Require(redWool["components"] is null);
            var oldWool = Stack(Legacy, "wool");
            oldWool["Damage"] = new NbtShort("Damage", 14);
            VanillaItemTags.Convert(Components, Legacy, redWool, oldWool, _ => throw new InvalidOperationException());
            Equal(14, oldWool, "Damage");
        });

        test("附魔书往返使用存储附魔并保留附魔等级", () =>
        {
            var book = Stack(Components, "enchanted_book");
            book.Add(new NbtCompound("components")
            {
                new NbtCompound("minecraft:stored_enchantments")
                {
                    new NbtCompound("levels") { new NbtInt("minecraft:mending", 1) }
                }
            });
            var bedrock = Convert(Components, Bedrock, book);
            Equal(26, bedrock, "tag", "ench", "0", "id");
            var legacy = Convert(Bedrock, Legacy, bedrock);
            Equal(70, legacy, "tag", "StoredEnchantments", "0", "id");
            Require(NbtData.Equal(book, Convert(Legacy, Components, legacy)));
        });

        test("药水使用基岩数据值和 Java 基础效果且区分三种投放方式", () =>
        {
            foreach (var id in new[] { "potion", "splash_potion", "lingering_potion" })
            {
                var potion = Stack(Bedrock, id);
                potion["Damage"] = new NbtShort("Damage", 26);
                var modern = Convert(Bedrock, Components, potion);
                Require(NbtData.Text(NbtData.At(modern, ["components", "minecraft:potion_contents", "potion"]))
                    == "minecraft:long_poison");
                var legacy = Convert(Components, Legacy, modern);
                Require(NbtData.Text(NbtData.At(legacy, ["tag", "Potion"])) == "minecraft:long_poison");
                Require(NbtData.Equal(potion, Convert(Legacy, Bedrock, legacy)));
            }
        });

        test("基岩版冰冻药水仅转入识别该效果的基岩版本", () =>
        {
            var freezing = Bedrock with { Version = "1.26.70.0.0" };
            var later = Bedrock with { Version = "1.26.71.0.0" };
            var potion = Stack(freezing, "potion");
            potion["Damage"] = new NbtShort("Damage", 48);
            Equal(48, Convert(freezing, later, potion), "Damage");
            Reject(() => Convert(freezing, Bedrock, potion), "long_freezing");
            Reject(() => Convert(freezing, Components, potion), "long_freezing");
        });

        test("潜影盒跨平台保留嵌套物品槽位、数量和属性", () =>
        {
            var source = Stack(Java, "red_shulker_box");
            var stack = Stack(Java, "iron_pickaxe");
            stack.Add(new NbtByte("Slot", 19));
            stack.Add(new NbtCompound("tag") { new NbtInt("Damage", 12) });
            source.Add(new NbtCompound("tag")
            {
                new NbtCompound("BlockEntityTag")
                {
                    new NbtList("Items", NbtTagType.Compound) { stack }
                }
            });
            var modern = Convert(Java, Components, source);
            Equal(19, modern, "components", "minecraft:container", "0", "slot");
            Equal(1, modern, "components", "minecraft:container", "0", "item", "count");
            Require(NbtData.At(modern, ["components", "minecraft:container", "0", "item", "Slot"]) is null);
            var bedrock = Convert(Components, Bedrock, modern);
            Equal(19, bedrock, "tag", "Items", "0", "Slot");
            Equal(12, bedrock, "tag", "Items", "0", "tag", "Damage");
            Require(NbtData.Equal(source, Convert(Bedrock, Java, bedrock)));
        });

        test("横扫之刃改名可往返 Java，跨基岩版时拦截", () =>
        {
            var source = Stack(Java, "diamond_sword");
            source.Add(new NbtCompound("tag") { Enchant("Enchantments", new NbtString("id", "minecraft:sweeping"), 3) });
            var modern = Convert(Java, Components, source);
            Equal(3, modern, "components", "minecraft:enchantments", "levels", "minecraft:sweeping_edge");
            Require(NbtData.Equal(source, Convert(Components, Java, modern)));
            Reject(() => Convert(Java, Bedrock, source), "sweeping_edge");
        });

        test("无法表示的附加属性、跨平台效果及物品名称会报错", () =>
        {
            var unknown = Stack(Components, "diamond");
            unknown.Add(new NbtCompound("components") { new NbtCompound("minecraft:custom_data") { new NbtInt("trace", 1) } });
            Reject(() => Convert(Components, Java, unknown), "minecraft:custom_data");

            var luck = Stack(Java, "potion");
            luck.Add(new NbtCompound("tag") { new NbtString("Potion", "minecraft:luck") });
            Reject(() => Convert(Java, Bedrock, luck), "luck");

            var decay = Stack(Bedrock, "potion");
            decay["Damage"] = new NbtShort("Damage", 36);
            Reject(() => Convert(Bedrock, Components, decay), "decay");

            var name = Stack(Java, "diamond");
            name.Add(new NbtCompound("tag")
            {
                new NbtCompound("display") { new NbtString("Name", """{"text":"测试","color":"red"}""") }
            });
            Reject(() => Convert(Java, Bedrock, name), "物品名称");
            Require(NbtData.Equal(name, Convert(Components, Java, Convert(Java, Components, name))));
        });
    }

    private static NbtList Enchant(string key, NbtTag id, short level) =>
        new(key, NbtTagType.Compound) { new NbtCompound { id, new NbtShort("lvl", level) } };

    private static NbtCompound Stack(WorldInfo world, string id)
    {
        if (world.Edition == Edition.Bedrock)
            return new NbtCompound
            {
                new NbtString("Name", $"minecraft:{id}"), new NbtByte("Count", 1),
                new NbtShort("Damage", 0), new NbtByte("WasPickedUp", 0)
            };
        var stack = new NbtCompound { new NbtString("id", $"minecraft:{id}") };
        if (world == Components) stack.Add(new NbtInt("count", 1));
        else stack.Add(new NbtByte("Count", 1));
        if (world == Legacy) stack.Add(new NbtShort("Damage", 0));
        return stack;
    }

    private static NbtCompound Convert(WorldInfo from, WorldInfo to, NbtCompound source, string? id = null)
    {
        var sourceId = NbtData.Text(source[from.Edition == Edition.Bedrock ? "Name" : "id"])!["minecraft:".Length..];
        var target = Stack(to, id ?? sourceId);
        VanillaItemTags.Convert(from, to, source, target, nested => Convert(from, to, nested));
        return target;
    }

    private static void Equal(int expected, NbtCompound stack, params string[] path) =>
        Require(NbtData.Number(NbtData.At(stack, path)) == expected, string.Join(".", path));

    private static void Reject(Action action, string expected)
    {
        try { action(); }
        catch (BackendException error) when (error.Code == "item_format" && error.Message.Contains(expected)) { return; }
        throw new InvalidOperationException($"应当明确拒绝转换 {expected}。");
    }

    private static void Require(bool condition, string path = "往返数据")
    {
        if (!condition) throw new InvalidOperationException($"物品属性验证失败：{path}。");
    }
}
