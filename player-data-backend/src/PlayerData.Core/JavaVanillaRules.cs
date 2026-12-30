namespace PlayerData.Core;

// Derived from PrismarineJS minecraft-data 3.120.0 (MIT). See licenses/minecraft-data.md.
internal static class JavaVanillaRules
{
    internal sealed record Legacy(string Id, int Damage, string Modern, bool Durable);
    internal static readonly IReadOnlyDictionary<string, Dictionary<string, int>> Items = Build();
    internal static readonly Legacy[] LegacyItems = ParseLegacy();

    private static Dictionary<string, Dictionary<string, int>> Build()
    {
        var result = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        Add(result, "1.12.2", 1, """
            acacia_boat bed beetroot_soup birch_boat black_shulker_box blue_shulker_box boat bow brown_shulker_box cake carrot_on_a_stick
            chainmail_boots chainmail_chestplate chainmail_helmet chainmail_leggings chest_minecart command_block_minecart cyan_shulker_box
            dark_oak_boat diamond_axe diamond_boots diamond_chestplate diamond_helmet diamond_hoe diamond_horse_armor diamond_leggings
            diamond_pickaxe diamond_shovel diamond_sword elytra enchanted_book fishing_rod flint_and_steel furnace_minecart golden_axe
            golden_boots golden_chestplate golden_helmet golden_hoe golden_horse_armor golden_leggings golden_pickaxe golden_shovel
            golden_sword gray_shulker_box green_shulker_box hopper_minecart iron_axe iron_boots iron_chestplate iron_helmet iron_hoe
            iron_horse_armor iron_leggings iron_pickaxe iron_shovel iron_sword jungle_boat lava_bucket leather_boots leather_chestplate
            leather_helmet leather_leggings light_blue_shulker_box lime_shulker_box lingering_potion magenta_shulker_box milk_bucket minecart
            mushroom_stew orange_shulker_box pink_shulker_box potion purple_shulker_box rabbit_stew record_11 record_13 record_blocks
            record_cat record_chirp record_far record_mall record_mellohi record_stal record_strad record_wait record_ward red_shulker_box
            saddle shears shield silver_shulker_box splash_potion spruce_boat stone_axe stone_hoe stone_pickaxe stone_shovel stone_sword
            tnt_minecart totem_of_undying water_bucket white_shulker_box wooden_axe wooden_hoe wooden_pickaxe wooden_shovel wooden_sword
            writable_book yellow_shulker_box
            """);
        Add(result, "1.12.2", 16, """
            armor_stand banner bucket egg ender_pearl sign snowball written_book
            """);
        Add(result, "1.12.2", 64, """
            acacia_door acacia_fence acacia_fence_gate acacia_stairs activator_rail anvil apple arrow baked_potato barrier beacon bedrock beef
            beetroot beetroot_seeds birch_door birch_fence birch_fence_gate birch_stairs black_glazed_terracotta blaze_powder blaze_rod
            blue_glazed_terracotta bone bone_block book bookshelf bowl bread brewing_stand brick brick_block brick_stairs
            brown_glazed_terracotta brown_mushroom brown_mushroom_block cactus carpet carrot cauldron chain_command_block chest chicken
            chorus_flower chorus_fruit chorus_fruit_popped chorus_plant clay clay_ball clock coal coal_block coal_ore cobblestone
            cobblestone_wall command_block comparator compass concrete concrete_powder cooked_beef cooked_chicken cooked_fish cooked_mutton
            cooked_porkchop cooked_rabbit cookie crafting_table cyan_glazed_terracotta dark_oak_door dark_oak_fence dark_oak_fence_gate
            dark_oak_stairs daylight_detector deadbush detector_rail diamond diamond_block diamond_ore dirt dispenser double_plant
            dragon_breath dragon_egg dropper dye emerald emerald_block emerald_ore enchanting_table end_bricks end_crystal end_portal_frame
            end_rod end_stone ender_chest ender_eye experience_bottle farmland feather fence fence_gate fermented_spider_eye filled_map
            fire_charge firework_charge fireworks fish flint flower_pot furnace ghast_tear glass glass_bottle glass_pane glowstone
            glowstone_dust gold_block gold_ingot gold_nugget gold_ore golden_apple golden_carrot golden_rail grass grass_path gravel
            gray_glazed_terracotta green_glazed_terracotta gunpowder hardened_clay hay_block heavy_weighted_pressure_plate hopper ice
            iron_bars iron_block iron_door iron_ingot iron_nugget iron_ore iron_trapdoor item_frame jukebox jungle_door jungle_fence
            jungle_fence_gate jungle_stairs knowledge_book ladder lapis_block lapis_ore lead leather leaves leaves2 lever
            light_blue_glazed_terracotta light_weighted_pressure_plate lime_glazed_terracotta lit_pumpkin log log2 magenta_glazed_terracotta
            magma magma_cream map melon melon_block melon_seeds mob_spawner monster_egg mossy_cobblestone mutton mycelium name_tag
            nether_brick nether_brick_fence nether_brick_stairs nether_star nether_wart nether_wart_block netherbrick netherrack noteblock
            oak_stairs observer obsidian orange_glazed_terracotta packed_ice painting paper pink_glazed_terracotta piston planks
            poisonous_potato porkchop potato prismarine prismarine_crystals prismarine_shard pumpkin pumpkin_pie pumpkin_seeds
            purple_glazed_terracotta purpur_block purpur_pillar purpur_slab purpur_stairs quartz quartz_block quartz_ore quartz_stairs rabbit
            rabbit_foot rabbit_hide rail red_flower red_glazed_terracotta red_mushroom red_mushroom_block red_nether_brick red_sandstone
            red_sandstone_stairs redstone redstone_block redstone_lamp redstone_ore redstone_torch reeds repeater repeating_command_block
            rotten_flesh sand sandstone sandstone_stairs sapling sea_lantern shulker_shell silver_glazed_terracotta skull slime slime_ball
            snow snow_layer soul_sand spawn_egg speckled_melon spectral_arrow spider_eye sponge spruce_door spruce_fence spruce_fence_gate
            spruce_stairs stained_glass stained_glass_pane stained_hardened_clay stick sticky_piston stone stone_brick_stairs stone_button
            stone_pressure_plate stone_slab stone_slab2 stone_stairs stonebrick string structure_block structure_void sugar tallgrass
            tipped_arrow tnt torch trapdoor trapped_chest tripwire_hook vine waterlily web wheat wheat_seeds white_glazed_terracotta
            wooden_button wooden_door wooden_pressure_plate wooden_slab wool yellow_flower yellow_glazed_terracotta
            """);
        Add(result, "1.16.5", 1, """
            acacia_boat beetroot_soup birch_boat black_bed black_shulker_box blue_bed blue_shulker_box bow brown_bed brown_shulker_box cake
            carrot_on_a_stick chainmail_boots chainmail_chestplate chainmail_helmet chainmail_leggings chest_minecart cod_bucket
            command_block_minecart creeper_banner_pattern crossbow cyan_bed cyan_shulker_box dark_oak_boat debug_stick diamond_axe
            diamond_boots diamond_chestplate diamond_helmet diamond_hoe diamond_horse_armor diamond_leggings diamond_pickaxe diamond_shovel
            diamond_sword elytra enchanted_book fishing_rod flint_and_steel flower_banner_pattern furnace_minecart globe_banner_pattern
            golden_axe golden_boots golden_chestplate golden_helmet golden_hoe golden_horse_armor golden_leggings golden_pickaxe golden_shovel
            golden_sword gray_bed gray_shulker_box green_bed green_shulker_box hopper_minecart iron_axe iron_boots iron_chestplate iron_helmet
            iron_hoe iron_horse_armor iron_leggings iron_pickaxe iron_shovel iron_sword jungle_boat knowledge_book lava_bucket leather_boots
            leather_chestplate leather_helmet leather_horse_armor leather_leggings light_blue_bed light_blue_shulker_box light_gray_bed
            light_gray_shulker_box lime_bed lime_shulker_box lingering_potion magenta_bed magenta_shulker_box milk_bucket minecart
            mojang_banner_pattern mushroom_stew music_disc_11 music_disc_13 music_disc_blocks music_disc_cat music_disc_chirp music_disc_far
            music_disc_mall music_disc_mellohi music_disc_pigstep music_disc_stal music_disc_strad music_disc_wait music_disc_ward
            netherite_axe netherite_boots netherite_chestplate netherite_helmet netherite_hoe netherite_leggings netherite_pickaxe
            netherite_shovel netherite_sword oak_boat orange_bed orange_shulker_box piglin_banner_pattern pink_bed pink_shulker_box potion
            pufferfish_bucket purple_bed purple_shulker_box rabbit_stew red_bed red_shulker_box saddle salmon_bucket shears shield shulker_box
            skull_banner_pattern splash_potion spruce_boat stone_axe stone_hoe stone_pickaxe stone_shovel stone_sword suspicious_stew
            tnt_minecart totem_of_undying trident tropical_fish_bucket turtle_helmet water_bucket white_bed white_shulker_box wooden_axe
            wooden_hoe wooden_pickaxe wooden_shovel wooden_sword writable_book yellow_bed yellow_shulker_box
            """);
        Add(result, "1.16.5", 16, """
            acacia_sign armor_stand birch_sign black_banner blue_banner brown_banner bucket crimson_sign cyan_banner dark_oak_sign egg
            ender_pearl gray_banner green_banner honey_bottle jungle_sign light_blue_banner light_gray_banner lime_banner magenta_banner
            oak_sign orange_banner pink_banner purple_banner red_banner snowball spruce_sign warped_sign white_banner written_book
            yellow_banner
            """);
        Add(result, "1.16.5", 64, """
            acacia_button acacia_door acacia_fence acacia_fence_gate acacia_leaves acacia_log acacia_planks acacia_pressure_plate
            acacia_sapling acacia_slab acacia_stairs acacia_trapdoor acacia_wood activator_rail allium ancient_debris andesite andesite_slab
            andesite_stairs andesite_wall anvil apple arrow azure_bluet baked_potato bamboo barrel barrier basalt bat_spawn_egg beacon bedrock
            bee_nest bee_spawn_egg beef beehive beetroot beetroot_seeds bell birch_button birch_door birch_fence birch_fence_gate birch_leaves
            birch_log birch_planks birch_pressure_plate birch_sapling birch_slab birch_stairs birch_trapdoor birch_wood black_carpet
            black_concrete black_concrete_powder black_dye black_glazed_terracotta black_stained_glass black_stained_glass_pane
            black_terracotta black_wool blackstone blackstone_slab blackstone_stairs blackstone_wall blast_furnace blaze_powder blaze_rod
            blaze_spawn_egg blue_carpet blue_concrete blue_concrete_powder blue_dye blue_glazed_terracotta blue_ice blue_orchid
            blue_stained_glass blue_stained_glass_pane blue_terracotta blue_wool bone bone_block bone_meal book bookshelf bowl brain_coral
            brain_coral_block brain_coral_fan bread brewing_stand brick brick_slab brick_stairs brick_wall bricks brown_carpet brown_concrete
            brown_concrete_powder brown_dye brown_glazed_terracotta brown_mushroom brown_mushroom_block brown_stained_glass
            brown_stained_glass_pane brown_terracotta brown_wool bubble_coral bubble_coral_block bubble_coral_fan cactus campfire carrot
            cartography_table carved_pumpkin cat_spawn_egg cauldron cave_spider_spawn_egg chain chain_command_block charcoal chest chicken
            chicken_spawn_egg chipped_anvil chiseled_nether_bricks chiseled_polished_blackstone chiseled_quartz_block chiseled_red_sandstone
            chiseled_sandstone chiseled_stone_bricks chorus_flower chorus_fruit chorus_plant clay clay_ball clock coal coal_block coal_ore
            coarse_dirt cobblestone cobblestone_slab cobblestone_stairs cobblestone_wall cobweb cocoa_beans cod cod_spawn_egg command_block
            comparator compass composter conduit cooked_beef cooked_chicken cooked_cod cooked_mutton cooked_porkchop cooked_rabbit
            cooked_salmon cookie cornflower cow_spawn_egg cracked_nether_bricks cracked_polished_blackstone_bricks cracked_stone_bricks
            crafting_table creeper_head creeper_spawn_egg crimson_button crimson_door crimson_fence crimson_fence_gate crimson_fungus
            crimson_hyphae crimson_nylium crimson_planks crimson_pressure_plate crimson_roots crimson_slab crimson_stairs crimson_stem
            crimson_trapdoor crying_obsidian cut_red_sandstone cut_red_sandstone_slab cut_sandstone cut_sandstone_slab cyan_carpet
            cyan_concrete cyan_concrete_powder cyan_dye cyan_glazed_terracotta cyan_stained_glass cyan_stained_glass_pane cyan_terracotta
            cyan_wool damaged_anvil dandelion dark_oak_button dark_oak_door dark_oak_fence dark_oak_fence_gate dark_oak_leaves dark_oak_log
            dark_oak_planks dark_oak_pressure_plate dark_oak_sapling dark_oak_slab dark_oak_stairs dark_oak_trapdoor dark_oak_wood
            dark_prismarine dark_prismarine_slab dark_prismarine_stairs daylight_detector dead_brain_coral dead_brain_coral_block
            dead_brain_coral_fan dead_bubble_coral dead_bubble_coral_block dead_bubble_coral_fan dead_bush dead_fire_coral
            dead_fire_coral_block dead_fire_coral_fan dead_horn_coral dead_horn_coral_block dead_horn_coral_fan dead_tube_coral
            dead_tube_coral_block dead_tube_coral_fan detector_rail diamond diamond_block diamond_ore diorite diorite_slab diorite_stairs
            diorite_wall dirt dispenser dolphin_spawn_egg donkey_spawn_egg dragon_breath dragon_egg dragon_head dried_kelp dried_kelp_block
            dropper drowned_spawn_egg elder_guardian_spawn_egg emerald emerald_block emerald_ore enchanted_golden_apple enchanting_table
            end_crystal end_portal_frame end_rod end_stone end_stone_brick_slab end_stone_brick_stairs end_stone_brick_wall end_stone_bricks
            ender_chest ender_eye enderman_spawn_egg endermite_spawn_egg evoker_spawn_egg experience_bottle farmland feather
            fermented_spider_eye fern filled_map fire_charge fire_coral fire_coral_block fire_coral_fan firework_rocket firework_star
            fletching_table flint flower_pot fox_spawn_egg furnace ghast_spawn_egg ghast_tear gilded_blackstone glass glass_bottle glass_pane
            glistering_melon_slice glowstone glowstone_dust gold_block gold_ingot gold_nugget gold_ore golden_apple golden_carrot granite
            granite_slab granite_stairs granite_wall grass grass_block grass_path gravel gray_carpet gray_concrete gray_concrete_powder
            gray_dye gray_glazed_terracotta gray_stained_glass gray_stained_glass_pane gray_terracotta gray_wool green_carpet green_concrete
            green_concrete_powder green_dye green_glazed_terracotta green_stained_glass green_stained_glass_pane green_terracotta green_wool
            grindstone guardian_spawn_egg gunpowder hay_block heart_of_the_sea heavy_weighted_pressure_plate hoglin_spawn_egg honey_block
            honeycomb honeycomb_block hopper horn_coral horn_coral_block horn_coral_fan horse_spawn_egg husk_spawn_egg ice
            infested_chiseled_stone_bricks infested_cobblestone infested_cracked_stone_bricks infested_mossy_stone_bricks infested_stone
            infested_stone_bricks ink_sac iron_bars iron_block iron_door iron_ingot iron_nugget iron_ore iron_trapdoor item_frame
            jack_o_lantern jigsaw jukebox jungle_button jungle_door jungle_fence jungle_fence_gate jungle_leaves jungle_log jungle_planks
            jungle_pressure_plate jungle_sapling jungle_slab jungle_stairs jungle_trapdoor jungle_wood kelp ladder lantern lapis_block
            lapis_lazuli lapis_ore large_fern lead leather lectern lever light_blue_carpet light_blue_concrete light_blue_concrete_powder
            light_blue_dye light_blue_glazed_terracotta light_blue_stained_glass light_blue_stained_glass_pane light_blue_terracotta
            light_blue_wool light_gray_carpet light_gray_concrete light_gray_concrete_powder light_gray_dye light_gray_glazed_terracotta
            light_gray_stained_glass light_gray_stained_glass_pane light_gray_terracotta light_gray_wool light_weighted_pressure_plate lilac
            lily_of_the_valley lily_pad lime_carpet lime_concrete lime_concrete_powder lime_dye lime_glazed_terracotta lime_stained_glass
            lime_stained_glass_pane lime_terracotta lime_wool llama_spawn_egg lodestone loom magenta_carpet magenta_concrete
            magenta_concrete_powder magenta_dye magenta_glazed_terracotta magenta_stained_glass magenta_stained_glass_pane magenta_terracotta
            magenta_wool magma_block magma_cream magma_cube_spawn_egg map melon melon_seeds melon_slice mooshroom_spawn_egg mossy_cobblestone
            mossy_cobblestone_slab mossy_cobblestone_stairs mossy_cobblestone_wall mossy_stone_brick_slab mossy_stone_brick_stairs
            mossy_stone_brick_wall mossy_stone_bricks mule_spawn_egg mushroom_stem mutton mycelium name_tag nautilus_shell nether_brick
            nether_brick_fence nether_brick_slab nether_brick_stairs nether_brick_wall nether_bricks nether_gold_ore nether_quartz_ore
            nether_sprouts nether_star nether_wart nether_wart_block netherite_block netherite_ingot netherite_scrap netherrack note_block
            oak_button oak_door oak_fence oak_fence_gate oak_leaves oak_log oak_planks oak_pressure_plate oak_sapling oak_slab oak_stairs
            oak_trapdoor oak_wood observer obsidian ocelot_spawn_egg orange_carpet orange_concrete orange_concrete_powder orange_dye
            orange_glazed_terracotta orange_stained_glass orange_stained_glass_pane orange_terracotta orange_tulip orange_wool oxeye_daisy
            packed_ice painting panda_spawn_egg paper parrot_spawn_egg peony petrified_oak_slab phantom_membrane phantom_spawn_egg
            pig_spawn_egg piglin_brute_spawn_egg piglin_spawn_egg pillager_spawn_egg pink_carpet pink_concrete pink_concrete_powder pink_dye
            pink_glazed_terracotta pink_stained_glass pink_stained_glass_pane pink_terracotta pink_tulip pink_wool piston player_head podzol
            poisonous_potato polar_bear_spawn_egg polished_andesite polished_andesite_slab polished_andesite_stairs polished_basalt
            polished_blackstone polished_blackstone_brick_slab polished_blackstone_brick_stairs polished_blackstone_brick_wall
            polished_blackstone_bricks polished_blackstone_button polished_blackstone_pressure_plate polished_blackstone_slab
            polished_blackstone_stairs polished_blackstone_wall polished_diorite polished_diorite_slab polished_diorite_stairs
            polished_granite polished_granite_slab polished_granite_stairs popped_chorus_fruit poppy porkchop potato powered_rail prismarine
            prismarine_brick_slab prismarine_brick_stairs prismarine_bricks prismarine_crystals prismarine_shard prismarine_slab
            prismarine_stairs prismarine_wall pufferfish pufferfish_spawn_egg pumpkin pumpkin_pie pumpkin_seeds purple_carpet purple_concrete
            purple_concrete_powder purple_dye purple_glazed_terracotta purple_stained_glass purple_stained_glass_pane purple_terracotta
            purple_wool purpur_block purpur_pillar purpur_slab purpur_stairs quartz quartz_block quartz_bricks quartz_pillar quartz_slab
            quartz_stairs rabbit rabbit_foot rabbit_hide rabbit_spawn_egg rail ravager_spawn_egg red_carpet red_concrete red_concrete_powder
            red_dye red_glazed_terracotta red_mushroom red_mushroom_block red_nether_brick_slab red_nether_brick_stairs red_nether_brick_wall
            red_nether_bricks red_sand red_sandstone red_sandstone_slab red_sandstone_stairs red_sandstone_wall red_stained_glass
            red_stained_glass_pane red_terracotta red_tulip red_wool redstone redstone_block redstone_lamp redstone_ore redstone_torch
            repeater repeating_command_block respawn_anchor rose_bush rotten_flesh salmon salmon_spawn_egg sand sandstone sandstone_slab
            sandstone_stairs sandstone_wall scaffolding scute sea_lantern sea_pickle seagrass sheep_spawn_egg shroomlight shulker_shell
            shulker_spawn_egg silverfish_spawn_egg skeleton_horse_spawn_egg skeleton_skull skeleton_spawn_egg slime_ball slime_block
            slime_spawn_egg smithing_table smoker smooth_quartz smooth_quartz_slab smooth_quartz_stairs smooth_red_sandstone
            smooth_red_sandstone_slab smooth_red_sandstone_stairs smooth_sandstone smooth_sandstone_slab smooth_sandstone_stairs smooth_stone
            smooth_stone_slab snow snow_block soul_campfire soul_lantern soul_sand soul_soil soul_torch spawner spectral_arrow spider_eye
            spider_spawn_egg sponge spruce_button spruce_door spruce_fence spruce_fence_gate spruce_leaves spruce_log spruce_planks
            spruce_pressure_plate spruce_sapling spruce_slab spruce_stairs spruce_trapdoor spruce_wood squid_spawn_egg stick sticky_piston
            stone stone_brick_slab stone_brick_stairs stone_brick_wall stone_bricks stone_button stone_pressure_plate stone_slab stone_stairs
            stonecutter stray_spawn_egg strider_spawn_egg string stripped_acacia_log stripped_acacia_wood stripped_birch_log
            stripped_birch_wood stripped_crimson_hyphae stripped_crimson_stem stripped_dark_oak_log stripped_dark_oak_wood stripped_jungle_log
            stripped_jungle_wood stripped_oak_log stripped_oak_wood stripped_spruce_log stripped_spruce_wood stripped_warped_hyphae
            stripped_warped_stem structure_block structure_void sugar sugar_cane sunflower sweet_berries tall_grass target terracotta
            tipped_arrow tnt torch trader_llama_spawn_egg trapped_chest tripwire_hook tropical_fish tropical_fish_spawn_egg tube_coral
            tube_coral_block tube_coral_fan turtle_egg turtle_spawn_egg twisting_vines vex_spawn_egg villager_spawn_egg vindicator_spawn_egg
            vine wandering_trader_spawn_egg warped_button warped_door warped_fence warped_fence_gate warped_fungus warped_fungus_on_a_stick
            warped_hyphae warped_nylium warped_planks warped_pressure_plate warped_roots warped_slab warped_stairs warped_stem warped_trapdoor
            warped_wart_block weeping_vines wet_sponge wheat wheat_seeds white_carpet white_concrete white_concrete_powder white_dye
            white_glazed_terracotta white_stained_glass white_stained_glass_pane white_terracotta white_tulip white_wool witch_spawn_egg
            wither_rose wither_skeleton_skull wither_skeleton_spawn_egg wolf_spawn_egg yellow_carpet yellow_concrete yellow_concrete_powder
            yellow_dye yellow_glazed_terracotta yellow_stained_glass yellow_stained_glass_pane yellow_terracotta yellow_wool zoglin_spawn_egg
            zombie_head zombie_horse_spawn_egg zombie_spawn_egg zombie_villager_spawn_egg zombified_piglin_spawn_egg
            """);
        Add(result, "1.18.2", 1, """
            acacia_boat axolotl_bucket beetroot_soup birch_boat black_bed black_shulker_box blue_bed blue_shulker_box bow brown_bed
            brown_shulker_box bundle cake carrot_on_a_stick chainmail_boots chainmail_chestplate chainmail_helmet chainmail_leggings
            chest_minecart cod_bucket command_block_minecart creeper_banner_pattern crossbow cyan_bed cyan_shulker_box dark_oak_boat
            debug_stick diamond_axe diamond_boots diamond_chestplate diamond_helmet diamond_hoe diamond_horse_armor diamond_leggings
            diamond_pickaxe diamond_shovel diamond_sword elytra enchanted_book fishing_rod flint_and_steel flower_banner_pattern
            furnace_minecart globe_banner_pattern golden_axe golden_boots golden_chestplate golden_helmet golden_hoe golden_horse_armor
            golden_leggings golden_pickaxe golden_shovel golden_sword gray_bed gray_shulker_box green_bed green_shulker_box hopper_minecart
            iron_axe iron_boots iron_chestplate iron_helmet iron_hoe iron_horse_armor iron_leggings iron_pickaxe iron_shovel iron_sword
            jungle_boat knowledge_book lava_bucket leather_boots leather_chestplate leather_helmet leather_horse_armor leather_leggings
            light_blue_bed light_blue_shulker_box light_gray_bed light_gray_shulker_box lime_bed lime_shulker_box lingering_potion magenta_bed
            magenta_shulker_box milk_bucket minecart mojang_banner_pattern mushroom_stew music_disc_11 music_disc_13 music_disc_blocks
            music_disc_cat music_disc_chirp music_disc_far music_disc_mall music_disc_mellohi music_disc_otherside music_disc_pigstep
            music_disc_stal music_disc_strad music_disc_wait music_disc_ward netherite_axe netherite_boots netherite_chestplate
            netherite_helmet netherite_hoe netherite_leggings netherite_pickaxe netherite_shovel netherite_sword oak_boat orange_bed
            orange_shulker_box piglin_banner_pattern pink_bed pink_shulker_box potion powder_snow_bucket pufferfish_bucket purple_bed
            purple_shulker_box rabbit_stew red_bed red_shulker_box saddle salmon_bucket shears shield shulker_box skull_banner_pattern
            splash_potion spruce_boat spyglass stone_axe stone_hoe stone_pickaxe stone_shovel stone_sword suspicious_stew tnt_minecart
            totem_of_undying trident tropical_fish_bucket turtle_helmet water_bucket white_bed white_shulker_box wooden_axe wooden_hoe
            wooden_pickaxe wooden_shovel wooden_sword writable_book yellow_bed yellow_shulker_box
            """);
        Add(result, "1.18.2", 16, """
            acacia_sign armor_stand birch_sign black_banner blue_banner brown_banner bucket crimson_sign cyan_banner dark_oak_sign egg
            ender_pearl gray_banner green_banner honey_bottle jungle_sign light_blue_banner light_gray_banner lime_banner magenta_banner
            oak_sign orange_banner pink_banner purple_banner red_banner snowball spruce_sign warped_sign white_banner written_book
            yellow_banner
            """);
        Add(result, "1.18.2", 64, """
            acacia_button acacia_door acacia_fence acacia_fence_gate acacia_leaves acacia_log acacia_planks acacia_pressure_plate
            acacia_sapling acacia_slab acacia_stairs acacia_trapdoor acacia_wood activator_rail allium amethyst_block amethyst_cluster
            amethyst_shard ancient_debris andesite andesite_slab andesite_stairs andesite_wall anvil apple arrow axolotl_spawn_egg azalea
            azalea_leaves azure_bluet baked_potato bamboo barrel barrier basalt bat_spawn_egg beacon bedrock bee_nest bee_spawn_egg beef
            beehive beetroot beetroot_seeds bell big_dripleaf birch_button birch_door birch_fence birch_fence_gate birch_leaves birch_log
            birch_planks birch_pressure_plate birch_sapling birch_slab birch_stairs birch_trapdoor birch_wood black_candle black_carpet
            black_concrete black_concrete_powder black_dye black_glazed_terracotta black_stained_glass black_stained_glass_pane
            black_terracotta black_wool blackstone blackstone_slab blackstone_stairs blackstone_wall blast_furnace blaze_powder blaze_rod
            blaze_spawn_egg blue_candle blue_carpet blue_concrete blue_concrete_powder blue_dye blue_glazed_terracotta blue_ice blue_orchid
            blue_stained_glass blue_stained_glass_pane blue_terracotta blue_wool bone bone_block bone_meal book bookshelf bowl brain_coral
            brain_coral_block brain_coral_fan bread brewing_stand brick brick_slab brick_stairs brick_wall bricks brown_candle brown_carpet
            brown_concrete brown_concrete_powder brown_dye brown_glazed_terracotta brown_mushroom brown_mushroom_block brown_stained_glass
            brown_stained_glass_pane brown_terracotta brown_wool bubble_coral bubble_coral_block bubble_coral_fan budding_amethyst cactus
            calcite campfire candle carrot cartography_table carved_pumpkin cat_spawn_egg cauldron cave_spider_spawn_egg chain
            chain_command_block charcoal chest chicken chicken_spawn_egg chipped_anvil chiseled_deepslate chiseled_nether_bricks
            chiseled_polished_blackstone chiseled_quartz_block chiseled_red_sandstone chiseled_sandstone chiseled_stone_bricks chorus_flower
            chorus_fruit chorus_plant clay clay_ball clock coal coal_block coal_ore coarse_dirt cobbled_deepslate cobbled_deepslate_slab
            cobbled_deepslate_stairs cobbled_deepslate_wall cobblestone cobblestone_slab cobblestone_stairs cobblestone_wall cobweb
            cocoa_beans cod cod_spawn_egg command_block comparator compass composter conduit cooked_beef cooked_chicken cooked_cod
            cooked_mutton cooked_porkchop cooked_rabbit cooked_salmon cookie copper_block copper_ingot copper_ore cornflower cow_spawn_egg
            cracked_deepslate_bricks cracked_deepslate_tiles cracked_nether_bricks cracked_polished_blackstone_bricks cracked_stone_bricks
            crafting_table creeper_head creeper_spawn_egg crimson_button crimson_door crimson_fence crimson_fence_gate crimson_fungus
            crimson_hyphae crimson_nylium crimson_planks crimson_pressure_plate crimson_roots crimson_slab crimson_stairs crimson_stem
            crimson_trapdoor crying_obsidian cut_copper cut_copper_slab cut_copper_stairs cut_red_sandstone cut_red_sandstone_slab
            cut_sandstone cut_sandstone_slab cyan_candle cyan_carpet cyan_concrete cyan_concrete_powder cyan_dye cyan_glazed_terracotta
            cyan_stained_glass cyan_stained_glass_pane cyan_terracotta cyan_wool damaged_anvil dandelion dark_oak_button dark_oak_door
            dark_oak_fence dark_oak_fence_gate dark_oak_leaves dark_oak_log dark_oak_planks dark_oak_pressure_plate dark_oak_sapling
            dark_oak_slab dark_oak_stairs dark_oak_trapdoor dark_oak_wood dark_prismarine dark_prismarine_slab dark_prismarine_stairs
            daylight_detector dead_brain_coral dead_brain_coral_block dead_brain_coral_fan dead_bubble_coral dead_bubble_coral_block
            dead_bubble_coral_fan dead_bush dead_fire_coral dead_fire_coral_block dead_fire_coral_fan dead_horn_coral dead_horn_coral_block
            dead_horn_coral_fan dead_tube_coral dead_tube_coral_block dead_tube_coral_fan deepslate deepslate_brick_slab
            deepslate_brick_stairs deepslate_brick_wall deepslate_bricks deepslate_coal_ore deepslate_copper_ore deepslate_diamond_ore
            deepslate_emerald_ore deepslate_gold_ore deepslate_iron_ore deepslate_lapis_ore deepslate_redstone_ore deepslate_tile_slab
            deepslate_tile_stairs deepslate_tile_wall deepslate_tiles detector_rail diamond diamond_block diamond_ore diorite diorite_slab
            diorite_stairs diorite_wall dirt dirt_path dispenser dolphin_spawn_egg donkey_spawn_egg dragon_breath dragon_egg dragon_head
            dried_kelp dried_kelp_block dripstone_block dropper drowned_spawn_egg elder_guardian_spawn_egg emerald emerald_block emerald_ore
            enchanted_golden_apple enchanting_table end_crystal end_portal_frame end_rod end_stone end_stone_brick_slab end_stone_brick_stairs
            end_stone_brick_wall end_stone_bricks ender_chest ender_eye enderman_spawn_egg endermite_spawn_egg evoker_spawn_egg
            experience_bottle exposed_copper exposed_cut_copper exposed_cut_copper_slab exposed_cut_copper_stairs farmland feather
            fermented_spider_eye fern filled_map fire_charge fire_coral fire_coral_block fire_coral_fan firework_rocket firework_star
            fletching_table flint flower_pot flowering_azalea flowering_azalea_leaves fox_spawn_egg furnace ghast_spawn_egg ghast_tear
            gilded_blackstone glass glass_bottle glass_pane glistering_melon_slice glow_berries glow_ink_sac glow_item_frame glow_lichen
            glow_squid_spawn_egg glowstone glowstone_dust goat_spawn_egg gold_block gold_ingot gold_nugget gold_ore golden_apple golden_carrot
            granite granite_slab granite_stairs granite_wall grass grass_block gravel gray_candle gray_carpet gray_concrete
            gray_concrete_powder gray_dye gray_glazed_terracotta gray_stained_glass gray_stained_glass_pane gray_terracotta gray_wool
            green_candle green_carpet green_concrete green_concrete_powder green_dye green_glazed_terracotta green_stained_glass
            green_stained_glass_pane green_terracotta green_wool grindstone guardian_spawn_egg gunpowder hanging_roots hay_block
            heart_of_the_sea heavy_weighted_pressure_plate hoglin_spawn_egg honey_block honeycomb honeycomb_block hopper horn_coral
            horn_coral_block horn_coral_fan horse_spawn_egg husk_spawn_egg ice infested_chiseled_stone_bricks infested_cobblestone
            infested_cracked_stone_bricks infested_deepslate infested_mossy_stone_bricks infested_stone infested_stone_bricks ink_sac
            iron_bars iron_block iron_door iron_ingot iron_nugget iron_ore iron_trapdoor item_frame jack_o_lantern jigsaw jukebox
            jungle_button jungle_door jungle_fence jungle_fence_gate jungle_leaves jungle_log jungle_planks jungle_pressure_plate
            jungle_sapling jungle_slab jungle_stairs jungle_trapdoor jungle_wood kelp ladder lantern lapis_block lapis_lazuli lapis_ore
            large_amethyst_bud large_fern lead leather lectern lever light light_blue_candle light_blue_carpet light_blue_concrete
            light_blue_concrete_powder light_blue_dye light_blue_glazed_terracotta light_blue_stained_glass light_blue_stained_glass_pane
            light_blue_terracotta light_blue_wool light_gray_candle light_gray_carpet light_gray_concrete light_gray_concrete_powder
            light_gray_dye light_gray_glazed_terracotta light_gray_stained_glass light_gray_stained_glass_pane light_gray_terracotta
            light_gray_wool light_weighted_pressure_plate lightning_rod lilac lily_of_the_valley lily_pad lime_candle lime_carpet
            lime_concrete lime_concrete_powder lime_dye lime_glazed_terracotta lime_stained_glass lime_stained_glass_pane lime_terracotta
            lime_wool llama_spawn_egg lodestone loom magenta_candle magenta_carpet magenta_concrete magenta_concrete_powder magenta_dye
            magenta_glazed_terracotta magenta_stained_glass magenta_stained_glass_pane magenta_terracotta magenta_wool magma_block magma_cream
            magma_cube_spawn_egg map medium_amethyst_bud melon melon_seeds melon_slice mooshroom_spawn_egg moss_block moss_carpet
            mossy_cobblestone mossy_cobblestone_slab mossy_cobblestone_stairs mossy_cobblestone_wall mossy_stone_brick_slab
            mossy_stone_brick_stairs mossy_stone_brick_wall mossy_stone_bricks mule_spawn_egg mushroom_stem mutton mycelium name_tag
            nautilus_shell nether_brick nether_brick_fence nether_brick_slab nether_brick_stairs nether_brick_wall nether_bricks
            nether_gold_ore nether_quartz_ore nether_sprouts nether_star nether_wart nether_wart_block netherite_block netherite_ingot
            netherite_scrap netherrack note_block oak_button oak_door oak_fence oak_fence_gate oak_leaves oak_log oak_planks
            oak_pressure_plate oak_sapling oak_slab oak_stairs oak_trapdoor oak_wood observer obsidian ocelot_spawn_egg orange_candle
            orange_carpet orange_concrete orange_concrete_powder orange_dye orange_glazed_terracotta orange_stained_glass
            orange_stained_glass_pane orange_terracotta orange_tulip orange_wool oxeye_daisy oxidized_copper oxidized_cut_copper
            oxidized_cut_copper_slab oxidized_cut_copper_stairs packed_ice painting panda_spawn_egg paper parrot_spawn_egg peony
            petrified_oak_slab phantom_membrane phantom_spawn_egg pig_spawn_egg piglin_brute_spawn_egg piglin_spawn_egg pillager_spawn_egg
            pink_candle pink_carpet pink_concrete pink_concrete_powder pink_dye pink_glazed_terracotta pink_stained_glass
            pink_stained_glass_pane pink_terracotta pink_tulip pink_wool piston player_head podzol pointed_dripstone poisonous_potato
            polar_bear_spawn_egg polished_andesite polished_andesite_slab polished_andesite_stairs polished_basalt polished_blackstone
            polished_blackstone_brick_slab polished_blackstone_brick_stairs polished_blackstone_brick_wall polished_blackstone_bricks
            polished_blackstone_button polished_blackstone_pressure_plate polished_blackstone_slab polished_blackstone_stairs
            polished_blackstone_wall polished_deepslate polished_deepslate_slab polished_deepslate_stairs polished_deepslate_wall
            polished_diorite polished_diorite_slab polished_diorite_stairs polished_granite polished_granite_slab polished_granite_stairs
            popped_chorus_fruit poppy porkchop potato powered_rail prismarine prismarine_brick_slab prismarine_brick_stairs prismarine_bricks
            prismarine_crystals prismarine_shard prismarine_slab prismarine_stairs prismarine_wall pufferfish pufferfish_spawn_egg pumpkin
            pumpkin_pie pumpkin_seeds purple_candle purple_carpet purple_concrete purple_concrete_powder purple_dye purple_glazed_terracotta
            purple_stained_glass purple_stained_glass_pane purple_terracotta purple_wool purpur_block purpur_pillar purpur_slab purpur_stairs
            quartz quartz_block quartz_bricks quartz_pillar quartz_slab quartz_stairs rabbit rabbit_foot rabbit_hide rabbit_spawn_egg rail
            ravager_spawn_egg raw_copper raw_copper_block raw_gold raw_gold_block raw_iron raw_iron_block red_candle red_carpet red_concrete
            red_concrete_powder red_dye red_glazed_terracotta red_mushroom red_mushroom_block red_nether_brick_slab red_nether_brick_stairs
            red_nether_brick_wall red_nether_bricks red_sand red_sandstone red_sandstone_slab red_sandstone_stairs red_sandstone_wall
            red_stained_glass red_stained_glass_pane red_terracotta red_tulip red_wool redstone redstone_block redstone_lamp redstone_ore
            redstone_torch repeater repeating_command_block respawn_anchor rooted_dirt rose_bush rotten_flesh salmon salmon_spawn_egg sand
            sandstone sandstone_slab sandstone_stairs sandstone_wall scaffolding sculk_sensor scute sea_lantern sea_pickle seagrass
            sheep_spawn_egg shroomlight shulker_shell shulker_spawn_egg silverfish_spawn_egg skeleton_horse_spawn_egg skeleton_skull
            skeleton_spawn_egg slime_ball slime_block slime_spawn_egg small_amethyst_bud small_dripleaf smithing_table smoker smooth_basalt
            smooth_quartz smooth_quartz_slab smooth_quartz_stairs smooth_red_sandstone smooth_red_sandstone_slab smooth_red_sandstone_stairs
            smooth_sandstone smooth_sandstone_slab smooth_sandstone_stairs smooth_stone smooth_stone_slab snow snow_block soul_campfire
            soul_lantern soul_sand soul_soil soul_torch spawner spectral_arrow spider_eye spider_spawn_egg sponge spore_blossom spruce_button
            spruce_door spruce_fence spruce_fence_gate spruce_leaves spruce_log spruce_planks spruce_pressure_plate spruce_sapling spruce_slab
            spruce_stairs spruce_trapdoor spruce_wood squid_spawn_egg stick sticky_piston stone stone_brick_slab stone_brick_stairs
            stone_brick_wall stone_bricks stone_button stone_pressure_plate stone_slab stone_stairs stonecutter stray_spawn_egg
            strider_spawn_egg string stripped_acacia_log stripped_acacia_wood stripped_birch_log stripped_birch_wood stripped_crimson_hyphae
            stripped_crimson_stem stripped_dark_oak_log stripped_dark_oak_wood stripped_jungle_log stripped_jungle_wood stripped_oak_log
            stripped_oak_wood stripped_spruce_log stripped_spruce_wood stripped_warped_hyphae stripped_warped_stem structure_block
            structure_void sugar sugar_cane sunflower sweet_berries tall_grass target terracotta tinted_glass tipped_arrow tnt torch
            trader_llama_spawn_egg trapped_chest tripwire_hook tropical_fish tropical_fish_spawn_egg tube_coral tube_coral_block
            tube_coral_fan tuff turtle_egg turtle_spawn_egg twisting_vines vex_spawn_egg villager_spawn_egg vindicator_spawn_egg vine
            wandering_trader_spawn_egg warped_button warped_door warped_fence warped_fence_gate warped_fungus warped_fungus_on_a_stick
            warped_hyphae warped_nylium warped_planks warped_pressure_plate warped_roots warped_slab warped_stairs warped_stem warped_trapdoor
            warped_wart_block waxed_copper_block waxed_cut_copper waxed_cut_copper_slab waxed_cut_copper_stairs waxed_exposed_copper
            waxed_exposed_cut_copper waxed_exposed_cut_copper_slab waxed_exposed_cut_copper_stairs waxed_oxidized_copper
            waxed_oxidized_cut_copper waxed_oxidized_cut_copper_slab waxed_oxidized_cut_copper_stairs waxed_weathered_copper
            waxed_weathered_cut_copper waxed_weathered_cut_copper_slab waxed_weathered_cut_copper_stairs weathered_copper weathered_cut_copper
            weathered_cut_copper_slab weathered_cut_copper_stairs weeping_vines wet_sponge wheat wheat_seeds white_candle white_carpet
            white_concrete white_concrete_powder white_dye white_glazed_terracotta white_stained_glass white_stained_glass_pane
            white_terracotta white_tulip white_wool witch_spawn_egg wither_rose wither_skeleton_skull wither_skeleton_spawn_egg wolf_spawn_egg
            yellow_candle yellow_carpet yellow_concrete yellow_concrete_powder yellow_dye yellow_glazed_terracotta yellow_stained_glass
            yellow_stained_glass_pane yellow_terracotta yellow_wool zoglin_spawn_egg zombie_head zombie_horse_spawn_egg zombie_spawn_egg
            zombie_villager_spawn_egg zombified_piglin_spawn_egg
            """);
        Add(result, "1.20.1", 1, """
            acacia_boat acacia_chest_boat axolotl_bucket bamboo_chest_raft bamboo_raft beetroot_soup birch_boat birch_chest_boat black_bed
            black_shulker_box blue_bed blue_shulker_box bow brown_bed brown_shulker_box brush bundle cake carrot_on_a_stick chainmail_boots
            chainmail_chestplate chainmail_helmet chainmail_leggings cherry_boat cherry_chest_boat chest_minecart cod_bucket
            command_block_minecart creeper_banner_pattern crossbow cyan_bed cyan_shulker_box dark_oak_boat dark_oak_chest_boat debug_stick
            decorated_pot diamond_axe diamond_boots diamond_chestplate diamond_helmet diamond_hoe diamond_horse_armor diamond_leggings
            diamond_pickaxe diamond_shovel diamond_sword elytra enchanted_book fishing_rod flint_and_steel flower_banner_pattern
            furnace_minecart globe_banner_pattern goat_horn golden_axe golden_boots golden_chestplate golden_helmet golden_hoe
            golden_horse_armor golden_leggings golden_pickaxe golden_shovel golden_sword gray_bed gray_shulker_box green_bed green_shulker_box
            hopper_minecart iron_axe iron_boots iron_chestplate iron_helmet iron_hoe iron_horse_armor iron_leggings iron_pickaxe iron_shovel
            iron_sword jungle_boat jungle_chest_boat knowledge_book lava_bucket leather_boots leather_chestplate leather_helmet
            leather_horse_armor leather_leggings light_blue_bed light_blue_shulker_box light_gray_bed light_gray_shulker_box lime_bed
            lime_shulker_box lingering_potion magenta_bed magenta_shulker_box mangrove_boat mangrove_chest_boat milk_bucket minecart
            mojang_banner_pattern mushroom_stew music_disc_11 music_disc_13 music_disc_5 music_disc_blocks music_disc_cat music_disc_chirp
            music_disc_far music_disc_mall music_disc_mellohi music_disc_otherside music_disc_pigstep music_disc_relic music_disc_stal
            music_disc_strad music_disc_wait music_disc_ward netherite_axe netherite_boots netherite_chestplate netherite_helmet netherite_hoe
            netherite_leggings netherite_pickaxe netherite_shovel netherite_sword oak_boat oak_chest_boat orange_bed orange_shulker_box
            piglin_banner_pattern pink_bed pink_shulker_box potion powder_snow_bucket pufferfish_bucket purple_bed purple_shulker_box
            rabbit_stew red_bed red_shulker_box saddle salmon_bucket shears shield shulker_box skull_banner_pattern splash_potion spruce_boat
            spruce_chest_boat spyglass stone_axe stone_hoe stone_pickaxe stone_shovel stone_sword suspicious_stew tadpole_bucket tnt_minecart
            totem_of_undying trident tropical_fish_bucket turtle_helmet warped_fungus_on_a_stick water_bucket white_bed white_shulker_box
            wooden_axe wooden_hoe wooden_pickaxe wooden_shovel wooden_sword writable_book yellow_bed yellow_shulker_box
            """);
        Add(result, "1.20.1", 16, """
            acacia_hanging_sign acacia_sign armor_stand bamboo_hanging_sign bamboo_sign birch_hanging_sign birch_sign black_banner blue_banner
            brown_banner bucket cherry_hanging_sign cherry_sign crimson_hanging_sign crimson_sign cyan_banner dark_oak_hanging_sign
            dark_oak_sign egg ender_pearl gray_banner green_banner honey_bottle jungle_hanging_sign jungle_sign light_blue_banner
            light_gray_banner lime_banner magenta_banner mangrove_hanging_sign mangrove_sign oak_hanging_sign oak_sign orange_banner
            pink_banner purple_banner red_banner snowball spruce_hanging_sign spruce_sign warped_hanging_sign warped_sign white_banner
            written_book yellow_banner
            """);
        Add(result, "1.20.1", 64, """
            acacia_button acacia_door acacia_fence acacia_fence_gate acacia_leaves acacia_log acacia_planks acacia_pressure_plate
            acacia_sapling acacia_slab acacia_stairs acacia_trapdoor acacia_wood activator_rail allay_spawn_egg allium amethyst_block
            amethyst_cluster amethyst_shard ancient_debris andesite andesite_slab andesite_stairs andesite_wall angler_pottery_sherd anvil
            apple archer_pottery_sherd arms_up_pottery_sherd arrow axolotl_spawn_egg azalea azalea_leaves azure_bluet baked_potato bamboo
            bamboo_block bamboo_button bamboo_door bamboo_fence bamboo_fence_gate bamboo_mosaic bamboo_mosaic_slab bamboo_mosaic_stairs
            bamboo_planks bamboo_pressure_plate bamboo_slab bamboo_stairs bamboo_trapdoor barrel barrier basalt bat_spawn_egg beacon bedrock
            bee_nest bee_spawn_egg beef beehive beetroot beetroot_seeds bell big_dripleaf birch_button birch_door birch_fence birch_fence_gate
            birch_leaves birch_log birch_planks birch_pressure_plate birch_sapling birch_slab birch_stairs birch_trapdoor birch_wood
            black_candle black_carpet black_concrete black_concrete_powder black_dye black_glazed_terracotta black_stained_glass
            black_stained_glass_pane black_terracotta black_wool blackstone blackstone_slab blackstone_stairs blackstone_wall
            blade_pottery_sherd blast_furnace blaze_powder blaze_rod blaze_spawn_egg blue_candle blue_carpet blue_concrete
            blue_concrete_powder blue_dye blue_glazed_terracotta blue_ice blue_orchid blue_stained_glass blue_stained_glass_pane
            blue_terracotta blue_wool bone bone_block bone_meal book bookshelf bowl brain_coral brain_coral_block brain_coral_fan bread
            brewer_pottery_sherd brewing_stand brick brick_slab brick_stairs brick_wall bricks brown_candle brown_carpet brown_concrete
            brown_concrete_powder brown_dye brown_glazed_terracotta brown_mushroom brown_mushroom_block brown_stained_glass
            brown_stained_glass_pane brown_terracotta brown_wool bubble_coral bubble_coral_block bubble_coral_fan budding_amethyst
            burn_pottery_sherd cactus calcite calibrated_sculk_sensor camel_spawn_egg campfire candle carrot cartography_table carved_pumpkin
            cat_spawn_egg cauldron cave_spider_spawn_egg chain chain_command_block charcoal cherry_button cherry_door cherry_fence
            cherry_fence_gate cherry_leaves cherry_log cherry_planks cherry_pressure_plate cherry_sapling cherry_slab cherry_stairs
            cherry_trapdoor cherry_wood chest chicken chicken_spawn_egg chipped_anvil chiseled_bookshelf chiseled_deepslate
            chiseled_nether_bricks chiseled_polished_blackstone chiseled_quartz_block chiseled_red_sandstone chiseled_sandstone
            chiseled_stone_bricks chorus_flower chorus_fruit chorus_plant clay clay_ball clock coal coal_block coal_ore coarse_dirt
            coast_armor_trim_smithing_template cobbled_deepslate cobbled_deepslate_slab cobbled_deepslate_stairs cobbled_deepslate_wall
            cobblestone cobblestone_slab cobblestone_stairs cobblestone_wall cobweb cocoa_beans cod cod_spawn_egg command_block comparator
            compass composter conduit cooked_beef cooked_chicken cooked_cod cooked_mutton cooked_porkchop cooked_rabbit cooked_salmon cookie
            copper_block copper_ingot copper_ore cornflower cow_spawn_egg cracked_deepslate_bricks cracked_deepslate_tiles
            cracked_nether_bricks cracked_polished_blackstone_bricks cracked_stone_bricks crafting_table creeper_head creeper_spawn_egg
            crimson_button crimson_door crimson_fence crimson_fence_gate crimson_fungus crimson_hyphae crimson_nylium crimson_planks
            crimson_pressure_plate crimson_roots crimson_slab crimson_stairs crimson_stem crimson_trapdoor crying_obsidian cut_copper
            cut_copper_slab cut_copper_stairs cut_red_sandstone cut_red_sandstone_slab cut_sandstone cut_sandstone_slab cyan_candle
            cyan_carpet cyan_concrete cyan_concrete_powder cyan_dye cyan_glazed_terracotta cyan_stained_glass cyan_stained_glass_pane
            cyan_terracotta cyan_wool damaged_anvil dandelion danger_pottery_sherd dark_oak_button dark_oak_door dark_oak_fence
            dark_oak_fence_gate dark_oak_leaves dark_oak_log dark_oak_planks dark_oak_pressure_plate dark_oak_sapling dark_oak_slab
            dark_oak_stairs dark_oak_trapdoor dark_oak_wood dark_prismarine dark_prismarine_slab dark_prismarine_stairs daylight_detector
            dead_brain_coral dead_brain_coral_block dead_brain_coral_fan dead_bubble_coral dead_bubble_coral_block dead_bubble_coral_fan
            dead_bush dead_fire_coral dead_fire_coral_block dead_fire_coral_fan dead_horn_coral dead_horn_coral_block dead_horn_coral_fan
            dead_tube_coral dead_tube_coral_block dead_tube_coral_fan deepslate deepslate_brick_slab deepslate_brick_stairs
            deepslate_brick_wall deepslate_bricks deepslate_coal_ore deepslate_copper_ore deepslate_diamond_ore deepslate_emerald_ore
            deepslate_gold_ore deepslate_iron_ore deepslate_lapis_ore deepslate_redstone_ore deepslate_tile_slab deepslate_tile_stairs
            deepslate_tile_wall deepslate_tiles detector_rail diamond diamond_block diamond_ore diorite diorite_slab diorite_stairs
            diorite_wall dirt dirt_path disc_fragment_5 dispenser dolphin_spawn_egg donkey_spawn_egg dragon_breath dragon_egg dragon_head
            dried_kelp dried_kelp_block dripstone_block dropper drowned_spawn_egg dune_armor_trim_smithing_template echo_shard
            elder_guardian_spawn_egg emerald emerald_block emerald_ore enchanted_golden_apple enchanting_table end_crystal end_portal_frame
            end_rod end_stone end_stone_brick_slab end_stone_brick_stairs end_stone_brick_wall end_stone_bricks ender_chest
            ender_dragon_spawn_egg ender_eye enderman_spawn_egg endermite_spawn_egg evoker_spawn_egg experience_bottle explorer_pottery_sherd
            exposed_copper exposed_cut_copper exposed_cut_copper_slab exposed_cut_copper_stairs eye_armor_trim_smithing_template farmland
            feather fermented_spider_eye fern filled_map fire_charge fire_coral fire_coral_block fire_coral_fan firework_rocket firework_star
            fletching_table flint flower_pot flowering_azalea flowering_azalea_leaves fox_spawn_egg friend_pottery_sherd frog_spawn_egg
            frogspawn furnace ghast_spawn_egg ghast_tear gilded_blackstone glass glass_bottle glass_pane glistering_melon_slice glow_berries
            glow_ink_sac glow_item_frame glow_lichen glow_squid_spawn_egg glowstone glowstone_dust goat_spawn_egg gold_block gold_ingot
            gold_nugget gold_ore golden_apple golden_carrot granite granite_slab granite_stairs granite_wall grass grass_block gravel
            gray_candle gray_carpet gray_concrete gray_concrete_powder gray_dye gray_glazed_terracotta gray_stained_glass
            gray_stained_glass_pane gray_terracotta gray_wool green_candle green_carpet green_concrete green_concrete_powder green_dye
            green_glazed_terracotta green_stained_glass green_stained_glass_pane green_terracotta green_wool grindstone guardian_spawn_egg
            gunpowder hanging_roots hay_block heart_of_the_sea heart_pottery_sherd heartbreak_pottery_sherd heavy_weighted_pressure_plate
            hoglin_spawn_egg honey_block honeycomb honeycomb_block hopper horn_coral horn_coral_block horn_coral_fan horse_spawn_egg
            host_armor_trim_smithing_template howl_pottery_sherd husk_spawn_egg ice infested_chiseled_stone_bricks infested_cobblestone
            infested_cracked_stone_bricks infested_deepslate infested_mossy_stone_bricks infested_stone infested_stone_bricks ink_sac
            iron_bars iron_block iron_door iron_golem_spawn_egg iron_ingot iron_nugget iron_ore iron_trapdoor item_frame jack_o_lantern jigsaw
            jukebox jungle_button jungle_door jungle_fence jungle_fence_gate jungle_leaves jungle_log jungle_planks jungle_pressure_plate
            jungle_sapling jungle_slab jungle_stairs jungle_trapdoor jungle_wood kelp ladder lantern lapis_block lapis_lazuli lapis_ore
            large_amethyst_bud large_fern lead leather lectern lever light light_blue_candle light_blue_carpet light_blue_concrete
            light_blue_concrete_powder light_blue_dye light_blue_glazed_terracotta light_blue_stained_glass light_blue_stained_glass_pane
            light_blue_terracotta light_blue_wool light_gray_candle light_gray_carpet light_gray_concrete light_gray_concrete_powder
            light_gray_dye light_gray_glazed_terracotta light_gray_stained_glass light_gray_stained_glass_pane light_gray_terracotta
            light_gray_wool light_weighted_pressure_plate lightning_rod lilac lily_of_the_valley lily_pad lime_candle lime_carpet
            lime_concrete lime_concrete_powder lime_dye lime_glazed_terracotta lime_stained_glass lime_stained_glass_pane lime_terracotta
            lime_wool llama_spawn_egg lodestone loom magenta_candle magenta_carpet magenta_concrete magenta_concrete_powder magenta_dye
            magenta_glazed_terracotta magenta_stained_glass magenta_stained_glass_pane magenta_terracotta magenta_wool magma_block magma_cream
            magma_cube_spawn_egg mangrove_button mangrove_door mangrove_fence mangrove_fence_gate mangrove_leaves mangrove_log mangrove_planks
            mangrove_pressure_plate mangrove_propagule mangrove_roots mangrove_slab mangrove_stairs mangrove_trapdoor mangrove_wood map
            medium_amethyst_bud melon melon_seeds melon_slice miner_pottery_sherd mooshroom_spawn_egg moss_block moss_carpet mossy_cobblestone
            mossy_cobblestone_slab mossy_cobblestone_stairs mossy_cobblestone_wall mossy_stone_brick_slab mossy_stone_brick_stairs
            mossy_stone_brick_wall mossy_stone_bricks mourner_pottery_sherd mud mud_brick_slab mud_brick_stairs mud_brick_wall mud_bricks
            muddy_mangrove_roots mule_spawn_egg mushroom_stem mutton mycelium name_tag nautilus_shell nether_brick nether_brick_fence
            nether_brick_slab nether_brick_stairs nether_brick_wall nether_bricks nether_gold_ore nether_quartz_ore nether_sprouts nether_star
            nether_wart nether_wart_block netherite_block netherite_ingot netherite_scrap netherite_upgrade_smithing_template netherrack
            note_block oak_button oak_door oak_fence oak_fence_gate oak_leaves oak_log oak_planks oak_pressure_plate oak_sapling oak_slab
            oak_stairs oak_trapdoor oak_wood observer obsidian ocelot_spawn_egg ochre_froglight orange_candle orange_carpet orange_concrete
            orange_concrete_powder orange_dye orange_glazed_terracotta orange_stained_glass orange_stained_glass_pane orange_terracotta
            orange_tulip orange_wool oxeye_daisy oxidized_copper oxidized_cut_copper oxidized_cut_copper_slab oxidized_cut_copper_stairs
            packed_ice packed_mud painting panda_spawn_egg paper parrot_spawn_egg pearlescent_froglight peony petrified_oak_slab
            phantom_membrane phantom_spawn_egg pig_spawn_egg piglin_brute_spawn_egg piglin_head piglin_spawn_egg pillager_spawn_egg
            pink_candle pink_carpet pink_concrete pink_concrete_powder pink_dye pink_glazed_terracotta pink_petals pink_stained_glass
            pink_stained_glass_pane pink_terracotta pink_tulip pink_wool piston pitcher_plant pitcher_pod player_head plenty_pottery_sherd
            podzol pointed_dripstone poisonous_potato polar_bear_spawn_egg polished_andesite polished_andesite_slab polished_andesite_stairs
            polished_basalt polished_blackstone polished_blackstone_brick_slab polished_blackstone_brick_stairs polished_blackstone_brick_wall
            polished_blackstone_bricks polished_blackstone_button polished_blackstone_pressure_plate polished_blackstone_slab
            polished_blackstone_stairs polished_blackstone_wall polished_deepslate polished_deepslate_slab polished_deepslate_stairs
            polished_deepslate_wall polished_diorite polished_diorite_slab polished_diorite_stairs polished_granite polished_granite_slab
            polished_granite_stairs popped_chorus_fruit poppy porkchop potato powered_rail prismarine prismarine_brick_slab
            prismarine_brick_stairs prismarine_bricks prismarine_crystals prismarine_shard prismarine_slab prismarine_stairs prismarine_wall
            prize_pottery_sherd pufferfish pufferfish_spawn_egg pumpkin pumpkin_pie pumpkin_seeds purple_candle purple_carpet purple_concrete
            purple_concrete_powder purple_dye purple_glazed_terracotta purple_stained_glass purple_stained_glass_pane purple_terracotta
            purple_wool purpur_block purpur_pillar purpur_slab purpur_stairs quartz quartz_block quartz_bricks quartz_pillar quartz_slab
            quartz_stairs rabbit rabbit_foot rabbit_hide rabbit_spawn_egg rail raiser_armor_trim_smithing_template ravager_spawn_egg
            raw_copper raw_copper_block raw_gold raw_gold_block raw_iron raw_iron_block recovery_compass red_candle red_carpet red_concrete
            red_concrete_powder red_dye red_glazed_terracotta red_mushroom red_mushroom_block red_nether_brick_slab red_nether_brick_stairs
            red_nether_brick_wall red_nether_bricks red_sand red_sandstone red_sandstone_slab red_sandstone_stairs red_sandstone_wall
            red_stained_glass red_stained_glass_pane red_terracotta red_tulip red_wool redstone redstone_block redstone_lamp redstone_ore
            redstone_torch reinforced_deepslate repeater repeating_command_block respawn_anchor rib_armor_trim_smithing_template rooted_dirt
            rose_bush rotten_flesh salmon salmon_spawn_egg sand sandstone sandstone_slab sandstone_stairs sandstone_wall scaffolding sculk
            sculk_catalyst sculk_sensor sculk_shrieker sculk_vein scute sea_lantern sea_pickle seagrass sentry_armor_trim_smithing_template
            shaper_armor_trim_smithing_template sheaf_pottery_sherd sheep_spawn_egg shelter_pottery_sherd shroomlight shulker_shell
            shulker_spawn_egg silence_armor_trim_smithing_template silverfish_spawn_egg skeleton_horse_spawn_egg skeleton_skull
            skeleton_spawn_egg skull_pottery_sherd slime_ball slime_block slime_spawn_egg small_amethyst_bud small_dripleaf smithing_table
            smoker smooth_basalt smooth_quartz smooth_quartz_slab smooth_quartz_stairs smooth_red_sandstone smooth_red_sandstone_slab
            smooth_red_sandstone_stairs smooth_sandstone smooth_sandstone_slab smooth_sandstone_stairs smooth_stone smooth_stone_slab
            sniffer_egg sniffer_spawn_egg snort_pottery_sherd snout_armor_trim_smithing_template snow snow_block snow_golem_spawn_egg
            soul_campfire soul_lantern soul_sand soul_soil soul_torch spawner spectral_arrow spider_eye spider_spawn_egg
            spire_armor_trim_smithing_template sponge spore_blossom spruce_button spruce_door spruce_fence spruce_fence_gate spruce_leaves
            spruce_log spruce_planks spruce_pressure_plate spruce_sapling spruce_slab spruce_stairs spruce_trapdoor spruce_wood
            squid_spawn_egg stick sticky_piston stone stone_brick_slab stone_brick_stairs stone_brick_wall stone_bricks stone_button
            stone_pressure_plate stone_slab stone_stairs stonecutter stray_spawn_egg strider_spawn_egg string stripped_acacia_log
            stripped_acacia_wood stripped_bamboo_block stripped_birch_log stripped_birch_wood stripped_cherry_log stripped_cherry_wood
            stripped_crimson_hyphae stripped_crimson_stem stripped_dark_oak_log stripped_dark_oak_wood stripped_jungle_log
            stripped_jungle_wood stripped_mangrove_log stripped_mangrove_wood stripped_oak_log stripped_oak_wood stripped_spruce_log
            stripped_spruce_wood stripped_warped_hyphae stripped_warped_stem structure_block structure_void sugar sugar_cane sunflower
            suspicious_gravel suspicious_sand sweet_berries tadpole_spawn_egg tall_grass target terracotta tide_armor_trim_smithing_template
            tinted_glass tipped_arrow tnt torch torchflower torchflower_seeds trader_llama_spawn_egg trapped_chest tripwire_hook tropical_fish
            tropical_fish_spawn_egg tube_coral tube_coral_block tube_coral_fan tuff turtle_egg turtle_spawn_egg twisting_vines
            verdant_froglight vex_armor_trim_smithing_template vex_spawn_egg villager_spawn_egg vindicator_spawn_egg vine
            wandering_trader_spawn_egg ward_armor_trim_smithing_template warden_spawn_egg warped_button warped_door warped_fence
            warped_fence_gate warped_fungus warped_hyphae warped_nylium warped_planks warped_pressure_plate warped_roots warped_slab
            warped_stairs warped_stem warped_trapdoor warped_wart_block waxed_copper_block waxed_cut_copper waxed_cut_copper_slab
            waxed_cut_copper_stairs waxed_exposed_copper waxed_exposed_cut_copper waxed_exposed_cut_copper_slab
            waxed_exposed_cut_copper_stairs waxed_oxidized_copper waxed_oxidized_cut_copper waxed_oxidized_cut_copper_slab
            waxed_oxidized_cut_copper_stairs waxed_weathered_copper waxed_weathered_cut_copper waxed_weathered_cut_copper_slab
            waxed_weathered_cut_copper_stairs wayfinder_armor_trim_smithing_template weathered_copper weathered_cut_copper
            weathered_cut_copper_slab weathered_cut_copper_stairs weeping_vines wet_sponge wheat wheat_seeds white_candle white_carpet
            white_concrete white_concrete_powder white_dye white_glazed_terracotta white_stained_glass white_stained_glass_pane
            white_terracotta white_tulip white_wool wild_armor_trim_smithing_template witch_spawn_egg wither_rose wither_skeleton_skull
            wither_skeleton_spawn_egg wither_spawn_egg wolf_spawn_egg yellow_candle yellow_carpet yellow_concrete yellow_concrete_powder
            yellow_dye yellow_glazed_terracotta yellow_stained_glass yellow_stained_glass_pane yellow_terracotta yellow_wool zoglin_spawn_egg
            zombie_head zombie_horse_spawn_egg zombie_spawn_egg zombie_villager_spawn_egg zombified_piglin_spawn_egg
            """);
        Add(result, "1.21.1", 1, """
            acacia_boat acacia_chest_boat axolotl_bucket bamboo_chest_raft bamboo_raft beetroot_soup birch_boat birch_chest_boat black_bed
            black_shulker_box blue_bed blue_shulker_box bow brown_bed brown_shulker_box brush bundle cake carrot_on_a_stick chainmail_boots
            chainmail_chestplate chainmail_helmet chainmail_leggings cherry_boat cherry_chest_boat chest_minecart cod_bucket
            command_block_minecart creeper_banner_pattern crossbow cyan_bed cyan_shulker_box dark_oak_boat dark_oak_chest_boat debug_stick
            diamond_axe diamond_boots diamond_chestplate diamond_helmet diamond_hoe diamond_horse_armor diamond_leggings diamond_pickaxe
            diamond_shovel diamond_sword elytra enchanted_book fishing_rod flint_and_steel flow_banner_pattern flower_banner_pattern
            furnace_minecart globe_banner_pattern goat_horn golden_axe golden_boots golden_chestplate golden_helmet golden_hoe
            golden_horse_armor golden_leggings golden_pickaxe golden_shovel golden_sword gray_bed gray_shulker_box green_bed green_shulker_box
            guster_banner_pattern hopper_minecart iron_axe iron_boots iron_chestplate iron_helmet iron_hoe iron_horse_armor iron_leggings
            iron_pickaxe iron_shovel iron_sword jungle_boat jungle_chest_boat knowledge_book lava_bucket leather_boots leather_chestplate
            leather_helmet leather_horse_armor leather_leggings light_blue_bed light_blue_shulker_box light_gray_bed light_gray_shulker_box
            lime_bed lime_shulker_box lingering_potion mace magenta_bed magenta_shulker_box mangrove_boat mangrove_chest_boat milk_bucket
            minecart mojang_banner_pattern mushroom_stew music_disc_11 music_disc_13 music_disc_5 music_disc_blocks music_disc_cat
            music_disc_chirp music_disc_creator music_disc_creator_music_box music_disc_far music_disc_mall music_disc_mellohi
            music_disc_otherside music_disc_pigstep music_disc_precipice music_disc_relic music_disc_stal music_disc_strad music_disc_wait
            music_disc_ward netherite_axe netherite_boots netherite_chestplate netherite_helmet netherite_hoe netherite_leggings
            netherite_pickaxe netherite_shovel netherite_sword oak_boat oak_chest_boat orange_bed orange_shulker_box piglin_banner_pattern
            pink_bed pink_shulker_box potion powder_snow_bucket pufferfish_bucket purple_bed purple_shulker_box rabbit_stew red_bed
            red_shulker_box saddle salmon_bucket shears shield shulker_box skull_banner_pattern splash_potion spruce_boat spruce_chest_boat
            spyglass stone_axe stone_hoe stone_pickaxe stone_shovel stone_sword suspicious_stew tadpole_bucket tnt_minecart totem_of_undying
            trident tropical_fish_bucket turtle_helmet warped_fungus_on_a_stick water_bucket white_bed white_shulker_box wolf_armor wooden_axe
            wooden_hoe wooden_pickaxe wooden_shovel wooden_sword writable_book yellow_bed yellow_shulker_box
            """);
        Add(result, "1.21.1", 16, """
            acacia_hanging_sign acacia_sign armor_stand bamboo_hanging_sign bamboo_sign birch_hanging_sign birch_sign black_banner blue_banner
            brown_banner bucket cherry_hanging_sign cherry_sign crimson_hanging_sign crimson_sign cyan_banner dark_oak_hanging_sign
            dark_oak_sign egg ender_pearl gray_banner green_banner honey_bottle jungle_hanging_sign jungle_sign light_blue_banner
            light_gray_banner lime_banner magenta_banner mangrove_hanging_sign mangrove_sign oak_hanging_sign oak_sign orange_banner
            pink_banner purple_banner red_banner snowball spruce_hanging_sign spruce_sign warped_hanging_sign warped_sign white_banner
            written_book yellow_banner
            """);
        Add(result, "1.21.1", 64, """
            acacia_button acacia_door acacia_fence acacia_fence_gate acacia_leaves acacia_log acacia_planks acacia_pressure_plate
            acacia_sapling acacia_slab acacia_stairs acacia_trapdoor acacia_wood activator_rail allay_spawn_egg allium amethyst_block
            amethyst_cluster amethyst_shard ancient_debris andesite andesite_slab andesite_stairs andesite_wall angler_pottery_sherd anvil
            apple archer_pottery_sherd armadillo_scute armadillo_spawn_egg arms_up_pottery_sherd arrow axolotl_spawn_egg azalea azalea_leaves
            azure_bluet baked_potato bamboo bamboo_block bamboo_button bamboo_door bamboo_fence bamboo_fence_gate bamboo_mosaic
            bamboo_mosaic_slab bamboo_mosaic_stairs bamboo_planks bamboo_pressure_plate bamboo_slab bamboo_stairs bamboo_trapdoor barrel
            barrier basalt bat_spawn_egg beacon bedrock bee_nest bee_spawn_egg beef beehive beetroot beetroot_seeds bell big_dripleaf
            birch_button birch_door birch_fence birch_fence_gate birch_leaves birch_log birch_planks birch_pressure_plate birch_sapling
            birch_slab birch_stairs birch_trapdoor birch_wood black_candle black_carpet black_concrete black_concrete_powder black_dye
            black_glazed_terracotta black_stained_glass black_stained_glass_pane black_terracotta black_wool blackstone blackstone_slab
            blackstone_stairs blackstone_wall blade_pottery_sherd blast_furnace blaze_powder blaze_rod blaze_spawn_egg blue_candle blue_carpet
            blue_concrete blue_concrete_powder blue_dye blue_glazed_terracotta blue_ice blue_orchid blue_stained_glass blue_stained_glass_pane
            blue_terracotta blue_wool bogged_spawn_egg bolt_armor_trim_smithing_template bone bone_block bone_meal book bookshelf bowl
            brain_coral brain_coral_block brain_coral_fan bread breeze_rod breeze_spawn_egg brewer_pottery_sherd brewing_stand brick
            brick_slab brick_stairs brick_wall bricks brown_candle brown_carpet brown_concrete brown_concrete_powder brown_dye
            brown_glazed_terracotta brown_mushroom brown_mushroom_block brown_stained_glass brown_stained_glass_pane brown_terracotta
            brown_wool bubble_coral bubble_coral_block bubble_coral_fan budding_amethyst burn_pottery_sherd cactus calcite
            calibrated_sculk_sensor camel_spawn_egg campfire candle carrot cartography_table carved_pumpkin cat_spawn_egg cauldron
            cave_spider_spawn_egg chain chain_command_block charcoal cherry_button cherry_door cherry_fence cherry_fence_gate cherry_leaves
            cherry_log cherry_planks cherry_pressure_plate cherry_sapling cherry_slab cherry_stairs cherry_trapdoor cherry_wood chest chicken
            chicken_spawn_egg chipped_anvil chiseled_bookshelf chiseled_copper chiseled_deepslate chiseled_nether_bricks
            chiseled_polished_blackstone chiseled_quartz_block chiseled_red_sandstone chiseled_sandstone chiseled_stone_bricks chiseled_tuff
            chiseled_tuff_bricks chorus_flower chorus_fruit chorus_plant clay clay_ball clock coal coal_block coal_ore coarse_dirt
            coast_armor_trim_smithing_template cobbled_deepslate cobbled_deepslate_slab cobbled_deepslate_stairs cobbled_deepslate_wall
            cobblestone cobblestone_slab cobblestone_stairs cobblestone_wall cobweb cocoa_beans cod cod_spawn_egg command_block comparator
            compass composter conduit cooked_beef cooked_chicken cooked_cod cooked_mutton cooked_porkchop cooked_rabbit cooked_salmon cookie
            copper_block copper_bulb copper_door copper_grate copper_ingot copper_ore copper_trapdoor cornflower cow_spawn_egg
            cracked_deepslate_bricks cracked_deepslate_tiles cracked_nether_bricks cracked_polished_blackstone_bricks cracked_stone_bricks
            crafter crafting_table creeper_head creeper_spawn_egg crimson_button crimson_door crimson_fence crimson_fence_gate crimson_fungus
            crimson_hyphae crimson_nylium crimson_planks crimson_pressure_plate crimson_roots crimson_slab crimson_stairs crimson_stem
            crimson_trapdoor crying_obsidian cut_copper cut_copper_slab cut_copper_stairs cut_red_sandstone cut_red_sandstone_slab
            cut_sandstone cut_sandstone_slab cyan_candle cyan_carpet cyan_concrete cyan_concrete_powder cyan_dye cyan_glazed_terracotta
            cyan_stained_glass cyan_stained_glass_pane cyan_terracotta cyan_wool damaged_anvil dandelion danger_pottery_sherd dark_oak_button
            dark_oak_door dark_oak_fence dark_oak_fence_gate dark_oak_leaves dark_oak_log dark_oak_planks dark_oak_pressure_plate
            dark_oak_sapling dark_oak_slab dark_oak_stairs dark_oak_trapdoor dark_oak_wood dark_prismarine dark_prismarine_slab
            dark_prismarine_stairs daylight_detector dead_brain_coral dead_brain_coral_block dead_brain_coral_fan dead_bubble_coral
            dead_bubble_coral_block dead_bubble_coral_fan dead_bush dead_fire_coral dead_fire_coral_block dead_fire_coral_fan dead_horn_coral
            dead_horn_coral_block dead_horn_coral_fan dead_tube_coral dead_tube_coral_block dead_tube_coral_fan decorated_pot deepslate
            deepslate_brick_slab deepslate_brick_stairs deepslate_brick_wall deepslate_bricks deepslate_coal_ore deepslate_copper_ore
            deepslate_diamond_ore deepslate_emerald_ore deepslate_gold_ore deepslate_iron_ore deepslate_lapis_ore deepslate_redstone_ore
            deepslate_tile_slab deepslate_tile_stairs deepslate_tile_wall deepslate_tiles detector_rail diamond diamond_block diamond_ore
            diorite diorite_slab diorite_stairs diorite_wall dirt dirt_path disc_fragment_5 dispenser dolphin_spawn_egg donkey_spawn_egg
            dragon_breath dragon_egg dragon_head dried_kelp dried_kelp_block dripstone_block dropper drowned_spawn_egg
            dune_armor_trim_smithing_template echo_shard elder_guardian_spawn_egg emerald emerald_block emerald_ore enchanted_golden_apple
            enchanting_table end_crystal end_portal_frame end_rod end_stone end_stone_brick_slab end_stone_brick_stairs end_stone_brick_wall
            end_stone_bricks ender_chest ender_dragon_spawn_egg ender_eye enderman_spawn_egg endermite_spawn_egg evoker_spawn_egg
            experience_bottle explorer_pottery_sherd exposed_chiseled_copper exposed_copper exposed_copper_bulb exposed_copper_door
            exposed_copper_grate exposed_copper_trapdoor exposed_cut_copper exposed_cut_copper_slab exposed_cut_copper_stairs
            eye_armor_trim_smithing_template farmland feather fermented_spider_eye fern filled_map fire_charge fire_coral fire_coral_block
            fire_coral_fan firework_rocket firework_star fletching_table flint flow_armor_trim_smithing_template flow_pottery_sherd flower_pot
            flowering_azalea flowering_azalea_leaves fox_spawn_egg friend_pottery_sherd frog_spawn_egg frogspawn furnace ghast_spawn_egg
            ghast_tear gilded_blackstone glass glass_bottle glass_pane glistering_melon_slice glow_berries glow_ink_sac glow_item_frame
            glow_lichen glow_squid_spawn_egg glowstone glowstone_dust goat_spawn_egg gold_block gold_ingot gold_nugget gold_ore golden_apple
            golden_carrot granite granite_slab granite_stairs granite_wall grass_block gravel gray_candle gray_carpet gray_concrete
            gray_concrete_powder gray_dye gray_glazed_terracotta gray_stained_glass gray_stained_glass_pane gray_terracotta gray_wool
            green_candle green_carpet green_concrete green_concrete_powder green_dye green_glazed_terracotta green_stained_glass
            green_stained_glass_pane green_terracotta green_wool grindstone guardian_spawn_egg gunpowder guster_pottery_sherd hanging_roots
            hay_block heart_of_the_sea heart_pottery_sherd heartbreak_pottery_sherd heavy_core heavy_weighted_pressure_plate hoglin_spawn_egg
            honey_block honeycomb honeycomb_block hopper horn_coral horn_coral_block horn_coral_fan horse_spawn_egg
            host_armor_trim_smithing_template howl_pottery_sherd husk_spawn_egg ice infested_chiseled_stone_bricks infested_cobblestone
            infested_cracked_stone_bricks infested_deepslate infested_mossy_stone_bricks infested_stone infested_stone_bricks ink_sac
            iron_bars iron_block iron_door iron_golem_spawn_egg iron_ingot iron_nugget iron_ore iron_trapdoor item_frame jack_o_lantern jigsaw
            jukebox jungle_button jungle_door jungle_fence jungle_fence_gate jungle_leaves jungle_log jungle_planks jungle_pressure_plate
            jungle_sapling jungle_slab jungle_stairs jungle_trapdoor jungle_wood kelp ladder lantern lapis_block lapis_lazuli lapis_ore
            large_amethyst_bud large_fern lead leather lectern lever light light_blue_candle light_blue_carpet light_blue_concrete
            light_blue_concrete_powder light_blue_dye light_blue_glazed_terracotta light_blue_stained_glass light_blue_stained_glass_pane
            light_blue_terracotta light_blue_wool light_gray_candle light_gray_carpet light_gray_concrete light_gray_concrete_powder
            light_gray_dye light_gray_glazed_terracotta light_gray_stained_glass light_gray_stained_glass_pane light_gray_terracotta
            light_gray_wool light_weighted_pressure_plate lightning_rod lilac lily_of_the_valley lily_pad lime_candle lime_carpet
            lime_concrete lime_concrete_powder lime_dye lime_glazed_terracotta lime_stained_glass lime_stained_glass_pane lime_terracotta
            lime_wool llama_spawn_egg lodestone loom magenta_candle magenta_carpet magenta_concrete magenta_concrete_powder magenta_dye
            magenta_glazed_terracotta magenta_stained_glass magenta_stained_glass_pane magenta_terracotta magenta_wool magma_block magma_cream
            magma_cube_spawn_egg mangrove_button mangrove_door mangrove_fence mangrove_fence_gate mangrove_leaves mangrove_log mangrove_planks
            mangrove_pressure_plate mangrove_propagule mangrove_roots mangrove_slab mangrove_stairs mangrove_trapdoor mangrove_wood map
            medium_amethyst_bud melon melon_seeds melon_slice miner_pottery_sherd mooshroom_spawn_egg moss_block moss_carpet mossy_cobblestone
            mossy_cobblestone_slab mossy_cobblestone_stairs mossy_cobblestone_wall mossy_stone_brick_slab mossy_stone_brick_stairs
            mossy_stone_brick_wall mossy_stone_bricks mourner_pottery_sherd mud mud_brick_slab mud_brick_stairs mud_brick_wall mud_bricks
            muddy_mangrove_roots mule_spawn_egg mushroom_stem mutton mycelium name_tag nautilus_shell nether_brick nether_brick_fence
            nether_brick_slab nether_brick_stairs nether_brick_wall nether_bricks nether_gold_ore nether_quartz_ore nether_sprouts nether_star
            nether_wart nether_wart_block netherite_block netherite_ingot netherite_scrap netherite_upgrade_smithing_template netherrack
            note_block oak_button oak_door oak_fence oak_fence_gate oak_leaves oak_log oak_planks oak_pressure_plate oak_sapling oak_slab
            oak_stairs oak_trapdoor oak_wood observer obsidian ocelot_spawn_egg ochre_froglight ominous_bottle ominous_trial_key orange_candle
            orange_carpet orange_concrete orange_concrete_powder orange_dye orange_glazed_terracotta orange_stained_glass
            orange_stained_glass_pane orange_terracotta orange_tulip orange_wool oxeye_daisy oxidized_chiseled_copper oxidized_copper
            oxidized_copper_bulb oxidized_copper_door oxidized_copper_grate oxidized_copper_trapdoor oxidized_cut_copper
            oxidized_cut_copper_slab oxidized_cut_copper_stairs packed_ice packed_mud painting panda_spawn_egg paper parrot_spawn_egg
            pearlescent_froglight peony petrified_oak_slab phantom_membrane phantom_spawn_egg pig_spawn_egg piglin_brute_spawn_egg piglin_head
            piglin_spawn_egg pillager_spawn_egg pink_candle pink_carpet pink_concrete pink_concrete_powder pink_dye pink_glazed_terracotta
            pink_petals pink_stained_glass pink_stained_glass_pane pink_terracotta pink_tulip pink_wool piston pitcher_plant pitcher_pod
            player_head plenty_pottery_sherd podzol pointed_dripstone poisonous_potato polar_bear_spawn_egg polished_andesite
            polished_andesite_slab polished_andesite_stairs polished_basalt polished_blackstone polished_blackstone_brick_slab
            polished_blackstone_brick_stairs polished_blackstone_brick_wall polished_blackstone_bricks polished_blackstone_button
            polished_blackstone_pressure_plate polished_blackstone_slab polished_blackstone_stairs polished_blackstone_wall polished_deepslate
            polished_deepslate_slab polished_deepslate_stairs polished_deepslate_wall polished_diorite polished_diorite_slab
            polished_diorite_stairs polished_granite polished_granite_slab polished_granite_stairs polished_tuff polished_tuff_slab
            polished_tuff_stairs polished_tuff_wall popped_chorus_fruit poppy porkchop potato powered_rail prismarine prismarine_brick_slab
            prismarine_brick_stairs prismarine_bricks prismarine_crystals prismarine_shard prismarine_slab prismarine_stairs prismarine_wall
            prize_pottery_sherd pufferfish pufferfish_spawn_egg pumpkin pumpkin_pie pumpkin_seeds purple_candle purple_carpet purple_concrete
            purple_concrete_powder purple_dye purple_glazed_terracotta purple_stained_glass purple_stained_glass_pane purple_terracotta
            purple_wool purpur_block purpur_pillar purpur_slab purpur_stairs quartz quartz_block quartz_bricks quartz_pillar quartz_slab
            quartz_stairs rabbit rabbit_foot rabbit_hide rabbit_spawn_egg rail raiser_armor_trim_smithing_template ravager_spawn_egg
            raw_copper raw_copper_block raw_gold raw_gold_block raw_iron raw_iron_block recovery_compass red_candle red_carpet red_concrete
            red_concrete_powder red_dye red_glazed_terracotta red_mushroom red_mushroom_block red_nether_brick_slab red_nether_brick_stairs
            red_nether_brick_wall red_nether_bricks red_sand red_sandstone red_sandstone_slab red_sandstone_stairs red_sandstone_wall
            red_stained_glass red_stained_glass_pane red_terracotta red_tulip red_wool redstone redstone_block redstone_lamp redstone_ore
            redstone_torch reinforced_deepslate repeater repeating_command_block respawn_anchor rib_armor_trim_smithing_template rooted_dirt
            rose_bush rotten_flesh salmon salmon_spawn_egg sand sandstone sandstone_slab sandstone_stairs sandstone_wall scaffolding
            scrape_pottery_sherd sculk sculk_catalyst sculk_sensor sculk_shrieker sculk_vein sea_lantern sea_pickle seagrass
            sentry_armor_trim_smithing_template shaper_armor_trim_smithing_template sheaf_pottery_sherd sheep_spawn_egg shelter_pottery_sherd
            short_grass shroomlight shulker_shell shulker_spawn_egg silence_armor_trim_smithing_template silverfish_spawn_egg
            skeleton_horse_spawn_egg skeleton_skull skeleton_spawn_egg skull_pottery_sherd slime_ball slime_block slime_spawn_egg
            small_amethyst_bud small_dripleaf smithing_table smoker smooth_basalt smooth_quartz smooth_quartz_slab smooth_quartz_stairs
            smooth_red_sandstone smooth_red_sandstone_slab smooth_red_sandstone_stairs smooth_sandstone smooth_sandstone_slab
            smooth_sandstone_stairs smooth_stone smooth_stone_slab sniffer_egg sniffer_spawn_egg snort_pottery_sherd
            snout_armor_trim_smithing_template snow snow_block snow_golem_spawn_egg soul_campfire soul_lantern soul_sand soul_soil soul_torch
            spawner spectral_arrow spider_eye spider_spawn_egg spire_armor_trim_smithing_template sponge spore_blossom spruce_button
            spruce_door spruce_fence spruce_fence_gate spruce_leaves spruce_log spruce_planks spruce_pressure_plate spruce_sapling spruce_slab
            spruce_stairs spruce_trapdoor spruce_wood squid_spawn_egg stick sticky_piston stone stone_brick_slab stone_brick_stairs
            stone_brick_wall stone_bricks stone_button stone_pressure_plate stone_slab stone_stairs stonecutter stray_spawn_egg
            strider_spawn_egg string stripped_acacia_log stripped_acacia_wood stripped_bamboo_block stripped_birch_log stripped_birch_wood
            stripped_cherry_log stripped_cherry_wood stripped_crimson_hyphae stripped_crimson_stem stripped_dark_oak_log
            stripped_dark_oak_wood stripped_jungle_log stripped_jungle_wood stripped_mangrove_log stripped_mangrove_wood stripped_oak_log
            stripped_oak_wood stripped_spruce_log stripped_spruce_wood stripped_warped_hyphae stripped_warped_stem structure_block
            structure_void sugar sugar_cane sunflower suspicious_gravel suspicious_sand sweet_berries tadpole_spawn_egg tall_grass target
            terracotta tide_armor_trim_smithing_template tinted_glass tipped_arrow tnt torch torchflower torchflower_seeds
            trader_llama_spawn_egg trapped_chest trial_key trial_spawner tripwire_hook tropical_fish tropical_fish_spawn_egg tube_coral
            tube_coral_block tube_coral_fan tuff tuff_brick_slab tuff_brick_stairs tuff_brick_wall tuff_bricks tuff_slab tuff_stairs tuff_wall
            turtle_egg turtle_scute turtle_spawn_egg twisting_vines vault verdant_froglight vex_armor_trim_smithing_template vex_spawn_egg
            villager_spawn_egg vindicator_spawn_egg vine wandering_trader_spawn_egg ward_armor_trim_smithing_template warden_spawn_egg
            warped_button warped_door warped_fence warped_fence_gate warped_fungus warped_hyphae warped_nylium warped_planks
            warped_pressure_plate warped_roots warped_slab warped_stairs warped_stem warped_trapdoor warped_wart_block waxed_chiseled_copper
            waxed_copper_block waxed_copper_bulb waxed_copper_door waxed_copper_grate waxed_copper_trapdoor waxed_cut_copper
            waxed_cut_copper_slab waxed_cut_copper_stairs waxed_exposed_chiseled_copper waxed_exposed_copper waxed_exposed_copper_bulb
            waxed_exposed_copper_door waxed_exposed_copper_grate waxed_exposed_copper_trapdoor waxed_exposed_cut_copper
            waxed_exposed_cut_copper_slab waxed_exposed_cut_copper_stairs waxed_oxidized_chiseled_copper waxed_oxidized_copper
            waxed_oxidized_copper_bulb waxed_oxidized_copper_door waxed_oxidized_copper_grate waxed_oxidized_copper_trapdoor
            waxed_oxidized_cut_copper waxed_oxidized_cut_copper_slab waxed_oxidized_cut_copper_stairs waxed_weathered_chiseled_copper
            waxed_weathered_copper waxed_weathered_copper_bulb waxed_weathered_copper_door waxed_weathered_copper_grate
            waxed_weathered_copper_trapdoor waxed_weathered_cut_copper waxed_weathered_cut_copper_slab waxed_weathered_cut_copper_stairs
            wayfinder_armor_trim_smithing_template weathered_chiseled_copper weathered_copper weathered_copper_bulb weathered_copper_door
            weathered_copper_grate weathered_copper_trapdoor weathered_cut_copper weathered_cut_copper_slab weathered_cut_copper_stairs
            weeping_vines wet_sponge wheat wheat_seeds white_candle white_carpet white_concrete white_concrete_powder white_dye
            white_glazed_terracotta white_stained_glass white_stained_glass_pane white_terracotta white_tulip white_wool
            wild_armor_trim_smithing_template wind_charge witch_spawn_egg wither_rose wither_skeleton_skull wither_skeleton_spawn_egg
            wither_spawn_egg wolf_spawn_egg yellow_candle yellow_carpet yellow_concrete yellow_concrete_powder yellow_dye
            yellow_glazed_terracotta yellow_stained_glass yellow_stained_glass_pane yellow_terracotta yellow_wool zoglin_spawn_egg zombie_head
            zombie_horse_spawn_egg zombie_spawn_egg zombie_villager_spawn_egg zombified_piglin_spawn_egg
            """);
        return result;
    }

    private static void Add(Dictionary<string, Dictionary<string, int>> result, string version, int count, string names)
    {
        if (!result.TryGetValue(version, out var items)) result[version] = items = new(StringComparer.Ordinal);
        foreach (var name in names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            items["minecraft:" + name] = count;
    }

    private static Legacy[] ParseLegacy() => LegacyData.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line =>
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var old = parts[0].Split(':');
        return new Legacy("minecraft:" + old[0], int.Parse(old[1]), "minecraft:" + parts[1].TrimEnd('\r'), parts.Length == 3);
    }).ToArray();

    private const string LegacyData = """
        stone:0 stone
        stone:1 granite
        stone:2 polished_granite
        stone:3 diorite
        stone:4 polished_diorite
        stone:5 andesite
        stone:6 polished_andesite
        grass:0 grass_block
        dirt:0 dirt
        dirt:1 coarse_dirt
        dirt:2 podzol
        cobblestone:0 cobblestone
        planks:0 oak_planks
        planks:1 spruce_planks
        planks:2 birch_planks
        planks:3 jungle_planks
        planks:4 acacia_planks
        planks:5 dark_oak_planks
        sapling:0 oak_sapling
        sapling:1 spruce_sapling
        sapling:2 birch_sapling
        sapling:3 jungle_sapling
        sapling:4 acacia_sapling
        sapling:5 dark_oak_sapling
        bedrock:0 bedrock
        sand:0 sand
        sand:1 red_sand
        gravel:0 gravel
        gold_ore:0 gold_ore
        iron_ore:0 iron_ore
        coal_ore:0 coal_ore
        log:0 oak_log
        log:1 spruce_log
        log:2 birch_log
        log:3 jungle_log
        leaves:0 oak_leaves
        leaves:1 spruce_leaves
        leaves:2 birch_leaves
        leaves:3 jungle_leaves
        sponge:0 sponge
        sponge:1 wet_sponge
        glass:0 glass
        lapis_ore:0 lapis_ore
        lapis_block:0 lapis_block
        dispenser:0 dispenser
        sandstone:0 sandstone
        sandstone:1 chiseled_sandstone
        sandstone:2 cut_sandstone
        noteblock:0 note_block
        golden_rail:0 powered_rail
        detector_rail:0 detector_rail
        sticky_piston:0 sticky_piston
        web:0 cobweb
        tallgrass:1 grass
        tallgrass:2 fern
        deadbush:0 dead_bush
        piston:0 piston
        wool:0 white_wool
        wool:1 orange_wool
        wool:2 magenta_wool
        wool:3 light_blue_wool
        wool:4 yellow_wool
        wool:5 lime_wool
        wool:6 pink_wool
        wool:7 gray_wool
        wool:8 light_gray_wool
        wool:9 cyan_wool
        wool:10 purple_wool
        wool:11 blue_wool
        wool:12 brown_wool
        wool:13 green_wool
        wool:14 red_wool
        wool:15 black_wool
        yellow_flower:0 dandelion
        red_flower:0 poppy
        red_flower:1 blue_orchid
        red_flower:2 allium
        red_flower:3 azure_bluet
        red_flower:4 red_tulip
        red_flower:5 orange_tulip
        red_flower:6 white_tulip
        red_flower:7 pink_tulip
        red_flower:8 oxeye_daisy
        brown_mushroom:0 brown_mushroom
        red_mushroom:0 red_mushroom
        gold_block:0 gold_block
        iron_block:0 iron_block
        stone_slab:0 stone_slab
        stone_slab:1 sandstone_slab
        stone_slab:3 cobblestone_slab
        stone_slab:4 brick_slab
        stone_slab:5 stone_brick_slab
        stone_slab:6 nether_brick_slab
        stone_slab:7 quartz_slab
        brick_block:0 bricks
        tnt:0 tnt
        bookshelf:0 bookshelf
        mossy_cobblestone:0 mossy_cobblestone
        obsidian:0 obsidian
        torch:0 torch
        mob_spawner:0 spawner
        oak_stairs:0 oak_stairs
        chest:0 chest
        diamond_ore:0 diamond_ore
        diamond_block:0 diamond_block
        crafting_table:0 crafting_table
        farmland:0 farmland
        furnace:0 furnace
        ladder:0 ladder
        rail:0 rail
        stone_stairs:0 cobblestone_stairs
        lever:0 lever
        stone_pressure_plate:0 stone_pressure_plate
        wooden_pressure_plate:0 oak_pressure_plate
        redstone_ore:0 redstone_ore
        redstone_torch:0 redstone_torch
        stone_button:0 stone_button
        snow_layer:0 snow
        ice:0 ice
        snow:0 snow_block
        cactus:0 cactus
        clay:0 clay
        jukebox:0 jukebox
        fence:0 oak_fence
        pumpkin:0 carved_pumpkin
        netherrack:0 netherrack
        soul_sand:0 soul_sand
        glowstone:0 glowstone
        lit_pumpkin:0 jack_o_lantern
        stained_glass:0 white_stained_glass
        stained_glass:1 orange_stained_glass
        stained_glass:2 magenta_stained_glass
        stained_glass:3 light_blue_stained_glass
        stained_glass:4 yellow_stained_glass
        stained_glass:5 lime_stained_glass
        stained_glass:6 pink_stained_glass
        stained_glass:7 gray_stained_glass
        stained_glass:8 light_gray_stained_glass
        stained_glass:9 cyan_stained_glass
        stained_glass:10 purple_stained_glass
        stained_glass:11 blue_stained_glass
        stained_glass:12 brown_stained_glass
        stained_glass:13 green_stained_glass
        stained_glass:14 red_stained_glass
        stained_glass:15 black_stained_glass
        trapdoor:0 oak_trapdoor
        monster_egg:0 infested_stone
        monster_egg:1 infested_cobblestone
        monster_egg:2 infested_stone_bricks
        monster_egg:3 infested_mossy_stone_bricks
        monster_egg:4 infested_cracked_stone_bricks
        monster_egg:5 infested_chiseled_stone_bricks
        stonebrick:0 stone_bricks
        stonebrick:1 mossy_stone_bricks
        stonebrick:2 cracked_stone_bricks
        stonebrick:3 chiseled_stone_bricks
        brown_mushroom_block:0 brown_mushroom_block
        red_mushroom_block:0 red_mushroom_block
        iron_bars:0 iron_bars
        glass_pane:0 glass_pane
        melon_block:0 melon
        vine:0 vine
        fence_gate:0 oak_fence_gate
        brick_stairs:0 brick_stairs
        stone_brick_stairs:0 stone_brick_stairs
        mycelium:0 mycelium
        waterlily:0 lily_pad
        nether_brick:0 nether_bricks
        nether_brick_fence:0 nether_brick_fence
        nether_brick_stairs:0 nether_brick_stairs
        enchanting_table:0 enchanting_table
        end_portal_frame:0 end_portal_frame
        end_stone:0 end_stone
        dragon_egg:0 dragon_egg
        redstone_lamp:0 redstone_lamp
        wooden_slab:0 oak_slab
        wooden_slab:1 spruce_slab
        wooden_slab:2 birch_slab
        wooden_slab:3 jungle_slab
        wooden_slab:4 acacia_slab
        wooden_slab:5 dark_oak_slab
        sandstone_stairs:0 sandstone_stairs
        emerald_ore:0 emerald_ore
        ender_chest:0 ender_chest
        tripwire_hook:0 tripwire_hook
        emerald_block:0 emerald_block
        spruce_stairs:0 spruce_stairs
        birch_stairs:0 birch_stairs
        jungle_stairs:0 jungle_stairs
        command_block:0 command_block
        beacon:0 beacon
        cobblestone_wall:0 cobblestone_wall
        cobblestone_wall:1 mossy_cobblestone_wall
        wooden_button:0 oak_button
        anvil:0 anvil
        anvil:1 chipped_anvil
        anvil:2 damaged_anvil
        trapped_chest:0 trapped_chest
        light_weighted_pressure_plate:0 light_weighted_pressure_plate
        heavy_weighted_pressure_plate:0 heavy_weighted_pressure_plate
        daylight_detector:0 daylight_detector
        redstone_block:0 redstone_block
        quartz_ore:0 nether_quartz_ore
        hopper:0 hopper
        quartz_block:0 quartz_block
        quartz_block:1 chiseled_quartz_block
        quartz_block:2 quartz_pillar
        quartz_stairs:0 quartz_stairs
        activator_rail:0 activator_rail
        dropper:0 dropper
        stained_hardened_clay:0 white_terracotta
        stained_hardened_clay:1 orange_terracotta
        stained_hardened_clay:2 magenta_terracotta
        stained_hardened_clay:3 light_blue_terracotta
        stained_hardened_clay:4 yellow_terracotta
        stained_hardened_clay:5 lime_terracotta
        stained_hardened_clay:6 pink_terracotta
        stained_hardened_clay:7 gray_terracotta
        stained_hardened_clay:8 light_gray_terracotta
        stained_hardened_clay:9 cyan_terracotta
        stained_hardened_clay:10 purple_terracotta
        stained_hardened_clay:11 blue_terracotta
        stained_hardened_clay:12 brown_terracotta
        stained_hardened_clay:13 green_terracotta
        stained_hardened_clay:14 red_terracotta
        stained_hardened_clay:15 black_terracotta
        stained_glass_pane:0 white_stained_glass_pane
        stained_glass_pane:1 orange_stained_glass_pane
        stained_glass_pane:2 magenta_stained_glass_pane
        stained_glass_pane:3 light_blue_stained_glass_pane
        stained_glass_pane:4 yellow_stained_glass_pane
        stained_glass_pane:5 lime_stained_glass_pane
        stained_glass_pane:6 pink_stained_glass_pane
        stained_glass_pane:7 gray_stained_glass_pane
        stained_glass_pane:8 light_gray_stained_glass_pane
        stained_glass_pane:9 cyan_stained_glass_pane
        stained_glass_pane:10 purple_stained_glass_pane
        stained_glass_pane:11 blue_stained_glass_pane
        stained_glass_pane:12 brown_stained_glass_pane
        stained_glass_pane:13 green_stained_glass_pane
        stained_glass_pane:14 red_stained_glass_pane
        stained_glass_pane:15 black_stained_glass_pane
        leaves2:0 acacia_leaves
        leaves2:1 dark_oak_leaves
        log2:0 acacia_log
        log2:1 dark_oak_log
        acacia_stairs:0 acacia_stairs
        dark_oak_stairs:0 dark_oak_stairs
        slime:0 slime_block
        barrier:0 barrier
        iron_trapdoor:0 iron_trapdoor
        prismarine:0 prismarine
        prismarine:1 prismarine_bricks
        prismarine:2 dark_prismarine
        sea_lantern:0 sea_lantern
        hay_block:0 hay_block
        carpet:0 white_carpet
        carpet:1 orange_carpet
        carpet:2 magenta_carpet
        carpet:3 light_blue_carpet
        carpet:4 yellow_carpet
        carpet:5 lime_carpet
        carpet:6 pink_carpet
        carpet:7 gray_carpet
        carpet:8 light_gray_carpet
        carpet:9 cyan_carpet
        carpet:10 purple_carpet
        carpet:11 blue_carpet
        carpet:12 brown_carpet
        carpet:13 green_carpet
        carpet:14 red_carpet
        carpet:15 black_carpet
        hardened_clay:0 terracotta
        coal_block:0 coal_block
        packed_ice:0 packed_ice
        double_plant:0 sunflower
        double_plant:1 lilac
        double_plant:2 tall_grass
        double_plant:3 large_fern
        double_plant:4 rose_bush
        double_plant:5 peony
        red_sandstone:0 red_sandstone
        red_sandstone:1 chiseled_red_sandstone
        red_sandstone:2 cut_red_sandstone
        red_sandstone_stairs:0 red_sandstone_stairs
        stone_slab2:0 red_sandstone_slab
        spruce_fence_gate:0 spruce_fence_gate
        birch_fence_gate:0 birch_fence_gate
        jungle_fence_gate:0 jungle_fence_gate
        dark_oak_fence_gate:0 dark_oak_fence_gate
        acacia_fence_gate:0 acacia_fence_gate
        spruce_fence:0 spruce_fence
        birch_fence:0 birch_fence
        jungle_fence:0 jungle_fence
        dark_oak_fence:0 dark_oak_fence
        acacia_fence:0 acacia_fence
        end_rod:0 end_rod
        chorus_plant:0 chorus_plant
        chorus_flower:0 chorus_flower
        purpur_block:0 purpur_block
        purpur_pillar:0 purpur_pillar
        purpur_stairs:0 purpur_stairs
        purpur_slab:0 purpur_slab
        end_bricks:0 end_stone_bricks
        grass_path:0 grass_path
        repeating_command_block:0 repeating_command_block
        chain_command_block:0 chain_command_block
        magma:0 magma_block
        nether_wart_block:0 nether_wart_block
        red_nether_brick:0 red_nether_bricks
        bone_block:0 bone_block
        structure_void:0 structure_void
        observer:0 observer
        white_shulker_box:0 white_shulker_box
        orange_shulker_box:0 orange_shulker_box
        magenta_shulker_box:0 magenta_shulker_box
        light_blue_shulker_box:0 light_blue_shulker_box
        yellow_shulker_box:0 yellow_shulker_box
        lime_shulker_box:0 lime_shulker_box
        pink_shulker_box:0 pink_shulker_box
        gray_shulker_box:0 gray_shulker_box
        silver_shulker_box:0 light_gray_shulker_box
        cyan_shulker_box:0 cyan_shulker_box
        purple_shulker_box:0 purple_shulker_box
        blue_shulker_box:0 blue_shulker_box
        brown_shulker_box:0 brown_shulker_box
        green_shulker_box:0 green_shulker_box
        red_shulker_box:0 red_shulker_box
        black_shulker_box:0 black_shulker_box
        white_glazed_terracotta:0 white_glazed_terracotta
        orange_glazed_terracotta:0 orange_glazed_terracotta
        magenta_glazed_terracotta:0 magenta_glazed_terracotta
        light_blue_glazed_terracotta:0 light_blue_glazed_terracotta
        yellow_glazed_terracotta:0 yellow_glazed_terracotta
        lime_glazed_terracotta:0 lime_glazed_terracotta
        pink_glazed_terracotta:0 pink_glazed_terracotta
        gray_glazed_terracotta:0 gray_glazed_terracotta
        silver_glazed_terracotta:0 light_gray_glazed_terracotta
        cyan_glazed_terracotta:0 cyan_glazed_terracotta
        purple_glazed_terracotta:0 purple_glazed_terracotta
        blue_glazed_terracotta:0 blue_glazed_terracotta
        brown_glazed_terracotta:0 brown_glazed_terracotta
        green_glazed_terracotta:0 green_glazed_terracotta
        red_glazed_terracotta:0 red_glazed_terracotta
        black_glazed_terracotta:0 black_glazed_terracotta
        concrete:0 white_concrete
        concrete:1 orange_concrete
        concrete:2 magenta_concrete
        concrete:3 light_blue_concrete
        concrete:4 yellow_concrete
        concrete:5 lime_concrete
        concrete:6 pink_concrete
        concrete:7 gray_concrete
        concrete:8 light_gray_concrete
        concrete:9 cyan_concrete
        concrete:10 purple_concrete
        concrete:11 blue_concrete
        concrete:12 brown_concrete
        concrete:13 green_concrete
        concrete:14 red_concrete
        concrete:15 black_concrete
        concrete_powder:0 white_concrete_powder
        concrete_powder:1 orange_concrete_powder
        concrete_powder:2 magenta_concrete_powder
        concrete_powder:3 light_blue_concrete_powder
        concrete_powder:4 yellow_concrete_powder
        concrete_powder:5 lime_concrete_powder
        concrete_powder:6 pink_concrete_powder
        concrete_powder:7 gray_concrete_powder
        concrete_powder:8 light_gray_concrete_powder
        concrete_powder:9 cyan_concrete_powder
        concrete_powder:10 purple_concrete_powder
        concrete_powder:11 blue_concrete_powder
        concrete_powder:12 brown_concrete_powder
        concrete_powder:13 green_concrete_powder
        concrete_powder:14 red_concrete_powder
        concrete_powder:15 black_concrete_powder
        structure_block:0 structure_block
        iron_shovel:0 iron_shovel durable
        iron_pickaxe:0 iron_pickaxe durable
        iron_axe:0 iron_axe durable
        flint_and_steel:0 flint_and_steel durable
        apple:0 apple
        bow:0 bow durable
        arrow:0 arrow
        coal:0 coal
        coal:1 charcoal
        diamond:0 diamond
        iron_ingot:0 iron_ingot
        gold_ingot:0 gold_ingot
        iron_sword:0 iron_sword durable
        wooden_sword:0 wooden_sword durable
        wooden_shovel:0 wooden_shovel durable
        wooden_pickaxe:0 wooden_pickaxe durable
        wooden_axe:0 wooden_axe durable
        stone_sword:0 stone_sword durable
        stone_shovel:0 stone_shovel durable
        stone_pickaxe:0 stone_pickaxe durable
        stone_axe:0 stone_axe durable
        diamond_sword:0 diamond_sword durable
        diamond_shovel:0 diamond_shovel durable
        diamond_pickaxe:0 diamond_pickaxe durable
        diamond_axe:0 diamond_axe durable
        stick:0 stick
        bowl:0 bowl
        mushroom_stew:0 mushroom_stew
        golden_sword:0 golden_sword durable
        golden_shovel:0 golden_shovel durable
        golden_pickaxe:0 golden_pickaxe durable
        golden_axe:0 golden_axe durable
        string:0 string
        feather:0 feather
        gunpowder:0 gunpowder
        wooden_hoe:0 wooden_hoe durable
        stone_hoe:0 stone_hoe durable
        iron_hoe:0 iron_hoe durable
        diamond_hoe:0 diamond_hoe durable
        golden_hoe:0 golden_hoe durable
        wheat_seeds:0 wheat_seeds
        wheat:0 wheat
        bread:0 bread
        leather_helmet:0 leather_helmet durable
        leather_chestplate:0 leather_chestplate durable
        leather_leggings:0 leather_leggings durable
        leather_boots:0 leather_boots durable
        chainmail_helmet:0 chainmail_helmet durable
        chainmail_chestplate:0 chainmail_chestplate durable
        chainmail_leggings:0 chainmail_leggings durable
        chainmail_boots:0 chainmail_boots durable
        iron_helmet:0 iron_helmet durable
        iron_chestplate:0 iron_chestplate durable
        iron_leggings:0 iron_leggings durable
        iron_boots:0 iron_boots durable
        diamond_helmet:0 diamond_helmet durable
        diamond_chestplate:0 diamond_chestplate durable
        diamond_leggings:0 diamond_leggings durable
        diamond_boots:0 diamond_boots durable
        golden_helmet:0 golden_helmet durable
        golden_chestplate:0 golden_chestplate durable
        golden_leggings:0 golden_leggings durable
        golden_boots:0 golden_boots durable
        flint:0 flint
        porkchop:0 porkchop
        cooked_porkchop:0 cooked_porkchop
        painting:0 painting
        golden_apple:0 golden_apple
        golden_apple:1 enchanted_golden_apple
        sign:0 sign
        wooden_door:0 oak_door
        bucket:0 bucket
        water_bucket:0 water_bucket
        lava_bucket:0 lava_bucket
        minecart:0 minecart
        saddle:0 saddle
        iron_door:0 iron_door
        redstone:0 redstone
        snowball:0 snowball
        boat:0 oak_boat
        leather:0 leather
        milk_bucket:0 milk_bucket
        brick:0 brick
        clay_ball:0 clay_ball
        reeds:0 sugar_cane
        paper:0 paper
        book:0 book
        slime_ball:0 slime_ball
        chest_minecart:0 chest_minecart
        furnace_minecart:0 furnace_minecart
        egg:0 egg
        compass:0 compass
        fishing_rod:0 fishing_rod durable
        clock:0 clock
        glowstone_dust:0 glowstone_dust
        fish:0 cod
        fish:1 salmon
        fish:2 tropical_fish
        fish:3 pufferfish
        cooked_fish:0 cooked_cod
        cooked_fish:1 cooked_salmon
        dye:0 ink_sac
        dye:1 rose_red
        dye:2 cactus_green
        dye:3 cocoa_beans
        dye:4 lapis_lazuli
        dye:5 purple_dye
        dye:6 cyan_dye
        dye:7 light_gray_dye
        dye:8 gray_dye
        dye:9 pink_dye
        dye:10 lime_dye
        dye:11 dandelion_yellow
        dye:12 light_blue_dye
        dye:13 magenta_dye
        dye:14 orange_dye
        dye:15 bone_meal
        bone:0 bone
        sugar:0 sugar
        cake:0 cake
        bed:0 white_bed
        bed:1 orange_bed
        bed:2 magenta_bed
        bed:3 light_blue_bed
        bed:4 yellow_bed
        bed:5 lime_bed
        bed:6 pink_bed
        bed:7 gray_bed
        bed:8 light_gray_bed
        bed:9 cyan_bed
        bed:10 purple_bed
        bed:11 blue_bed
        bed:12 brown_bed
        bed:13 green_bed
        bed:14 red_bed
        bed:15 black_bed
        repeater:0 repeater
        cookie:0 cookie
        filled_map:0 filled_map
        shears:0 shears durable
        melon:0 melon_slice
        pumpkin_seeds:0 pumpkin_seeds
        melon_seeds:0 melon_seeds
        beef:0 beef
        cooked_beef:0 cooked_beef
        chicken:0 chicken
        cooked_chicken:0 cooked_chicken
        rotten_flesh:0 rotten_flesh
        ender_pearl:0 ender_pearl
        blaze_rod:0 blaze_rod
        ghast_tear:0 ghast_tear
        gold_nugget:0 gold_nugget
        nether_wart:0 nether_wart
        potion:0 potion
        glass_bottle:0 glass_bottle
        spider_eye:0 spider_eye
        fermented_spider_eye:0 fermented_spider_eye
        blaze_powder:0 blaze_powder
        magma_cream:0 magma_cream
        brewing_stand:0 brewing_stand
        cauldron:0 cauldron
        ender_eye:0 ender_eye
        speckled_melon:0 glistering_melon_slice
        spawn_egg:0 pig_spawn_egg
        experience_bottle:0 experience_bottle
        fire_charge:0 fire_charge
        writable_book:0 writable_book
        written_book:0 written_book
        emerald:0 emerald
        item_frame:0 item_frame
        flower_pot:0 flower_pot
        carrot:0 carrot
        potato:0 potato
        baked_potato:0 baked_potato
        poisonous_potato:0 poisonous_potato
        map:0 map
        golden_carrot:0 golden_carrot
        skull:0 skeleton_skull
        skull:1 wither_skeleton_skull
        skull:2 zombie_head
        skull:3 player_head
        skull:4 creeper_head
        skull:5 dragon_head
        carrot_on_a_stick:0 carrot_on_a_stick durable
        nether_star:0 nether_star
        pumpkin_pie:0 pumpkin_pie
        fireworks:0 firework_rocket
        firework_charge:0 firework_star
        enchanted_book:0 enchanted_book
        comparator:0 comparator
        netherbrick:0 nether_brick
        quartz:0 quartz
        tnt_minecart:0 tnt_minecart
        hopper_minecart:0 hopper_minecart
        prismarine_shard:0 prismarine_shard
        prismarine_crystals:0 prismarine_crystals
        rabbit:0 rabbit
        cooked_rabbit:0 cooked_rabbit
        rabbit_stew:0 rabbit_stew
        rabbit_foot:0 rabbit_foot
        rabbit_hide:0 rabbit_hide
        armor_stand:0 armor_stand
        iron_horse_armor:0 iron_horse_armor
        golden_horse_armor:0 golden_horse_armor
        diamond_horse_armor:0 diamond_horse_armor
        lead:0 lead
        name_tag:0 name_tag
        command_block_minecart:0 command_block_minecart
        mutton:0 mutton
        cooked_mutton:0 cooked_mutton
        banner:0 black_banner
        banner:1 red_banner
        banner:2 green_banner
        banner:3 brown_banner
        banner:4 blue_banner
        banner:5 purple_banner
        banner:6 cyan_banner
        banner:7 light_gray_banner
        banner:8 gray_banner
        banner:9 pink_banner
        banner:10 lime_banner
        banner:11 yellow_banner
        banner:12 light_blue_banner
        banner:13 magenta_banner
        banner:14 orange_banner
        banner:15 white_banner
        end_crystal:0 end_crystal
        spruce_door:0 spruce_door
        birch_door:0 birch_door
        jungle_door:0 jungle_door
        acacia_door:0 acacia_door
        dark_oak_door:0 dark_oak_door
        chorus_fruit:0 chorus_fruit
        chorus_fruit_popped:0 popped_chorus_fruit
        beetroot:0 beetroot
        beetroot_seeds:0 beetroot_seeds
        beetroot_soup:0 beetroot_soup
        dragon_breath:0 dragon_breath
        splash_potion:0 splash_potion
        spectral_arrow:0 spectral_arrow
        tipped_arrow:0 tipped_arrow
        lingering_potion:0 lingering_potion
        shield:0 shield durable
        elytra:0 elytra durable
        spruce_boat:0 spruce_boat
        birch_boat:0 birch_boat
        jungle_boat:0 jungle_boat
        acacia_boat:0 acacia_boat
        dark_oak_boat:0 dark_oak_boat
        totem_of_undying:0 totem_of_undying
        shulker_shell:0 shulker_shell
        iron_nugget:0 iron_nugget
        knowledge_book:0 knowledge_book
        record_13:0 music_disc_13
        record_cat:0 music_disc_cat
        record_blocks:0 music_disc_blocks
        record_chirp:0 music_disc_chirp
        record_far:0 music_disc_far
        record_mall:0 music_disc_mall
        record_mellohi:0 music_disc_mellohi
        record_stal:0 music_disc_stal
        record_strad:0 music_disc_strad
        record_ward:0 music_disc_ward
        record_11:0 music_disc_11
        record_wait:0 music_disc_wait
        """;
}
