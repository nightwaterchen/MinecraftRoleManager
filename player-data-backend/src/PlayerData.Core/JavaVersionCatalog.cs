using fNbt;

namespace PlayerData.Core;

/// <summary>Versions whose vanilla player inventory format is intentionally handled by the preset editor.</summary>
internal static class JavaVersionCatalog
{
    internal sealed record Option(string Version, int DataVersion, string Label);

    private static readonly Option[] all =
    [
        new("1.12.2", 1343, "Java 1.12.2"),
        new("1.16.5", 2586, "Java 1.16.5"),
        new("1.18.2", 2975, "Java 1.18.2"),
        new("1.20.1", 3465, "Java 1.20.1"),
        new("1.21.1", 3955, "Java 1.21.1")
    ];

    // The picker is deliberately a built-in registry. IDs are vanilla names,
    // so choosing one never silently adds a mod item to a preset.
    private static readonly (string Id, string Name)[] items =
    [
        ("minecraft:stone", "石头"), ("minecraft:cobblestone", "圆石"), ("minecraft:dirt", "泥土"),
        ("minecraft:grass", "草方块（1.12.2）／草（新版）"), ("minecraft:grass_block", "草方块"), ("minecraft:short_grass", "草丛"),
        ("minecraft:sand", "沙子"), ("minecraft:gravel", "沙砾"),
        ("minecraft:log", "原木（旧版 ID）"), ("minecraft:planks", "木板（旧版 ID）"), ("minecraft:sapling", "树苗（旧版 ID）"),
        ("minecraft:oak_log", "橡木原木"), ("minecraft:oak_planks", "橡木木板"), ("minecraft:oak_sapling", "橡树苗"),
        ("minecraft:birch_log", "白桦原木"), ("minecraft:spruce_log", "云杉原木"), ("minecraft:jungle_log", "丛林原木"),
        ("minecraft:acacia_log", "金合欢原木"), ("minecraft:dark_oak_log", "深色橡木原木"),
        ("minecraft:wooden_door", "木门（旧版 ID）"), ("minecraft:oak_door", "橡木门"),
        ("minecraft:trapdoor", "活板门（旧版 ID）"), ("minecraft:oak_trapdoor", "橡木活板门"),
        ("minecraft:fence", "栅栏（旧版 ID）"), ("minecraft:oak_fence", "橡木栅栏"), ("minecraft:oak_stairs", "橡木楼梯"),
        ("minecraft:glass", "玻璃"), ("minecraft:glass_pane", "玻璃板"),
        ("minecraft:torch", "火把"), ("minecraft:lantern", "灯笼"),
        ("minecraft:chest", "箱子"), ("minecraft:barrel", "木桶"),
        ("minecraft:crafting_table", "工作台"), ("minecraft:furnace", "熔炉"),
        ("minecraft:anvil", "铁砧"), ("minecraft:enchanting_table", "附魔台"),
        ("minecraft:bookshelf", "书架"), ("minecraft:bed", "床"), ("minecraft:red_bed", "红色床"),
        ("minecraft:water_bucket", "水桶"), ("minecraft:lava_bucket", "岩浆桶"),
        ("minecraft:bucket", "桶"), ("minecraft:milk_bucket", "奶桶"),
        ("minecraft:coal", "煤炭"), ("minecraft:charcoal", "木炭"),
        ("minecraft:iron_ingot", "铁锭"), ("minecraft:gold_ingot", "金锭"),
        ("minecraft:copper_ingot", "铜锭"), ("minecraft:diamond", "钻石"),
        ("minecraft:emerald", "绿宝石"), ("minecraft:netherite_ingot", "下界合金锭"),
        ("minecraft:stick", "木棍"), ("minecraft:string", "线"),
        ("minecraft:leather", "皮革"), ("minecraft:feather", "羽毛"),
        ("minecraft:flint", "燧石"), ("minecraft:paper", "纸"),
        ("minecraft:book", "书"), ("minecraft:map", "地图"),
        ("minecraft:bread", "面包"), ("minecraft:apple", "苹果"),
        ("minecraft:golden_apple", "金苹果"), ("minecraft:carrot", "胡萝卜"),
        ("minecraft:potato", "马铃薯"), ("minecraft:baked_potato", "烤马铃薯"),
        ("minecraft:beef", "生牛肉"), ("minecraft:cooked_beef", "牛排"),
        ("minecraft:porkchop", "生猪排"), ("minecraft:cooked_porkchop", "熟猪排"),
        ("minecraft:chicken", "生鸡肉"), ("minecraft:cooked_chicken", "熟鸡肉"),
        ("minecraft:fish", "生鳕鱼"), ("minecraft:cooked_fish", "熟鳕鱼"), ("minecraft:cod", "生鳕鱼"), ("minecraft:cooked_cod", "熟鳕鱼"), ("minecraft:salmon", "生鲑鱼"), ("minecraft:cooked_salmon", "熟鲑鱼"), ("minecraft:tropical_fish", "热带鱼"), ("minecraft:pufferfish", "河豚"),
        ("minecraft:melon_slice", "西瓜片"), ("minecraft:pumpkin_pie", "南瓜派"),
        ("minecraft:bow", "弓"), ("minecraft:arrow", "箭"),
        ("minecraft:wooden_sword", "木剑"), ("minecraft:stone_sword", "石剑"),
        ("minecraft:iron_sword", "铁剑"), ("minecraft:diamond_sword", "钻石剑"),
        ("minecraft:netherite_sword", "下界合金剑"),
        ("minecraft:wooden_pickaxe", "木镐"), ("minecraft:stone_pickaxe", "石镐"),
        ("minecraft:iron_pickaxe", "铁镐"), ("minecraft:diamond_pickaxe", "钻石镐"),
        ("minecraft:netherite_pickaxe", "下界合金镐"),
        ("minecraft:wooden_axe", "木斧"), ("minecraft:stone_axe", "石斧"),
        ("minecraft:iron_axe", "铁斧"), ("minecraft:diamond_axe", "钻石斧"),
        ("minecraft:netherite_axe", "下界合金斧"),
        ("minecraft:wooden_shovel", "木锹"), ("minecraft:stone_shovel", "石锹"),
        ("minecraft:iron_shovel", "铁锹"), ("minecraft:diamond_shovel", "钻石锹"),
        ("minecraft:netherite_shovel", "下界合金锹"),
        ("minecraft:wooden_hoe", "木锄"), ("minecraft:stone_hoe", "石锄"),
        ("minecraft:iron_hoe", "铁锄"), ("minecraft:diamond_hoe", "钻石锄"),
        ("minecraft:netherite_hoe", "下界合金锄"),
        ("minecraft:leather_helmet", "皮革帽子"), ("minecraft:leather_chestplate", "皮革外套"),
        ("minecraft:leather_leggings", "皮革裤子"), ("minecraft:leather_boots", "皮革靴子"),
        ("minecraft:iron_helmet", "铁头盔"), ("minecraft:iron_chestplate", "铁胸甲"),
        ("minecraft:iron_leggings", "铁护腿"), ("minecraft:iron_boots", "铁靴子"),
        ("minecraft:diamond_helmet", "钻石头盔"), ("minecraft:diamond_chestplate", "钻石胸甲"),
        ("minecraft:diamond_leggings", "钻石护腿"), ("minecraft:diamond_boots", "钻石靴子"),
        ("minecraft:netherite_helmet", "下界合金头盔"), ("minecraft:netherite_chestplate", "下界合金胸甲"),
        ("minecraft:netherite_leggings", "下界合金护腿"), ("minecraft:netherite_boots", "下界合金靴子"),
        ("minecraft:shield", "盾牌"), ("minecraft:elytra", "鞘翅"),
        ("minecraft:trident", "三叉戟"), ("minecraft:totem_of_undying", "不死图腾"),
        ("minecraft:ender_pearl", "末影珍珠"), ("minecraft:ender_eye", "末影之眼"),
        ("minecraft:blaze_rod", "烈焰棒"), ("minecraft:ghast_tear", "恶魂之泪"),
        ("minecraft:experience_bottle", "经验瓶"), ("minecraft:firework_rocket", "烟花火箭"),
        ("minecraft:ender_chest", "末影箱"), ("minecraft:shulker_box", "潜影盒"),
        ("minecraft:compass", "指南针"), ("minecraft:clock", "时钟"),
        ("minecraft:name_tag", "命名牌"), ("minecraft:saddle", "鞍"),
        ("minecraft:lead", "拴绳"), ("minecraft:painting", "画"),
        ("minecraft:note_block", "音符盒"), ("minecraft:jukebox", "唱片机"),
        ("minecraft:redstone", "红石粉"), ("minecraft:redstone_torch", "红石火把"),
        ("minecraft:repeater", "红石中继器"), ("minecraft:comparator", "红石比较器"),
        ("minecraft:piston", "活塞"), ("minecraft:sticky_piston", "黏性活塞"),
        ("minecraft:hopper", "漏斗"), ("minecraft:dispenser", "发射器"),
        ("minecraft:observer", "侦测器"), ("minecraft:rail", "铁轨"),
        ("minecraft:powered_rail", "动力铁轨"), ("minecraft:minecart", "矿车"),
        ("minecraft:boat", "橡木船（旧版 ID）"), ("minecraft:oak_boat", "橡木船"), ("minecraft:acacia_boat", "金合欢木船"),
        ("minecraft:fire_charge", "火焰弹"), ("minecraft:flint_and_steel", "打火石"),
        ("minecraft:snowball", "雪球"),
        ("minecraft:slime_ball", "粘液球"), ("minecraft:honey_bottle", "蜂蜜瓶"),
        ("minecraft:amethyst_shard", "紫水晶碎片"), ("minecraft:echo_shard", "回响碎片"),
        ("minecraft:sculk", "幽匿块"), ("minecraft:sniffer_egg", "嗅探兽蛋")
    ];

    internal static IReadOnlyList<Option> Options => all;
    internal static Option Resolve(string value)
    {
        var option = all.FirstOrDefault(x => string.Equals(x.Version, value, StringComparison.OrdinalIgnoreCase));
        return option ?? throw new BackendException("unsupported_version", "只支持 1.12.2、1.16.5、1.18.2、1.20.1 和 1.21.1。 ");
    }

    internal static bool IsSupported(WorldInfo source) => source.Edition == Edition.Java &&
        all.Any(x => x.DataVersion == source.DataVersion);

    internal static object Describe() => new
    {
        versions = all.Select(x => new { version = x.Version, dataVersion = x.DataVersion, label = x.Label }).ToArray(),
        items = items.Select(x => new
        {
            id = x.Id, name = x.Name,
            minDataVersion = all.Where(v => JavaVanillaRules.Items[v.Version].ContainsKey(x.Id)).Select(v => v.DataVersion).DefaultIfEmpty(int.MaxValue).Min(),
            versions = all.Where(v => JavaVanillaRules.Items[v.Version].ContainsKey(x.Id)).Select(v => v.Version).ToArray()
        }).Where(x => x.versions.Length > 0).ToArray()
    };

    internal static void ValidateItem(WorldInfo world, string id, int count, string container, int slot)
    {
        if (!IsSupported(world) || !id.StartsWith("minecraft:", StringComparison.Ordinal)) return;
        var version = all.Single(x => x.DataVersion == world.DataVersion).Version;
        if (!JavaVanillaRules.Items[version].TryGetValue(id, out var limit))
            throw new BackendException("invalid_item", $"{id} 不存在于 Java {version} 的原版物品注册表。");
        if (count < 1 || count > limit)
            throw new BackendException("invalid_count", $"{id} 在 Java {version} 的堆叠上限为 {limit}。");
        if (container != "Inventory" || slot is < 100 or > 103) return;
        var name = id[10..];
        var correctSlot = slot switch
        {
            100 => name.EndsWith("_boots", StringComparison.Ordinal),
            101 => name.EndsWith("_leggings", StringComparison.Ordinal),
            102 => name.EndsWith("_chestplate", StringComparison.Ordinal) || name == "elytra",
            103 => name.EndsWith("_helmet", StringComparison.Ordinal) || name is "skull" or "carved_pumpkin" ||
                version == "1.12.2" && name == "pumpkin" ||
                name is "skeleton_skull" or "wither_skeleton_skull" or "zombie_head" or "player_head" or "creeper_head" or "dragon_head" or "piglin_head",
            _ => false
        };
        if (!correctSlot) throw new BackendException("invalid_slot", $"{id} 不能装备在这个部位。");
        if (count != 1) throw new BackendException("invalid_count", "装备栏只能放一件物品。");
    }

    internal static PlayerPackage Blank(string name, string version)
    {
        var target = Resolve(version);
        var source = new WorldInfo(string.IsNullOrWhiteSpace(name) ? "新建角色" : name.Trim(), Edition.Java, target.Version, target.DataVersion);
        var player = new NbtCompound("")
        {
            new NbtInt("DataVersion", target.DataVersion), new NbtIntArray("UUID", [Random.Shared.Next(), Random.Shared.Next(), Random.Shared.Next(), Random.Shared.Next()]),
            new NbtList("Inventory", NbtTagType.Compound), new NbtList("EnderItems", NbtTagType.Compound),
            new NbtInt("SelectedItemSlot", 0), new NbtInt("XpLevel", 0), new NbtInt("XpTotal", 0), new NbtFloat("XpP", 0),
            new NbtFloat("Health", 20), new NbtInt("foodLevel", 20), new NbtFloat("foodSaturationLevel", 5), new NbtFloat("foodExhaustionLevel", 0),
            new NbtList("Pos", new NbtTag[] { new NbtDouble(0), new NbtDouble(64), new NbtDouble(0) }),
            new NbtList("Rotation", new NbtTag[] { new NbtFloat(0), new NbtFloat(0) })
        };
        return new PlayerPackage(new PackageManifest(1, source, "preset", DateTimeOffset.UtcNow), player);
    }

    internal static PlayerPackage Convert(PlayerPackage source, string version, out string[] warnings)
    {
        if (!IsSupported(source.Manifest.Source)) throw new BackendException("unsupported_version", "只有已支持的 Java 角色才能切换版本。基岩版仍需使用同版本角色数据。 ");
        var target = Resolve(version);
        if (target.DataVersion == source.Manifest.Source.DataVersion) { warnings = source.ItemWarnings; return source; }
        if (source.Manifest.Houses is { Length: > 0 }) throw new BackendException("house_version", "带房屋的角色包不能直接跨版本切换，请先另存一个不带房屋的角色预设。 ");
        JavaItemData.EnsureConvertible(source);
        var player = (NbtCompound)source.Player.Clone();
        var notes = new List<string>();
        var sourceVersion = all.Single(x => x.DataVersion == source.Manifest.Source.DataVersion).Version;
        var targetWorld = source.Manifest.Source with { Version = target.Version, DataVersion = target.DataVersion };
        foreach (var list in ItemLists(player))
            foreach (var item in list.OfType<NbtCompound>())
            {
                var id = NbtData.Text(item["id"] ?? item["Name"]);
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (!id.StartsWith("minecraft:", StringComparison.Ordinal)) notes.Add($"{id} 是整合包物品，未做跨版本转换，已原样保留。");
                else
                {
                    var count = (int)(NbtData.Number(item["count"] ?? item["Count"]) ?? 1);
                    var slot = (int)(NbtData.Number(item["Slot"]) ?? -1);
                    ValidateItem(source.Manifest.Source, id, count, list.Name!, slot);
                    if ((sourceVersion == "1.21.1" || target.Version == "1.21.1") &&
                        (item["tag"] is NbtCompound { Count: > 0 } || item["components"] is NbtCompound { Count: > 0 }))
                        throw new BackendException("item_format", $"{id} 带有当前无法转换的物品属性，请先在原版本暂存，再切换版本。");
                    var originalId = id;
                    var convertedId = Canonicalize(item, id, sourceVersion, target.Version);
                    if (convertedId != id)
                    {
                        ((NbtString)(item["id"] ?? item["Name"])!).Value = convertedId;
                        notes.Add($"{originalId} 已按目标版本转为 {convertedId}。");
                        id = convertedId;
                    }
                    ValidateItem(targetWorld, id, count, list.Name!, slot);
                    ConvertCount(item, count, target.DataVersion == 3955);
                }
            }
        NbtData.Set(player, ["DataVersion"], new NbtInt(target.DataVersion));
        var manifest = source.Manifest with { Source = targetWorld };
        warnings = notes.Distinct().ToArray();
        return source with { Manifest = manifest, Player = player, ItemWarnings = warnings };

        static IEnumerable<NbtList> ItemLists(NbtCompound root)
        {
            foreach (var key in new[] { "Inventory", "Armor", "Offhand", "Mainhand", "EnderItems", "EnderChestInventory" })
                if (root[key] is NbtList list) yield return list;
        }
        static void ConvertCount(NbtCompound item, int count, bool modern)
        {
            item.Remove("Count"); item.Remove("count");
            item.Add(modern ? new NbtInt("count", count) : new NbtByte("Count", checked((byte)count)));
        }

        static string Canonicalize(NbtCompound item, string id, string sourceVersion, string targetVersion)
        {
            var damage = (int)(NbtData.Number(item["Damage"]) ?? 0);
            const string old = "1.12.2";
            if (sourceVersion == old)
            {
                var mapping = JavaVanillaRules.LegacyItems.FirstOrDefault(x => x.Id == id && (x.Durable || x.Damage == damage));
                if (mapping is null) throw new BackendException("invalid_item", $"无法安全转换 {id} 的旧版数据值 {damage}。");
                if (mapping.Durable && damage != 0)
                    throw new BackendException("item_format", $"{id} 带有旧版耐久数据，请先在原版本暂存，再切换版本。");
                item.Remove("Damage");
                id = mapping.Modern;
            }
            if (targetVersion == old)
            {
                if (id == "minecraft:short_grass") id = "minecraft:grass";
                var mapping = JavaVanillaRules.LegacyItems.FirstOrDefault(x => x.Modern == id);
                if (mapping is null) throw new BackendException("invalid_item", $"{id} 无法转换到 Java {old}。");
                if (mapping.Durable && item["tag"] is NbtCompound tag && tag["Damage"] is not null)
                    throw new BackendException("item_format", $"{id} 带有耐久数据，无法直接转换到 Java {old}。");
                if (!mapping.Durable)
                {
                    item.Remove("Damage");
                    item.Add(new NbtShort("Damage", (short)mapping.Damage));
                }
                return mapping.Id;
            }
            if (targetVersion == "1.21.1" && id == "minecraft:grass") return "minecraft:short_grass";
            if (targetVersion != "1.21.1" && id == "minecraft:short_grass") return "minecraft:grass";
            return id;
        }
    }
}
