using PlayerData.Core;

internal static class ItemIdTests
{
    public static void Run(Action<string, Action> test)
    {
        var java12 = new WorldInfo("测试", Edition.Java, "1.12.2", 1343);
        var java20 = new WorldInfo("测试", Edition.Java, "1.20.1", 3465);
        var java21 = new WorldInfo("测试", Edition.Java, "1.21.1", 3955);
        var bedrock20 = new WorldInfo("测试", Edition.Bedrock, "1.20.0.1.0", null);
        var bedrock2080 = new WorldInfo("测试", Edition.Bedrock, "1.20.80.1.0", null);
        var bedrock26 = new WorldInfo("测试", Edition.Bedrock, "1.26.45.1.0", null);

        test("原版物品异名双向转换", () =>
        {
            Assert(java21, bedrock26, "map", 0, "empty_map", 0, 64);
            Assert(bedrock26, java21, "empty_map", 0, "map", 0, 64);
            Assert(java21, bedrock26, "oak_door", 0, "wooden_door", 0, 64);
            Assert(bedrock26, java21, "golden_rail", 0, "powered_rail", 0, 64);
            Assert(bedrock26, java21, "undyed_shulker_box", 0, "shulker_box", 0, 1);
            Assert(java21, bedrock26, "totem_of_undying", 0, "totem_of_undying", 0, 1);
            Assert(bedrock26, java21, "cake", 0, "cake", 0, 1);
            Assert(bedrock26, java21, "nether_brick", 0, "nether_bricks", 0, 64);
            Assert(java21, bedrock26, "nether_brick", 0, "netherbrick", 0, 64);
        });
        test("各版分别区分草方块、草丛和高草丛", () =>
        {
            Assert(java12, bedrock26, "grass", 0, "grass_block", 0, 64);
            Assert(bedrock26, java12, "short_grass", 0, "tallgrass", 1, 64);
            Assert(bedrock26, java12, "grass_path", 0, "grass_path", 0, 64);
            Assert(java20, bedrock26, "grass", 0, "short_grass", 0, 64);
            Assert(bedrock20, java21, "tallgrass", 1, "short_grass", 0, 64);
            Assert(java21, bedrock20, "tall_grass", 0, "double_plant", 2, 64);
        });
        test("旧版顶层数据值保留准确的变种，耐久另行处理", () =>
        {
            Assert(java12, bedrock20, "stone", 1, "stone", 1, 64);
            Assert(bedrock20, java12, "stone", 4, "stone", 4, 64);
            Assert(java12, bedrock26, "stone", 1, "granite", 0, 64);
            Assert(bedrock20, java12, "bed", 14, "bed", 14, 1);
            Assert(java12, bedrock26, "banner", 1, "banner", 1, 16);
            Assert(java12, bedrock20, "diamond_pickaxe", 13, "diamond_pickaxe", 0, 1);
            Assert(java12, java20, "stone_slab", 0, "smooth_stone_slab", 0, 64);
            Assert(bedrock20, java21, "stone_block_slab", 6, "quartz_slab", 0, 64);
            Assert(bedrock20, java21, "prismarine", 1, "dark_prismarine", 0, 64);
            Assert(bedrock20, java21, "anvil", 4, "chipped_anvil", 0, 64);
            Assert(bedrock20, java21, "stone_block_slab4", 2, "stone_slab", 0, 64);
            Assert(java21, bedrock20, "stripped_birch_wood", 0, "wood", 10, 64);
            Assert(bedrock20, java21, "coral_block", 9, "dead_brain_coral_block", 0, 64);
        });
        test("拒绝未知变种和目标无正式支持的物品", () =>
        {
            Reject(bedrock20, java21, "stone", 7);
            Reject(bedrock26, java21, "empty_map", 2);
            Reject(java21, bedrock2080, "mace", 0);
            Reject(java21, java12, "mace", 0);
            Reject(java21, bedrock26, "made_up", 0);
        });
    }

    private static void Assert(WorldInfo from, WorldInfo to, string id, int damage,
        string targetId, int targetDamage, int maxStack)
    {
        var actual = VanillaItemIds.Convert(from, to, "minecraft:" + id, damage);
        if (actual != ("minecraft:" + targetId, targetDamage, maxStack))
            throw new Exception($"{from.Version} {id}:{damage} → {to.Version} 得到 {actual}，预期 {targetId}:{targetDamage} × {maxStack}");
    }

    private static void Reject(WorldInfo from, WorldInfo to, string id, int damage)
    {
        try { VanillaItemIds.Convert(from, to, "minecraft:" + id, damage); }
        catch (BackendException ex) when (ex.Code == "invalid_item") { return; }
        throw new Exception($"应拒绝转换 {from.Version} {id}:{damage} → {to.Version}");
    }
}
