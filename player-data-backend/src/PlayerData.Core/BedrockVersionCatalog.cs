using System.Text.RegularExpressions;
using fNbt;

namespace PlayerData.Core;

internal static class BedrockVersionCatalog
{
    // Preserve lastOpenedWithVersion including the build and revision. These are examples,
    // not substitutes for the version read from a selected local world.
    internal static readonly string[] Versions = ["1.26.45.1.0", "1.21.120.0.0"];
    private const string VersionPattern = @"^1\.(20|21|26)(\.(0|[1-9][0-9]{0,4})){3}$";

    // Common Bedrock IDs and stack sizes from minecraft-data 3.120.0 (see licenses/minecraft-data.md).
    // The picker is a subset. Unknown IDs, including add-on items, can still be entered by hand.
    private sealed record Item(string Id, string Name, int MaxStack = 64, bool Since121 = false);
    private static readonly Item[] Items =
    [
        new("stone", "石头"), new("cobblestone", "圆石"), new("dirt", "泥土"),
        new("grass_block", "草方块", Since121: true), new("short_grass", "草丛", Since121: true), new("sand", "沙子"),
        new("gravel", "沙砾"), new("oak_log", "橡木原木"), new("oak_planks", "橡木木板", Since121: true),
        new("oak_sapling", "橡树苗", Since121: true), new("birch_log", "白桦原木"), new("spruce_log", "云杉原木"),
        new("jungle_log", "丛林原木"), new("acacia_log", "金合欢原木"), new("dark_oak_log", "深色橡木原木"),
        new("wooden_door", "橡木门"), new("trapdoor", "橡木活板门"), new("oak_fence", "橡木栅栏"),
        new("oak_stairs", "橡木楼梯"), new("glass", "玻璃"), new("glass_pane", "玻璃板"), new("torch", "火把"),
        new("lantern", "灯笼"), new("chest", "箱子"), new("barrel", "木桶"), new("crafting_table", "工作台"),
        new("furnace", "熔炉"), new("anvil", "铁砧"), new("enchanting_table", "附魔台"), new("bookshelf", "书架"),
        new("bed", "床", 1), new("water_bucket", "水桶", 1), new("lava_bucket", "岩浆桶", 1), new("bucket", "桶", 16),
        new("milk_bucket", "奶桶", 1), new("coal", "煤炭"), new("charcoal", "木炭"), new("iron_ingot", "铁锭"),
        new("gold_ingot", "金锭"), new("copper_ingot", "铜锭"), new("diamond", "钻石"), new("emerald", "绿宝石"),
        new("netherite_ingot", "下界合金锭"), new("stick", "木棍"), new("string", "线"), new("leather", "皮革"),
        new("feather", "羽毛"), new("flint", "燧石"), new("paper", "纸"), new("book", "书"), new("bread", "面包"),
        new("apple", "苹果"), new("golden_apple", "金苹果"), new("carrot", "胡萝卜"), new("potato", "马铃薯"),
        new("baked_potato", "烤马铃薯"), new("beef", "生牛肉"), new("cooked_beef", "牛排"), new("porkchop", "生猪排"),
        new("cooked_porkchop", "熟猪排"), new("chicken", "生鸡肉"), new("cooked_chicken", "熟鸡肉"),
        new("cod", "生鳕鱼"), new("cooked_cod", "熟鳕鱼"), new("salmon", "生鲑鱼"), new("cooked_salmon", "熟鲑鱼"),
        new("tropical_fish", "热带鱼"), new("pufferfish", "河豚"), new("melon_slice", "西瓜片"),
        new("pumpkin_pie", "南瓜派"), new("bow", "弓", 1), new("arrow", "箭"), new("wooden_sword", "木剑", 1),
        new("stone_sword", "石剑", 1), new("iron_sword", "铁剑", 1), new("diamond_sword", "钻石剑", 1),
        new("netherite_sword", "下界合金剑", 1), new("wooden_pickaxe", "木镐", 1), new("stone_pickaxe", "石镐", 1),
        new("iron_pickaxe", "铁镐", 1), new("diamond_pickaxe", "钻石镐", 1), new("netherite_pickaxe", "下界合金镐", 1),
        new("wooden_axe", "木斧", 1), new("stone_axe", "石斧", 1), new("iron_axe", "铁斧", 1),
        new("diamond_axe", "钻石斧", 1), new("netherite_axe", "下界合金斧", 1), new("wooden_shovel", "木锹", 1),
        new("stone_shovel", "石锹", 1), new("iron_shovel", "铁锹", 1), new("diamond_shovel", "钻石锹", 1),
        new("netherite_shovel", "下界合金锹", 1), new("wooden_hoe", "木锄", 1), new("stone_hoe", "石锄", 1),
        new("iron_hoe", "铁锄", 1), new("diamond_hoe", "钻石锄", 1), new("netherite_hoe", "下界合金锄", 1),
        new("leather_helmet", "皮革帽子", 1), new("leather_chestplate", "皮革外套", 1),
        new("leather_leggings", "皮革裤子", 1), new("leather_boots", "皮革靴子", 1), new("iron_helmet", "铁头盔", 1),
        new("iron_chestplate", "铁胸甲", 1), new("iron_leggings", "铁护腿", 1), new("iron_boots", "铁靴子", 1),
        new("diamond_helmet", "钻石头盔", 1), new("diamond_chestplate", "钻石胸甲", 1),
        new("diamond_leggings", "钻石护腿", 1), new("diamond_boots", "钻石靴子", 1),
        new("netherite_helmet", "下界合金头盔", 1), new("netherite_chestplate", "下界合金胸甲", 1),
        new("netherite_leggings", "下界合金护腿", 1), new("netherite_boots", "下界合金靴子", 1),
        new("shield", "盾牌", 1), new("elytra", "鞘翅", 1), new("trident", "三叉戟", 1),
        new("totem_of_undying", "不死图腾", 1), new("ender_pearl", "末影珍珠", 16), new("ender_eye", "末影之眼"),
        new("blaze_rod", "烈焰棒"), new("ghast_tear", "恶魂之泪"), new("experience_bottle", "经验瓶"),
        new("firework_rocket", "烟花火箭"), new("ender_chest", "末影箱"), new("compass", "指南针"),
        new("clock", "时钟"), new("name_tag", "命名牌"), new("saddle", "鞍", 1), new("lead", "拴绳"),
        new("painting", "画"), new("jukebox", "唱片机"), new("redstone", "红石粉"), new("redstone_torch", "红石火把"),
        new("repeater", "红石中继器"), new("comparator", "红石比较器"), new("piston", "活塞"),
        new("sticky_piston", "黏性活塞"), new("hopper", "漏斗"), new("dispenser", "发射器"), new("observer", "侦测器"),
        new("rail", "铁轨"), new("minecart", "矿车", 1), new("oak_boat", "橡木船", 1),
        new("acacia_boat", "金合欢木船", 1), new("fire_charge", "火焰弹"), new("flint_and_steel", "打火石", 1),
        new("snowball", "雪球", 16), new("slime_ball", "粘液球"), new("honey_bottle", "蜂蜜瓶", 16),
        new("amethyst_shard", "紫水晶碎片"), new("echo_shard", "回响碎片"), new("sculk", "幽匿块"),
        new("sniffer_egg", "嗅探兽蛋"), new("golden_rail", "动力铁轨"), new("empty_map", "空地图"),
        new("undyed_shulker_box", "潜影盒", 1), new("wind_charge", "风弹", Since121: true),
        new("mace", "重锤", 1, Since121: true), new("noteblock", "音符盒")
    ];

    internal static bool Supported(string version) => Regex.IsMatch(version, VersionPattern) && !version.EndsWith('\n');
    internal static string? ItemName(string key) => Array.Find(Items, x => x.Id == key)?.Name;

    internal static object Describe(string? version)
    {
        if (version != null && !Supported(version))
            throw new BackendException("unsupported_version", "此基岩版存档不在物品列表的适用范围内，请核对版本后手动填写物品编号。");
        var early = version?.StartsWith("1.20.", StringComparison.Ordinal) == true;
        return new
        {
            versions = Versions,
            versionPattern = VersionPattern,
            items = Items.Where(x => !early || !x.Since121)
                .Select(x => new { id = "minecraft:" + x.Id, x.Name, x.MaxStack }).ToArray()
        };
    }

    internal static void ValidateItem(string id, int count, string container, int slot)
    {
        if (!id.StartsWith("minecraft:", StringComparison.Ordinal)) return;
        var key = id[10..];
        var item = Array.Find(Items, x => x.Id == key);
        if (item == null) return;
        if (count > item.MaxStack)
            throw new BackendException("invalid_count", $"{id} 的堆叠上限为 {item.MaxStack}。");
        if (container != "Armor") return;
        var matches = slot switch
        {
            0 => item.Id.EndsWith("_helmet", StringComparison.Ordinal),
            1 => item.Id.EndsWith("_chestplate", StringComparison.Ordinal) || item.Id == "elytra",
            2 => item.Id.EndsWith("_leggings", StringComparison.Ordinal),
            3 => item.Id.EndsWith("_boots", StringComparison.Ordinal),
            _ => false
        };
        if (!matches) throw new BackendException("invalid_slot", $"{id} 不能装备在这个部位。");
    }

    internal static NbtCompound EmptySlot(byte? slot)
    {
        var empty = new NbtCompound((string?)null) {
            new NbtString("Name", ""), new NbtByte("Count", 0), new NbtShort("Damage", 0), new NbtByte("WasPickedUp", 0)
        };
        if (slot.HasValue) empty.Add(new NbtByte("Slot", slot.Value));
        return empty;
    }

    // Mainhand is a mirror, not a second editable item. Refresh it before scanning attached houses.
    internal static void SyncMainhand(PackageManifest manifest, NbtCompound player)
    {
        if (manifest.Source.Edition != Edition.Bedrock ||
            player["Mainhand"] is not NbtList { Count: 1 } hand ||
            player["SelectedInventorySlot"] is not NbtInt { Value: >= 0 and < 9 } selected ||
            player["Inventory"] is not NbtList { Count: 36 } bag) return;
        var held = (NbtCompound)bag[selected.Value].Clone();
        held.Remove("Slot");
        hand[0] = held;
    }

    internal static PlayerPackage Blank(string name, string version)
    {
        if (!Supported(version))
            throw new BackendException("unsupported_version", "请填写基岩版 1.20、1.21 或 1.26 存档的完整五段版本号，例如 1.21.120.0.0。");
        var source = new WorldInfo(string.IsNullOrWhiteSpace(name) ? "新建角色" : name.Trim(), Edition.Bedrock, version, null);
        var player = new NbtCompound("")
        {
            Slots("Inventory", 36, true), Slots("EnderChestInventory", 27, true),
            Slots("Armor", 4), Slots("Offhand", 1), Slots("Mainhand", 1),
            new NbtInt("SelectedInventorySlot", 0), new NbtInt("PlayerLevel", 0), new NbtFloat("PlayerLevelProgress", 0),
            PlayerStatus.NewBedrockAttributes()
        };
        return new PlayerPackage(new PackageManifest(1, source, "preset", DateTimeOffset.UtcNow), player);

        static NbtList Slots(string key, int count, bool numbered = false)
        {
            var list = new NbtList(key, NbtTagType.Compound);
            for (byte i = 0; i < count; i++) list.Add(EmptySlot(numbered ? i : null));
            return list;
        }
    }
}
