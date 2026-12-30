namespace PlayerData.Core;

internal static class VanillaItemIds
{
    private const string Prefix = "minecraft:";
    private const string LegacyVersion = "1.12.2";
    private static readonly JavaVanillaRules.Legacy[] JavaLegacy = JavaVanillaRules.LegacyItems
        .Where(item => item.Id is not ("minecraft:spawn_egg" or "minecraft:stone_slab"))
        .Concat(new (int Damage, string Name)[]
        {
            (0, "smooth_stone_slab"), (1, "sandstone_slab"), (2, "petrified_oak_slab"),
            (3, "cobblestone_slab"), (4, "brick_slab"), (5, "stone_brick_slab"),
            (6, "nether_brick_slab"), (7, "quartz_slab")
        }.Select(item => new JavaVanillaRules.Legacy("minecraft:stone_slab", item.Damage, Prefix + item.Name, false)))
        .ToArray();

    private sealed record Variant(string Id, int Damage, string Canonical);

    private static readonly (string Canonical, string JavaOld)[] JavaNames =
    [
        ("short_grass", "grass"), ("dirt_path", "grass_path"), ("turtle_scute", "scute")
    ];

    private static readonly Variant[] BedrockVariants = BuildBedrockVariants();
    private static readonly Dictionary<(string Id, int Damage), string> BedrockToCanonical = BedrockVariants
        .ToDictionary(row => (row.Id, row.Damage), row => row.Canonical);
    private static readonly ILookup<string, Variant> CanonicalToBedrock = BedrockVariants.ToLookup(row => row.Canonical);
    private static readonly HashSet<string> BedrockVariantIds = BedrockVariants.Select(row => row.Id).ToHashSet();

    internal static (string Id, int Damage, int MaxStack) Convert(WorldInfo from, WorldInfo to, string id, int damage)
    {
        if (!id.StartsWith(Prefix, StringComparison.Ordinal) || id.Length == Prefix.Length)
            throw new BackendException("invalid_item", $"物品 {id} 不是可转换的原版物品。");

        var sourceBedrock = BedrockIndex(from);
        var targetBedrock = BedrockIndex(to);
        string canonical;
        int sourceStack;
        if (from.Edition == Edition.Bedrock)
        {
            var key = id[Prefix.Length..];
            if (!BedrockVanillaRules.TryStack(sourceBedrock, key, out sourceStack) || sourceStack <= 0)
                throw ItemError(from, id, damage, "没有此物品");
            if (!BedrockToCanonical.TryGetValue((key, damage), out canonical!))
            {
                if (damage != 0 || BedrockVariantIds.Contains(key))
                    throw ItemError(from, id, damage, "无法识别此变种");
                canonical = key;
            }
            sourceStack = BedrockStack(key, sourceStack);
        }
        else
        {
            if (!JavaVanillaRules.Items[from.Version].TryGetValue(id, out sourceStack))
                throw ItemError(from, id, damage, "没有此物品");
            if (from.Version == LegacyVersion)
            {
                var row = Array.Find(JavaLegacy, row => row.Id == id && (row.Durable ? damage >= 0 : row.Damage == damage));
                if (row == null) throw ItemError(from, id, damage, "无法识别此变种");
                canonical = row.Modern[Prefix.Length..];
            }
            else
            {
                if (damage != 0) throw ItemError(from, id, damage, "无法识别此变种");
                canonical = id[Prefix.Length..];
            }
            canonical = JavaNames.FirstOrDefault(row => row.JavaOld == canonical).Canonical ?? canonical;
        }

        if (to.Edition == Edition.Bedrock)
        {
            // Prefer a named item where the target registry has split the old variant.
            if (!BedrockVariantIds.Contains(canonical) &&
                BedrockVanillaRules.TryStack(targetBedrock, canonical, out var stack) && stack > 0)
                return (Prefix + canonical, 0, Math.Min(sourceStack, BedrockStack(canonical, stack)));

            foreach (var variant in CanonicalToBedrock[canonical])
            {
                if (BedrockVanillaRules.TryStack(targetBedrock, variant.Id, out stack) && stack > 0)
                    return (Prefix + variant.Id, variant.Damage, Math.Min(sourceStack, BedrockStack(variant.Id, stack)));
            }
        }
        else
        {
            var targetItems = JavaVanillaRules.Items[to.Version];
            if (to.Version == LegacyVersion)
            {
                var oldName = JavaNames.FirstOrDefault(row => row.Canonical == canonical).JavaOld ?? canonical;
                foreach (var row in JavaLegacy)
                {
                    if (row.Modern == Prefix + oldName && targetItems.TryGetValue(row.Id, out var stack))
                        return (row.Id, row.Damage, Math.Min(sourceStack, stack));
                }
            }
            else
            {
                var targetId = Prefix + canonical;
                if (!targetItems.ContainsKey(targetId))
                {
                    var oldName = JavaNames.FirstOrDefault(row => row.Canonical == canonical).JavaOld;
                    if (oldName != null) targetId = Prefix + oldName;
                }
                if (targetItems.TryGetValue(targetId, out var stack))
                    return (targetId, 0, Math.Min(sourceStack, stack));
            }
        }

        throw ItemError(to, id, damage, $"没有对应的原版物品（{Prefix}{canonical}）");
    }

    private static int BedrockIndex(WorldInfo world)
    {
        if (world.Edition == Edition.Java && JavaVanillaRules.Items.ContainsKey(world.Version)) return -1;
        if (world.Edition == Edition.Bedrock)
        {
            var index = BedrockVanillaRules.VersionIndex(world.Version);
            if (index >= 0) return index;
        }
        throw new BackendException("unsupported_version", $"缺少 {EditionName(world)} {world.Version} 的原版物品数据。");
    }

    // Registry aliases may be listed as generic blocks. Shulker boxes remain unstackable.
    private static int BedrockStack(string id, int stack) =>
        id == "shulker_box" || id.EndsWith("_shulker_box", StringComparison.Ordinal) ? 1 : stack;

    private static BackendException ItemError(WorldInfo world, string id, int damage, string reason) =>
        new("invalid_item", $"{EditionName(world)} {world.Version} {reason}：{id}（数据值 {damage}）。");

    private static string EditionName(WorldInfo world) => world.Edition == Edition.Java ? "Java 版" : "基岩版";

    private static Variant[] BuildBedrockVariants()
    {
        // Old block data values are from minecraft-data bedrock/common/legacy.json.
        // Item-only encodings (beds, banners, skulls, dye and boats) use Bedrock item aux order.
        var rows = new List<Variant>();
        void Add(string id, string name, int damage = 0) => rows.Add(new(id, damage, name));
        void Values(string id, params string[] names)
        {
            for (var damage = 0; damage < names.Length; damage++)
                Add(id, names[damage], damage);
        }

        foreach (var (bedrock, java) in new (string Id, string Canonical)[]
        {
            ("empty_map", "map"), ("wooden_door", "oak_door"), ("golden_rail", "powered_rail"),
            ("undyed_shulker_box", "shulker_box"), ("grass", "grass_block"), ("grass_path", "dirt_path"),
            ("iron_chain", "chain"), ("deadbush", "dead_bush"), ("frame", "item_frame"),
            ("glow_frame", "glow_item_frame"), ("azalea_leaves_flowered", "flowering_azalea_leaves"),
            ("dirt_with_roots", "rooted_dirt"), ("frog_spawn", "frogspawn"), ("waterlily", "lily_pad"),
            ("magma", "magma_block"), ("lit_pumpkin", "jack_o_lantern"), ("hardened_clay", "terracotta"),
            ("quartz_ore", "nether_quartz_ore"), ("noteblock", "note_block"),
            ("wooden_button", "oak_button"), ("wooden_pressure_plate", "oak_pressure_plate"),
            ("trapdoor", "oak_trapdoor"), ("fence_gate", "oak_fence_gate"),
            ("silver_glazed_terracotta", "light_gray_glazed_terracotta"), ("brick_block", "bricks"),
            ("end_bricks", "end_stone_bricks"), ("end_brick_stairs", "end_stone_brick_stairs"),
            ("prismarine_bricks_stairs", "prismarine_brick_stairs"), ("small_dripleaf_block", "small_dripleaf"),
            ("red_nether_brick", "red_nether_bricks"), ("mob_spawner", "spawner"),
            ("waxed_copper", "waxed_copper_block"), ("zombie_pigman_spawn_egg", "zombified_piglin_spawn_egg"),
            ("scute", "turtle_scute"), ("slime", "slime_block"), ("web", "cobweb"),
            ("yellow_flower", "dandelion"), ("stone_stairs", "cobblestone_stairs"),
            ("normal_stone_stairs", "stone_stairs"), ("normal_stone_slab", "stone_slab"),
            ("melon_block", "melon"), ("snow_layer", "snow"), ("snow", "snow_block"),
            ("nether_brick", "nether_bricks"), ("netherbrick", "nether_brick")
        }) Add(bedrock, java);

        Values("stone", "stone", "granite", "polished_granite", "diorite", "polished_diorite", "andesite", "polished_andesite");
        Values("dirt", "dirt", "coarse_dirt");
        Values("sand", "sand", "red_sand");
        Values("sponge", "sponge", "wet_sponge");
        Values("sandstone", "sandstone", "chiseled_sandstone", "cut_sandstone", "smooth_sandstone");
        Values("red_sandstone", "red_sandstone", "chiseled_red_sandstone", "cut_red_sandstone", "smooth_red_sandstone");
        Values("quartz_block", "quartz_block", "chiseled_quartz_block", "quartz_pillar", "smooth_quartz");
        Values("prismarine", "prismarine", "dark_prismarine", "prismarine_bricks");
        Values("cobblestone_wall", "cobblestone_wall", "mossy_cobblestone_wall", "granite_wall", "diorite_wall",
            "andesite_wall", "sandstone_wall", "brick_wall", "stone_brick_wall", "mossy_stone_brick_wall",
            "nether_brick_wall", "end_stone_brick_wall", "prismarine_wall", "red_sandstone_wall", "red_nether_brick_wall");
        Add("purpur_block", "purpur_block");
        Add("purpur_block", "purpur_pillar", 2);
        Values("coal", "coal", "charcoal");
        Add("anvil", "anvil");
        Add("anvil", "chipped_anvil", 4);
        Add("anvil", "damaged_anvil", 8);
        Values("skull", "skeleton_skull", "wither_skeleton_skull", "zombie_head", "player_head", "creeper_head", "dragon_head", "piglin_head");
        Values("stonebrick", "stone_bricks", "mossy_stone_bricks", "cracked_stone_bricks", "chiseled_stone_bricks");
        Values("monster_egg", "infested_stone", "infested_cobblestone", "infested_stone_bricks",
            "infested_mossy_stone_bricks", "infested_cracked_stone_bricks", "infested_chiseled_stone_bricks");
        Values("red_flower", "poppy", "blue_orchid", "allium", "azure_bluet", "red_tulip", "orange_tulip", "white_tulip", "pink_tulip", "oxeye_daisy",
            "cornflower", "lily_of_the_valley");
        Values("double_plant", "sunflower", "lilac", "tall_grass", "large_fern", "rose_bush", "peony");
        Add("tallgrass", "short_grass", 1);
        Add("tallgrass", "fern", 2);
        Values("stone_block_slab", "smooth_stone_slab", "sandstone_slab", "petrified_oak_slab",
            "cobblestone_slab", "brick_slab", "stone_brick_slab", "quartz_slab", "nether_brick_slab");

        Values("stone_block_slab2", "red_sandstone_slab", "purpur_slab", "prismarine_slab", "dark_prismarine_slab",
            "prismarine_brick_slab", "mossy_cobblestone_slab", "smooth_sandstone_slab", "red_nether_brick_slab");
        Values("stone_block_slab3", "end_stone_brick_slab", "smooth_red_sandstone_slab", "polished_andesite_slab",
            "andesite_slab", "diorite_slab", "polished_diorite_slab", "granite_slab", "polished_granite_slab");
        Values("stone_block_slab4", "mossy_stone_brick_slab", "smooth_quartz_slab", "stone_slab",
            "cut_sandstone_slab", "cut_red_sandstone_slab");
        Add("light_block_15", "light");
        Add("light_block", "light", 15);
        var corals = new[] { "tube", "brain", "bubble", "fire", "horn" };
        for (var i = 0; i < corals.Length; i++)
        {
            Add("coral_block", corals[i] + "_coral_block", i);
            Add("coral_block", "dead_" + corals[i] + "_coral_block", i + 8);
            Add("coral_fan", corals[i] + "_coral_fan", i);
            Add("coral_fan_dead", "dead_" + corals[i] + "_coral_fan", i);
        }

        var woods = new[] { "oak", "spruce", "birch", "jungle", "acacia", "dark_oak" };
        for (var i = 0; i < woods.Length; i++)
        {
            Add("wood", woods[i] + "_wood", i);
            Add("wood", "stripped_" + woods[i] + "_wood", i + 8);
        }
        foreach (var (id, suffix) in new[] { ("planks", "planks"), ("sapling", "sapling"), ("wooden_slab", "slab"), ("fence", "fence"), ("boat", "boat") })
            Values(id, woods.Select(wood => wood + "_" + suffix).ToArray());
        foreach (var suffix in new[] { "log", "leaves" })
        {
            Values(suffix, woods.Take(4).Select(wood => wood + "_" + suffix).ToArray());
            Values(suffix + "2", woods.Skip(4).Select(wood => wood + "_" + suffix).ToArray());
        }

        var colors = new[] { "white", "orange", "magenta", "light_blue", "yellow", "lime", "pink", "gray",
            "light_gray", "cyan", "purple", "blue", "brown", "green", "red", "black" };
        foreach (var (id, suffix) in new[]
        {
            ("bed", "bed"), ("wool", "wool"), ("carpet", "carpet"), ("stained_glass", "stained_glass"),
            ("stained_glass_pane", "stained_glass_pane"), ("stained_hardened_clay", "terracotta"),
            ("concrete", "concrete"), ("concrete_powder", "concrete_powder"), ("shulker_box", "shulker_box")
        })
            Values(id, colors.Select(color => color + "_" + suffix).ToArray());
        Values("banner", colors.Reverse().Select(color => color + "_banner").ToArray());
        Values("dye", "ink_sac", "red_dye", "green_dye", "cocoa_beans", "lapis_lazuli", "purple_dye", "cyan_dye",
            "light_gray_dye", "gray_dye", "pink_dye", "lime_dye", "yellow_dye", "light_blue_dye", "magenta_dye",
            "orange_dye", "bone_meal", "black_dye", "brown_dye", "blue_dye", "white_dye");
        return rows.ToArray();
    }
}
