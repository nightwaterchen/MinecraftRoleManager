package com.housebridge.gametest;

import com.housebridge.HouseBridge;
import com.housebridge.core.Box;
import com.housebridge.core.CapsuleOps;
import com.housebridge.core.CapsuleRegistry;
import com.housebridge.core.Footprint;
import com.housebridge.core.PendingExpand;
import com.housebridge.core.PlayerStore;
import com.housebridge.core.SelectionOps;
import com.housebridge.core.StructureFiles;
import com.housebridge.item.DeployerItem;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Direction;
import net.minecraft.core.Vec3i;
import net.minecraft.core.registries.Registries;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.world.entity.animal.horse.SkeletonHorse;
import net.minecraft.world.entity.decoration.Painting;
import net.minecraft.world.entity.decoration.PaintingVariants;
import net.minecraft.world.entity.monster.Skeleton;
import net.minecraft.world.entity.npc.Villager;
import net.minecraft.world.entity.vehicle.Boat;
import net.minecraft.world.entity.vehicle.ChestBoat;
import net.minecraft.world.entity.vehicle.MinecartChest;
import net.minecraft.gametest.framework.GameTest;
import net.minecraft.gametest.framework.GameTestHelper;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.IntTag;
import net.minecraft.nbt.ListTag;
import net.minecraft.nbt.NbtUtils;
import net.minecraft.nbt.Tag;
import net.minecraft.resources.ResourceKey;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.decoration.ArmorStand;
import net.minecraft.world.entity.decoration.ItemFrame;
import net.minecraft.world.entity.item.ItemEntity;
import net.minecraft.world.entity.monster.Zombie;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.WallTorchBlock;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraftforge.common.util.FakePlayer;
import net.minecraftforge.common.MinecraftForge;
import net.minecraftforge.event.entity.EntityJoinLevelEvent;
import net.minecraftforge.eventbus.api.SubscribeEvent;
import net.minecraftforge.gametest.GameTestHolder;
import net.minecraftforge.gametest.PrefixGameTestTemplate;

import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;

/**
 * Server-side behaviour without the UI. Every test uses its own fake player and deletes what it writes.
 * Expected values are written out (corners, sizes, counts) rather than recomputed with the code under test.
 * Template housebridge:empty = data/housebridge/structures/empty.nbt (16×16×16 air).
 * Houses are built at relative (1..3, 2..4, 1..3) and expanded at (8..10, 2..4, 8..10) unless stated otherwise.
 */
@GameTestHolder(HouseBridge.MODID)
@PrefixGameTestTemplate(false)
public final class HouseBridgeTests {
    private static final String EMPTY = "empty";

    private HouseBridgeTests() {
    }

    // ---- selection ----

    @GameTest(template = EMPTY)
    public static void saveSelectionMatchesWorld(GameTestHelper helper) {
        new TestKit(helper, "save").run(kit -> {
            kit.fillPattern(kit.box(2, 2, 2, 5, 4, 6), 0);
            BlockPos chestPos = kit.abs(3, 3, 3);
            kit.putChestWithDiamonds(chestPos);
            kit.spawnArmorStand(kit.center(4, 3, 5), new ItemStack(Items.IRON_HELMET));
            kit.spawn(EntityType.ZOMBIE, kit.center(2, 3, 6), null);
            kit.spawn(EntityType.ZOMBIE, kit.center(5, 3, 2), "老王");

            SelectionOps.selectCorner(kit.player, kit.level.dimension(), kit.abs(5, 4, 6));
            SelectionOps.selectCorner(kit.player, kit.level.dimension(), kit.abs(2, 2, 2));
            String id = SelectionOps.save(kit.player);
            kit.check(id.matches("housebridge:selection_\\d{14}_\\d{6}"), "编号格式不对：" + id);
            Path file = StructureFiles.fileForId(kit.server, id);
            kit.check(file.getFileName().toString().matches("selection_\\d{14}_\\d{6}\\.nbt"), "文件名格式不对：" + file.getFileName());
            kit.check(file.getParent().endsWith(Path.of("generated", "housebridge", "structures")), "目录不对：" + file);
            kit.check(kit.newFiles().equals(Set.of(file)), "应只写出这一个选区文件");

            CompoundTag tag = StructureFiles.read(file);
            kit.check(tag.getTagType("HouseBridge") == Tag.TAG_COMPOUND, "缺少 HouseBridge 根节点");
            CompoundTag info = tag.getCompound("HouseBridge");
            BlockPos corner = kit.abs(2, 2, 2);
            kit.check(info.getTagType("Dimension") == Tag.TAG_STRING
                    && info.getString("Dimension").equals(kit.level.dimension().location().toString()), "Dimension 不对");
            kit.check(info.getTagType("Origin") == Tag.TAG_INT_ARRAY
                    && Arrays.equals(info.getIntArray("Origin"), new int[]{corner.getX(), corner.getY(), corner.getZ()}), "Origin 应是最小角（IntArray）");
            kit.check(info.getTagType("Player") == Tag.TAG_STRING
                    && info.getString("Player").equals(kit.player.getUUID().toString()), "Player 不对");
            kit.check(info.getTagType("SavedAt") == Tag.TAG_LONG
                    && Math.abs(System.currentTimeMillis() - info.getLong("SavedAt")) < 60_000, "SavedAt 应为当前的毫秒时间戳（long）");
            assertFileMatchesWorld(kit, tag, corner, new Vec3i(4, 3, 5), 60, chestPos);

            // Entities: the armor stand and the named zombie; the unnamed zombie stays out (option off).
            ListTag entities = tag.getList("entities", Tag.TAG_COMPOUND);
            List<String> ids = new ArrayList<>();
            for (int i = 0; i < entities.size(); i++) {
                CompoundTag nbt = entities.getCompound(i).getCompound("nbt");
                ids.add(nbt.getString("id") + (nbt.contains("CustomName") ? "+名字" : ""));
            }
            ids.sort(String::compareTo);
            kit.check(ids.equals(List.of("minecraft:armor_stand", "minecraft:zombie+名字")), "选区里的实体不对：" + ids);
        });
    }

    @GameTest(template = EMPTY)
    public static void oversizeSelectionWritesNoFile(GameTestHelper helper) {
        new TestKit(helper, "oversize").run(kit -> {
            BlockPos a = kit.abs(2, 2, 2);
            ResourceKey<Level> dim = kit.level.dimension();
            SelectionOps.selectCorner(kit.player, dim, a);
            kit.expectError(() -> SelectionOps.selectCorner(kit.player, dim, a.offset(256, 0, 0)), "256×384×256");
            PlayerStore.Selection kept = PlayerStore.selection(kit.player);
            kit.check(kept != null && !kept.complete() && kept.a().equals(a), "超大的第二角不应记下");
            SelectionOps.selectCorner(kit.player, dim, a.offset(255, 31, 255));
            kit.check(PlayerStore.selection(kit.player).complete(), "256×32×256 应当允许");
            kit.expectError(() -> Box.of(a, a.offset(255, 32, 255)), "2,097,152");

            // A stored selection that is too big (old data or a modified client) is refused on save too.
            PlayerStore.setSelection(kit.player, new PlayerStore.Selection(dim, a, a.offset(0, 0, 256)));
            kit.expectError(() -> SelectionOps.save(kit.player), "256×384×256");
            kit.expectError(() -> SelectionOps.adjust(kit.player, "0 0 0", "0 384 0"), "256×384×256");
            kit.expectError(() -> SelectionOps.adjust(kit.player, "0 0", "1 1 1"), "三个整数");
            kit.check(kit.newFiles().isEmpty(), "报错时不应写出选区文件");
        });
    }

    @GameTest(template = EMPTY)
    public static void wideHouseRoundTrip(GameTestHelper helper) {
        new TestKit(helper, "wide").run(kit -> {
            BlockPos from = kit.abs(500, 7, 0);
            BlockPos to = from.south(48);
            Vec3i size = new Vec3i(129, 3, 3);
            Box source = Box.at(from, size);
            kit.forceChunks(source);
            kit.forceChunks(Box.at(to, size));
            for (int i = 0; i < size.getX(); i++) {
                kit.level.setBlock(from.east(i), Blocks.GOLD_BLOCK.defaultBlockState(), Block.UPDATE_CLIENTS);
                kit.level.setBlock(to.east(i), Blocks.STONE.defaultBlockState(), Block.UPDATE_CLIENTS);
            }
            kit.expand(kit.houseFrom(source, null), to);
            for (int x : new int[]{0, 63, 64, 128}) {
                kit.check(kit.level.getBlockState(to.east(x)).is(Blocks.GOLD_BLOCK), "大房屋展开缺格 " + x);
            }
            kit.retract();
            for (int x : new int[]{0, 63, 64, 128}) {
                kit.check(kit.level.getBlockState(to.east(x)).is(Blocks.STONE), "大房屋收回后未恢复 " + x);
            }
        });
    }

    @GameTest(template = EMPTY)
    public static void unloadedSelectionWritesNoFile(GameTestHelper helper) {
        new TestKit(helper, "unloaded").run(kit -> {
            BlockPos far = kit.far();
            SelectionOps.selectCorner(kit.player, kit.level.dimension(), far);
            SelectionOps.selectCorner(kit.player, kit.level.dimension(), far.offset(3, 3, 3));
            kit.expectError(() -> SelectionOps.save(kit.player), "未加载区块");
            kit.check(kit.newFiles().isEmpty(), "报错时不应写出选区文件");
            kit.check(!kit.level.getChunkSource().hasChunk(far.getX() >> 4, far.getZ() >> 4), "检查不应加载远处区块");
        });
    }

    @GameTest(template = EMPTY)
    public static void secondCornerInOtherDimensionStartsOver(GameTestHelper helper) {
        new TestKit(helper, "dimension").run(kit -> {
            SelectionOps.selectCorner(kit.player, kit.level.dimension(), kit.abs(2, 2, 2));
            BlockPos inNether = new BlockPos(10, 70, 10);
            SelectionOps.selectCorner(kit.player, Level.NETHER, inNether);
            PlayerStore.Selection selection = PlayerStore.selection(kit.player);
            kit.check(selection != null && selection.dimension().equals(Level.NETHER) && selection.a().equals(inNether)
                    && !selection.complete(), "另一维度的点击应开始新选区");
            kit.expectError(() -> SelectionOps.save(kit.player), "请先选择两个角");
        });
    }

    @GameTest(template = EMPTY)
    public static void selectionAndHostileOptionSurviveDeath(GameTestHelper helper) {
        new TestKit(helper, "death").run(kit -> {
            SelectionOps.selectCorner(kit.player, kit.level.dimension(), kit.abs(2, 2, 2));
            SelectionOps.selectCorner(kit.player, kit.level.dimension(), kit.abs(4, 4, 4));
            kit.check(SelectionOps.toggleHostiles(kit.player), "开关应从关变为开");

            // Respawning builds a new ServerPlayer and copies data over with restoreFrom(old, false).
            FakePlayer respawned = new FakePlayer(kit.level, kit.player.getGameProfile());
            respawned.restoreFrom(kit.player, false);
            kit.check(PlayerStore.selection(kit.player).equals(PlayerStore.selection(respawned)), "死亡后选区应保留");
            kit.check(PlayerStore.includeHostiles(respawned), "死亡后敌对生物开关应保留");
        });
    }

    @GameTest(template = EMPTY)
    public static void nonOperatorCannotSaveExpandOrRetract(GameTestHelper helper) {
        new TestKit(helper, "noperm", false).run(kit -> {
            TestKit.House house = kit.makeHouse(kit.abs(1, 2, 1));
            SelectionOps.selectCorner(kit.player, kit.level.dimension(), kit.abs(2, 2, 2));
            SelectionOps.selectCorner(kit.player, kit.level.dimension(), kit.abs(4, 4, 4));
            kit.expectError(() -> SelectionOps.save(kit.player), "管理员");
            kit.fill(kit.box(8, 2, 8, 10, 4, 10), Blocks.AIR);
            kit.expectError(() -> kit.prepare(house, kit.abs(8, 2, 8)), "管理员");
            kit.check(CapsuleOps.pending(kit.player) == null && kit.newFiles().isEmpty(), "没有权限时什么都不应留下");

            kit.setOperator(true);
            kit.expandHeld(kit.abs(8, 2, 8));
            kit.setOperator(false);
            kit.expectError(kit::retract, "管理员");
            kit.check(kit.record() != null, "没有权限的收回不应动记录");
        });
    }

    // ---- expand ----

    /** Non-air template blocks are placed with container contents and entities; template air keeps the terrain. */
    @GameTest(template = EMPTY)
    public static void standingPlaneAndSparseCellarSurviveRepacking(GameTestHelper helper) {
        new TestKit(helper, "standing_plane").run(kit -> {
            Box source = kit.box(1, 2, 1, 3, 4, 3);
            kit.fill(source, Blocks.STRUCTURE_VOID);
            kit.set(kit.abs(1, 2, 1), Blocks.OAK_PLANKS);
            kit.set(kit.abs(1, 3, 1), Blocks.AIR);
            kit.set(kit.abs(1, 4, 1), Blocks.GLASS);
            kit.holdCapsule(kit.houseFrom(source, Blocks.STRUCTURE_VOID));
            kit.capsule().getOrCreateTagElement(DeployerItem.TAG).putInt("StandingOffset", 2);
            for (int y : new int[]{4, 5}) {
                BlockPos feet = kit.abs(5, y, 5);
                kit.player.setPos(feet.getX() + .5, feet.getY(), feet.getZ() + .5);
                BlockPos bottom = kit.abs(8, y - 2, 8);
                kit.fill(kit.box(8, y - 2, 8, 10, y, 10), Blocks.STONE);
                PendingExpand pending = kit.expandHeld(kit.abs(8, 6, 8));
                kit.check(pending.box().min().equals(bottom) && pending.overwritten() == 3, "预览高度或覆盖数量不对");
                kit.check(pending.lines().get(1).getString().contains("脚底 Y=" + feet.getY())
                    && pending.lines().get(2).getString().contains("清空屋内"), "确认时应说明地基和室内处理");
                kit.check(kit.state(bottom).is(Blocks.OAK_PLANKS) && kit.state(bottom.above()).isAir(), "地下室没有正确清空");
                kit.check(kit.state(bottom.above(2)).is(Blocks.GLASS), "地基没有对准玩家脚底");
                kit.check(kit.state(bottom.east()).is(Blocks.STONE), "剔除的地形被误清空");
                kit.retract();
                kit.check(kit.state(bottom.above()).is(Blocks.STONE), "收回后没有恢复地下地形");
            }
        });
    }

    @GameTest(template = EMPTY)
    public static void expandPlacesHouseKeepsTerrainAndEntities(GameTestHelper helper) {
        new TestKit(helper, "expand").run(kit -> {
            Box source = kit.box(1, 2, 1, 3, 4, 3);
            kit.fill(source, Blocks.AIR);
            kit.fill(kit.box(1, 2, 1, 3, 2, 3), Blocks.OAK_PLANKS);
            kit.set(kit.abs(3, 3, 2), Blocks.STONE);
            kit.putChestWithDiamonds(kit.abs(1, 3, 1));
            kit.spawnArmorStand(kit.center(2, 3, 1), new ItemStack(Items.DIAMOND_HELMET));
            kit.spawnItemFrame(kit.abs(2, 3, 2), Direction.WEST, new ItemStack(Items.APPLE));
            kit.spawn(EntityType.WOLF, kit.center(2, 3, 3), "旺财");
            TestKit.House house = kit.houseFrom(source, null);
            kit.discardEntitiesIn(source);

            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fillPattern(target, 2);
            Map<BlockPos, BlockState> before = kit.snapshot(target);
            int expectedOverwritten = 0;
            for (BlockPos pos : source.positions()) {
                BlockPos at = target.min().offset(pos.subtract(source.min()));
                if (!kit.state(pos).isAir() && !before.get(at).isAir()) {
                    expectedOverwritten++;
                }
            }
            PendingExpand pending = kit.prepare(house, kit.abs(8, 2, 8));
            kit.check(pending.overwritten() == expectedOverwritten, "会被覆盖的方块应为 " + expectedOverwritten + "，实际 " + pending.overwritten());
            kit.check(pending.blocks() == 11, "房屋方块应为 11（9 块木板 + 石头 + 箱子），实际 " + pending.blocks());
            CapsuleOps.confirm(kit.player, pending.token());

            for (BlockPos pos : source.positions()) {
                BlockPos at = target.min().offset(pos.subtract(source.min()));
                BlockState expected = kit.state(pos).isAir() ? before.get(at) : kit.state(pos);
                kit.check(kit.state(at) == expected, at.toShortString() + " 应为 " + expected + "，实际 " + kit.state(at));
            }
            kit.check(kit.diamondsIn(kit.abs(8, 3, 8)) == 3, "箱子里的物品应一起展开");
            kit.check(kit.typeCounts(target).equals(Map.of("minecraft:armor_stand", 1, "minecraft:item_frame", 1, "minecraft:wolf", 1)),
                    "展开出的实体数量不对：" + kit.typeCounts(target));
            List<Entity> entities = kit.entitiesIn(target);
            kit.check(entities.stream().anyMatch(e -> e instanceof ArmorStand stand
                    && stand.getItemBySlot(EquipmentSlot.HEAD).is(Items.DIAMOND_HELMET)), "应展开出戴钻石头盔的盔甲架");
            kit.check(entities.stream().anyMatch(e -> e instanceof ItemFrame frame && frame.getItem().is(Items.APPLE)), "应展开出放着苹果的物品展示框");
            kit.check(entities.stream().anyMatch(e -> e.getType() == EntityType.WOLF && e.hasCustomName()
                    && e.getCustomName().getString().equals("旺财")), "应展开出名叫旺财的狼");

            DeployerItem.House capsule = DeployerItem.read(kit.capsule());
            kit.check(capsule != null && capsule.expanded() != null && capsule.expanded().origin().equals(kit.abs(8, 2, 8)),
                    "胶囊不应消耗，应标记为已展开");
            kit.check(kit.record() != null && kit.record().box().equals(target), "应记下这次展开");
            kit.check(kit.newFiles("backup_").size() == 1, "应写出一份地形备份");
        });
    }

    @GameTest(template = EMPTY)
    public static void expandOverBlocksWaitsForConfirm(GameTestHelper helper) {
        new TestKit(helper, "confirm").run(kit -> {
            TestKit.House house = kit.makeHouse(kit.abs(1, 2, 1));
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fillPattern(target, 3);
            Map<BlockPos, BlockState> before = kit.snapshot(target);

            PendingExpand pending = kit.prepare(house, kit.abs(8, 2, 8));
            kit.check(pending.overwritten() > 0, "这里会覆盖方块，应先确认");
            CapsuleOps.cancel(kit.player, pending.token());
            kit.assertUnchanged(before, "取消后世界不应改变");
            kit.check(CapsuleOps.pending(kit.player) == null && kit.record() == null && kit.newFiles().isEmpty(), "取消不应留下任何东西");
            kit.expectError(() -> CapsuleOps.confirm(kit.player, pending.token()), "失效");

            PendingExpand again = CapsuleOps.prepare(kit.player, InteractionHand.MAIN_HAND, kit.abs(8, 2, 8));
            CapsuleOps.confirm(kit.player, again.token());
            kit.expectError(() -> CapsuleOps.confirm(kit.player, again.token()), "失效");
            kit.check(kit.newFiles("backup_").size() == 1, "同一个确认只应展开一次");
            kit.check(kit.record() != null, "应已展开");
        });
    }

    @GameTest(template = EMPTY)
    public static void overlappingExpansionRefused(GameTestHelper helper) {
        new TestKit(helper, "overlap").run(kit -> {
            TestKit.House house = kit.makeHouse(kit.abs(1, 2, 1));
            kit.fill(kit.box(8, 2, 8, 14, 4, 10), Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));

            Map<BlockPos, BlockState> beforeRefusal = kit.snapshot(kit.box(8, 2, 8, 14, 4, 11));
            kit.expectError(() -> kit.prepare(house, kit.abs(10, 2, 9)), "重叠");
            kit.assertUnchanged(beforeRefusal, "重叠被拒时世界不应改变");
            kit.check(kit.newFiles("backup_").size() == 1, "被拒绝时不应写备份");
            kit.expandHeld(kit.abs(12, 2, 8));
            kit.check(kit.newFiles("backup_").size() == 2, "不重叠的地方可以再展开");
        });
    }

    @GameTest(template = EMPTY)
    public static void expandIntoUnloadedAreaRefused(GameTestHelper helper) {
        new TestKit(helper, "expandfar").run(kit -> {
            TestKit.House house = kit.makeHouse(kit.abs(1, 2, 1));
            BlockPos far = kit.far();
            kit.expectError(() -> kit.prepare(house, far), "未加载区块");
            kit.check(CapsuleOps.pending(kit.player) == null && kit.record() == null && kit.newFiles().isEmpty(), "报错时不应留下任何东西");
            kit.check(!kit.level.getChunkSource().hasChunk(far.getX() >> 4, far.getZ() >> 4), "检查不应加载远处区块");
        });
    }

    // ---- retract ----

    @GameTest(template = EMPTY)
    public static void copiedCapsuleCannotRetractTwice(GameTestHelper helper) {
        new TestKit(helper, "copy").run(kit -> {
            TestKit.House house = kit.makeHouse(kit.abs(1, 2, 1));
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));
            ItemStack copy = kit.capsule().copy();

            kit.retract();
            Map<BlockPos, BlockState> afterFirst = kit.snapshot(target);
            Set<Path> filesAfterFirst = kit.newFiles();
            kit.hold(copy);
            kit.expectError(kit::retract, "已经收回过了");
            kit.assertUnchanged(afterFirst, "复制出的胶囊收回时世界不应改变");
            kit.check(kit.newFiles().equals(filesAfterFirst), "复制出的胶囊收回时不应写文件");
        });
    }

    /**
     * Expand, furnish (a crafting table on a template-air spot), fill the house chest, dig two original terrain
     * blocks and put an own block on one of them, add an armor stand and dropped sticks, retract, expand
     * somewhere else: the original spot is the old ground except the dug blocks, and every block, item and
     * entity exists exactly once.
     */
    @GameTest(template = EMPTY)
    public static void itemsAreConservedThroughExpandRetractExpand(GameTestHelper helper) {
        new TestKit(helper, "conserve").run(kit -> {
            Box source = kit.box(1, 2, 1, 3, 4, 3);
            kit.fill(source, Blocks.AIR);
            kit.fill(kit.box(1, 2, 1, 3, 2, 3), Blocks.OAK_PLANKS);
            kit.putChestWithDiamonds(kit.abs(1, 3, 1));
            TestKit.House house = kit.houseFrom(source, null);

            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.fill(kit.box(8, 2, 8, 10, 2, 10), Blocks.DIRT);
            kit.set(kit.abs(9, 3, 10), Blocks.STONE);
            kit.set(kit.abs(10, 3, 10), Blocks.DIRT);
            kit.set(kit.abs(8, 4, 10), Blocks.DIRT);
            Map<BlockPos, BlockState> ground = kit.snapshot(target);
            Box elsewhere = kit.box(12, 2, 1, 14, 4, 3);
            kit.fill(elsewhere, Blocks.AIR);
            kit.holdCapsule(house);
            kit.give(new ItemStack(Items.CRAFTING_TABLE), new ItemStack(Items.APPLE, 5), new ItemStack(Items.COBBLESTONE));

            // Expected afterwards: what is here now, plus the house (9 planks, a chest, 3 diamonds) and what the test adds.
            Map<String, Integer> expected = kit.totals(target, elsewhere);
            TestKit.add(expected, "item:minecraft:oak_planks", 9);
            TestKit.add(expected, "item:minecraft:chest", 1);
            TestKit.add(expected, "item:minecraft:diamond", 3);
            TestKit.add(expected, "entity:minecraft:armor_stand", 1);
            TestKit.add(expected, "item:minecraft:stick", 2);

            kit.expandHeld(kit.abs(8, 2, 8));
            kit.placeOwn(kit.abs(9, 3, 8), Blocks.CRAFTING_TABLE);
            kit.storeFromInventory(kit.abs(8, 3, 8), 1, Items.APPLE, 5);
            kit.mine(kit.abs(9, 3, 10));
            kit.mine(kit.abs(10, 3, 10));
            kit.placeOwn(kit.abs(9, 3, 10), Blocks.COBBLESTONE);
            kit.spawnArmorStand(kit.center(10, 3, 8), null);
            kit.spawnItem(kit.center(9, 3, 9), new ItemStack(Items.STICK, 2));

            kit.retract();
            for (BlockPos pos : target.positions()) {
                boolean dug = pos.equals(kit.abs(9, 3, 10)) || pos.equals(kit.abs(10, 3, 10));
                BlockState want = dug ? Blocks.AIR.defaultBlockState() : ground.get(pos.immutable());
                kit.check(kit.state(pos) == want, "收回后 " + pos.toShortString() + " 应为 " + want + "，实际 " + kit.state(pos));
            }
            kit.check(kit.entitiesIn(target).isEmpty(), "收回后原地不应留下实体");

            kit.expandHeld(kit.abs(12, 2, 1));
            kit.check(kit.state(kit.abs(13, 3, 1)).is(Blocks.CRAFTING_TABLE), "工作台应跟着房屋走");
            kit.check(kit.state(kit.abs(13, 3, 3)).is(Blocks.COBBLESTONE), "自己放的圆石应跟着房屋走");
            kit.check(kit.state(kit.abs(12, 4, 3)).isAir(), "没动过的原地形不应被带走");
            kit.check(kit.diamondsIn(kit.abs(12, 3, 1)) == 3 && kit.countIn(kit.abs(12, 3, 1), Items.APPLE) == 5, "箱子里的钻石和苹果应跟着房屋走");
            List<Entity> moved = kit.entitiesIn(elsewhere);
            kit.check(kit.typeCounts(elsewhere).equals(Map.of("minecraft:armor_stand", 1, "minecraft:item", 1)),
                    "跟着房屋走的实体数量不对：" + kit.typeCounts(elsewhere));
            kit.check(moved.stream().anyMatch(e -> e instanceof ItemEntity item && item.getItem().is(Items.STICK)), "地上的木棍应跟着房屋走");

            Map<String, Integer> after = kit.totals(target, elsewhere);
            kit.check(after.equals(expected), "数量应守恒：预期 " + expected + "，实际 " + after);
        });
    }

    @GameTest(template = EMPTY)
    public static void unnamedHostileStaysWhenOptionOff(GameTestHelper helper) {
        new TestKit(helper, "hostoff").run(kit -> {
            TestKit.House house = floorHouse(kit);
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));
            Zombie stray = kit.spawn(EntityType.ZOMBIE, kit.center(9, 3, 9), null);
            Zombie named = kit.spawn(EntityType.ZOMBIE, kit.center(10, 3, 10), "老王");

            kit.retract();
            kit.check(!stray.isRemoved() && target.area().contains(stray.position()), "无名僵尸应留在原地");
            kit.check(named.isRemoved(), "有名字的僵尸应被收进胶囊");
            ListTag entities = kit.capsuleFile().getList("entities", Tag.TAG_COMPOUND);
            kit.check(entities.size() == 1 && entities.getCompound(0).getCompound("nbt").getString("id").equals("minecraft:zombie")
                    && entities.getCompound(0).getCompound("nbt").contains("CustomName"), "胶囊里应只有那只有名字的僵尸");
        });
    }

    @GameTest(template = EMPTY)
    public static void hostilesPackedWhenOptionOn(GameTestHelper helper) {
        new TestKit(helper, "hoston").run(kit -> {
            TestKit.House house = floorHouse(kit);
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));
            PlayerStore.setIncludeHostiles(kit.player, true);
            Zombie stray = kit.spawn(EntityType.ZOMBIE, kit.center(9, 3, 9), null);
            Zombie named = kit.spawn(EntityType.ZOMBIE, kit.center(10, 3, 10), "老王");

            kit.retract();
            kit.check(stray.isRemoved() && named.isRemoved(), "开关打开时两只僵尸都应被收进胶囊");
            kit.check(kit.capsuleFile().getList("entities", Tag.TAG_COMPOUND).size() == 2, "胶囊里应有 2 个实体");
        });
    }

    /** A wall torch outside the box on a house wall breaks with a drop when the wall goes away. */
    @GameTest(template = EMPTY)
    public static void torchOnOuterWallDropsOnRetract(GameTestHelper helper) {
        new TestKit(helper, "torch").run(kit -> {
            Box source = kit.box(1, 2, 1, 3, 4, 3);
            kit.fill(source, Blocks.AIR);
            kit.set(kit.abs(3, 3, 2), Blocks.STONE);
            TestKit.House house = kit.houseFrom(source, null);
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));
            BlockPos torch = kit.abs(11, 3, 9);
            kit.place(torch, Blocks.WALL_TORCH.defaultBlockState().setValue(WallTorchBlock.FACING, Direction.EAST));

            kit.retract();
            kit.check(kit.state(kit.abs(10, 3, 9)).isAir(), "墙应恢复为原来的空气");
            kit.check(kit.state(torch).isAir(), "失去依附的火把应掉落");
            List<ItemEntity> drops = kit.level.getEntitiesOfClass(ItemEntity.class, new Box(torch, torch).area().inflate(1.5),
                    item -> item.getItem().is(Items.TORCH) && !target.contains(item.blockPosition()));
            kit.check(drops.size() == 1, "火把应作为掉落物出现在盒子外，实际 " + drops.size() + " 个");
        });
    }

    /** A failure after the world changed puts the box and its entities back and keeps the expansion. */
    @GameTest(template = EMPTY)
    public static void failedRetractPutsEverythingBack(GameTestHelper helper) {
        new TestKit(helper, "putback").run(kit -> {
            TestKit.House house = kit.makeHouse(kit.abs(1, 2, 1));
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fillPattern(target, 5);
            kit.prepare(house, kit.abs(8, 2, 8));
            CapsuleOps.confirm(kit.player, CapsuleOps.pending(kit.player).token());
            kit.putChestWithDiamonds(kit.abs(9, 4, 9));
            var standBefore = kit.spawnArmorStand(kit.center(9, 3, 9), new ItemStack(Items.GOLDEN_HELMET));
            kit.check(kit.entitiesIn(target).contains(standBefore), "收回前盔甲架尚未进入选区 " + standBefore.position());
            Map<BlockPos, BlockState> before = kit.snapshot(target);
            CapsuleRegistry.Expansion record = kit.record();

            CapsuleOps.afterRetractChangeForTests = () -> {
                throw new IllegalStateException("测试注入的失败");
            };
            boolean failed = false;
            try {
                kit.retract();
            } catch (IllegalStateException expected) {
                failed = true;
            } finally {
                CapsuleOps.afterRetractChangeForTests = null;
            }
            kit.check(failed, "注入的失败应传出来");
            kit.assertUnchanged(before, "失败后方块应放回原样");
            kit.check(kit.diamondsIn(kit.abs(9, 4, 9)) == 3, "失败后箱子里的物品应还在");
            kit.check(kit.entitiesIn(target).stream().anyMatch(e -> e instanceof ArmorStand stand
                    && stand.getItemBySlot(EquipmentSlot.HEAD).is(Items.GOLDEN_HELMET)),
                    "失败后盔甲架应放回 " + kit.typeCounts(target) + " / " + kit.level.getEntity(standBefore.getUUID()));
            kit.check(kit.record() != null && kit.record().equals(record), "失败后应保留展开记录");
            kit.check(kit.newFiles("capsule_").isEmpty(), "失败后不应留下胶囊文件");
            kit.check(Files.exists(StructureFiles.fileForId(kit.server, record.backup())), "失败后地形备份应还在");
        });
    }

    // ---- review round 3: duplication and loss loops ----

    /** Chest minecarts and chest boats keep their contents exactly once through retract and expand (C1). */
    @GameTest(template = EMPTY)
    public static void chestCartsAndBoatsKeepContentsOnce(GameTestHelper helper) {
        new TestKit(helper, "carts").run(kit -> {
            TestKit.House house = floorHouse(kit);
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            Box elsewhere = kit.box(12, 2, 1, 14, 4, 3);
            kit.fill(elsewhere, Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));
            MinecartChest cart = kit.add(new MinecartChest(kit.level, kit.center(9, 3, 9).x, kit.center(9, 3, 9).y, kit.center(9, 3, 9).z));
            cart.setItem(0, new ItemStack(Items.DIAMOND, 3));
            ChestBoat boat = kit.add(new ChestBoat(kit.level, kit.center(10, 3, 10).x, kit.center(10, 3, 10).y, kit.center(10, 3, 10).z));
            boat.setItem(0, new ItemStack(Items.EMERALD, 4));
            Map<String, Integer> expected = kit.totals(target, elsewhere);

            kit.retract();
            kit.check(kit.itemsAround(target, 3).isEmpty(), "收回时运输车和箱船里的东西不应掉出来，实际掉了 " + kit.itemsAround(target, 3).size() + " 堆");
            kit.check(kit.typeCounts(target).isEmpty(), "收回后原地不应留下实体");
            kit.expandHeld(kit.abs(12, 2, 1));
            kit.check(kit.typeCounts(elsewhere).equals(Map.of("minecraft:chest_minecart", 1, "minecraft:chest_boat", 1)),
                    "展开后应正好有一辆运输车和一条箱船，实际 " + kit.typeCounts(elsewhere));
            Map<String, Integer> after = kit.totals(target, elsewhere);
            kit.check(after.equals(expected), "数量应守恒：预期 " + expected + "，实际 " + after);
        });
    }

    /** Riders stay mounted through retract and expand (H1). */
    @GameTest(template = EMPTY)
    public static void ridersStayMounted(GameTestHelper helper) {
        new TestKit(helper, "riders").run(kit -> {
            TestKit.House house = floorHouse(kit);
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            Box elsewhere = kit.box(12, 2, 1, 14, 4, 3);
            kit.fill(elsewhere, Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));
            Boat boat = kit.add(new Boat(kit.level, kit.center(9, 3, 9).x, kit.center(9, 3, 9).y, kit.center(9, 3, 9).z));
            Villager villager = kit.spawn(EntityType.VILLAGER, kit.center(9, 3, 9), null);
            villager.startRiding(boat, true);
            SkeletonHorse horse = kit.spawn(EntityType.SKELETON_HORSE, kit.center(10, 3, 10), null);
            Skeleton skeleton = kit.spawn(EntityType.SKELETON, kit.center(10, 3, 10), null);
            skeleton.startRiding(horse, true);

            kit.retract();
            kit.check(kit.typeCounts(target).isEmpty(), "收回后原地不应留下实体");
            kit.expandHeld(kit.abs(12, 2, 1));
            kit.check(kit.typeCounts(elsewhere).equals(Map.of("minecraft:boat", 1, "minecraft:villager", 1,
                    "minecraft:skeleton_horse", 1, "minecraft:skeleton", 1)), "展开后的实体不对：" + kit.typeCounts(elsewhere));
            List<Entity> moved = kit.entitiesIn(elsewhere);
            kit.check(moved.stream().anyMatch(e -> e instanceof Villager v && v.getVehicle() instanceof Boat), "村民应还坐在船上");
            kit.check(moved.stream().anyMatch(e -> e instanceof Skeleton s && s.getVehicle() instanceof SkeletonHorse), "骷髅应还骑在骷髅马上");
        });
    }

    /** A 2×2 painting stays on its wall through two retract/expand cycles (H1, L2). */
    @GameTest(template = EMPTY)
    public static void paintingStaysOnItsWall(GameTestHelper helper) {
        new TestKit(helper, "painting").run(kit -> {
            Box source = kit.box(1, 2, 1, 3, 4, 3);
            kit.fill(source, Blocks.AIR);
            kit.fill(kit.box(1, 2, 3, 3, 4, 3), Blocks.STONE);
            BlockPos tile = kit.abs(2, 3, 2);
            kit.add(new Painting(kit.level, tile, Direction.NORTH,
                    BuiltInRegistries.PAINTING_VARIANT.getHolderOrThrow(PaintingVariants.MATCH)));
            TestKit.House house = kit.houseFrom(source, null);
            kit.discardEntitiesIn(source);
            BlockPos offset = tile.subtract(source.min());

            BlockPos[] origins = {kit.abs(8, 2, 8), kit.abs(12, 2, 1), kit.abs(8, 2, 8)};
            kit.fill(kit.box(8, 2, 8, 10, 4, 10), Blocks.AIR);
            kit.fill(kit.box(12, 2, 1, 14, 4, 3), Blocks.AIR);
            kit.holdCapsule(house);
            for (int i = 0; i < origins.length; i++) {
                kit.expandHeld(origins[i]);
                Box box = new Box(origins[i], origins[i].offset(2, 2, 2));
                List<Painting> paintings = kit.level.getEntitiesOfClass(Painting.class, box.area());
                BlockPos want = origins[i].offset(offset);
                kit.check(paintings.size() == 1 && paintings.get(0).getPos().equals(want) && paintings.get(0).getDirection() == Direction.NORTH,
                        "第 " + (i + 1) + " 次展开：画应挂在 " + want.toShortString() + "，实际 "
                                + paintings.stream().map(p -> p.getPos().toShortString()).toList());
                if (i < origins.length - 1) {
                    kit.retract();
                }
            }
        });
    }

    /** Stored furnace XP never pops out when furnaces are replaced, and it travels with the furnace (H2). */
    @GameTest(template = EMPTY)
    public static void furnaceXpIsNotDuplicated(GameTestHelper helper) {
        new TestKit(helper, "furnace").run(kit -> {
            Box source = kit.box(1, 2, 1, 3, 4, 3);
            kit.fill(source, Blocks.AIR);
            kit.fill(kit.box(1, 2, 1, 3, 2, 3), Blocks.OAK_PLANKS);
            kit.set(kit.abs(2, 3, 2), Blocks.FURNACE);
            kit.setRecipesUsed(kit.abs(2, 3, 2), 64);
            TestKit.House house = kit.houseFrom(source, null);
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.set(kit.abs(8, 2, 8), Blocks.FURNACE);
            kit.setRecipesUsed(kit.abs(8, 2, 8), 32);
            Box elsewhere = kit.box(12, 2, 1, 14, 4, 3);
            kit.fill(elsewhere, Blocks.AIR);

            PendingExpand pending = kit.prepare(house, kit.abs(8, 2, 8));
            CapsuleOps.confirm(kit.player, pending.token());
            kit.check(kit.orbsAround(target, 3) == 0, "展开覆盖熔炉时不应冒出经验球");
            kit.retract();
            kit.check(kit.orbsAround(target, 3) == 0, "收回时不应冒出经验球");
            kit.check(kit.recipesUsed(kit.abs(8, 2, 8)) == 32, "原地的熔炉应带着它存的经验恢复");
            kit.expandHeld(kit.abs(12, 2, 1));
            kit.check(kit.recipesUsed(kit.abs(13, 3, 2)) == 64, "房屋的熔炉应带着它存的经验展开");
            kit.check(kit.orbsAround(elsewhere, 3) == 0, "再次展开时不应冒出经验球");
        });
    }

    /** A capsule file left over by a crash before saving does not block the retract (H3). */
    @GameTest(template = EMPTY)
    public static void leftoverCapsuleFileDoesNotBlockRetract(GameTestHelper helper) {
        new TestKit(helper, "orphan").run(kit -> {
            TestKit.House house = floorHouse(kit);
            kit.fill(kit.box(8, 2, 8, 10, 4, 10), Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));
            CapsuleRegistry.Expansion record = kit.record();
            Path leftover = kit.track(StructureFiles.file(kit.server, StructureFiles.capsuleName(record.id(), 1)));
            CompoundTag rescue = new CompoundTag();
            rescue.putString("test", "recovery");
            StructureFiles.write(leftover, rescue);

            kit.retract();
            kit.check(kit.record() == null, "收回应成功");
            kit.check(StructureFiles.read(leftover).equals(rescue), "重试必须保留原有救援文件");
            kit.check(kit.capsuleFile().getList("blocks", Tag.TAG_COMPOUND).size() == 9, "胶囊里应是那 9 块地板");
        });
    }

    @GameTest(template = EMPTY)
    public static void failedEntityRollbackPreservesRescueCapsule(GameTestHelper helper) {
        new TestKit(helper, "rescue").run(kit -> {
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.expand(floorHouse(kit), target.min());
            kit.spawnArmorStand(kit.center(9, 3, 9), new ItemStack(Items.GOLDEN_HELMET));
            var expansion = kit.record();
            Path rescue = kit.track(StructureFiles.file(kit.server, StructureFiles.capsuleName(expansion.id(), 1)));
            RejectArmorStands reject = new RejectArmorStands(kit.level);
            MinecraftForge.EVENT_BUS.register(reject);
            CapsuleOps.afterRetractChangeForTests = () -> {
                throw new IllegalStateException("测试注入的收回失败");
            };
            try {
                kit.expectError(kit::retract, "已保留救援胶囊");
            } finally {
                CapsuleOps.afterRetractChangeForTests = null;
                MinecraftForge.EVENT_BUS.unregister(reject);
            }
            CompoundTag saved = StructureFiles.read(rescue);
            kit.check(saved.getList("entities", Tag.TAG_COMPOUND).size() == 1, "救援文件须含未恢复的盔甲架");
            kit.check(expansion.equals(kit.record()), "回滚失败应保留展开记录");
            kit.retract();
            kit.check(StructureFiles.read(rescue).equals(saved), "重试不能覆盖救援文件");
            kit.check(DeployerItem.read(kit.capsule()).id().getPath().matches("capsule_[0-9a-f]{32}_[0-9]{1,10}"),
                    "重试胶囊必须保留桌面端识别的结构编号格式");
        });
    }

    @GameTest(template = EMPTY)
    public static void canceledPassengerSpawnRollsBack(GameTestHelper helper) {
        new TestKit(helper, "spawnfail").run(kit -> {
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.expand(floorHouse(kit), target.min());
            var cart = new MinecartChest(kit.level, kit.center(9, 3, 9).x, kit.center(9, 3, 9).y, kit.center(9, 3, 9).z);
            kit.check(kit.level.addFreshEntity(cart), "测试矿车须进入世界");
            var rider = kit.spawnArmorStand(kit.center(9, 3, 9), new ItemStack(Items.GOLDEN_HELMET));
            kit.check(rider.startRiding(cart, true), "盔甲架须乘坐矿车");
            TestKit.House vanilla = kit.houseFrom(target, null);
            kit.retract();
            kit.hold(vanilla.capsule());
            ListTag entries = kit.capsuleFile().getList("entities", Tag.TAG_COMPOUND);
            kit.check(entries.size() == 2 && entries.stream()
                    .anyMatch(entry -> ((CompoundTag) entry).getCompound("nbt").isEmpty()),
                    "原版模板应保存一条独立的空乘客记录");
            Map<BlockPos, BlockState> before = kit.snapshot(target);
            RejectArmorStands reject = new RejectArmorStands(kit.level);
            MinecraftForge.EVENT_BUS.register(reject);
            try {
                kit.expectError(() -> kit.expandHeld(target.min()), "无法放置房屋实体");
            } finally {
                MinecraftForge.EVENT_BUS.unregister(reject);
            }
            kit.assertUnchanged(before, "展开失败应恢复地形");
            kit.check(kit.entitiesIn(target).isEmpty(), "展开失败不应留下矿车或乘客");
            kit.check(DeployerItem.read(kit.capsule()).expanded() == null, "展开失败应保留未展开胶囊");
            kit.expandHeld(target.min());
            kit.check(kit.entitiesIn(target).stream().anyMatch(e -> e instanceof ArmorStand && e.isPassenger()),
                    "成功重试后盔甲架仍应乘坐矿车");
        });
    }

    @GameTest(template = EMPTY)
    public static void unknownPassengerTypeRollsBackExpansion(GameTestHelper helper) {
        new TestKit(helper, "loadfail").run(kit -> {
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            TestKit.House house = floorHouse(kit);
            Path file = StructureFiles.fileForId(kit.server, house.id());
            CompoundTag template = StructureFiles.read(file);
            var cart = new MinecartChest(kit.level, 0.5, 1, 0.5);
            CompoundTag nbt = new CompoundTag();
            kit.check(cart.save(nbt), "测试矿车应能保存");
            CompoundTag rider = new CompoundTag();
            rider.putString("id", "housebridge:unknown_test_entity");
            ListTag riders = new ListTag();
            riders.add(rider);
            nbt.put("Passengers", riders);
            CompoundTag entry = new CompoundTag();
            entry.put("nbt", nbt);
            entry.put("pos", nbt.getList("Pos", Tag.TAG_DOUBLE).copy());
            ListTag blockPos = new ListTag();
            blockPos.add(IntTag.valueOf(0));
            blockPos.add(IntTag.valueOf(1));
            blockPos.add(IntTag.valueOf(0));
            entry.put("blockPos", blockPos);
            ListTag entities = new ListTag();
            entities.add(entry);
            template.put("entities", entities);
            StructureFiles.overwrite(file, template);

            Map<BlockPos, BlockState> before = kit.snapshot(target);
            kit.expectError(() -> kit.expand(house, target.min()), "乘客未完整保存或恢复");
            kit.assertUnchanged(before, "读入乘客失败应恢复地形");
            kit.check(kit.entitiesIn(target).isEmpty(), "读入乘客失败不应放出矿车");
            kit.check(kit.capsuleFile().equals(template), "读入失败应保留原模板");
        });
    }

    public record RejectArmorStands(Level level) {
        @SubscribeEvent
        public void onJoin(EntityJoinLevelEvent event) {
            if (event.getLevel() == level && event.getEntity() instanceof ArmorStand) {
                event.setCanceled(true);
            }
        }
    }

    @GameTest(template = EMPTY)
    public static void sharedCapsuleSurvivesRetractAndOldDeletionQueue(GameTestHelper helper) {
        new TestKit(helper, "shared").run(kit -> {
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.expand(floorHouse(kit), target.min());
            kit.retract();
            ItemStack copy = kit.capsule().copy();
            var sharedId = DeployerItem.read(copy).id().toString();
            Path shared = StructureFiles.fileForId(kit.server, sharedId);
            kit.expandHeld(target.min());
            Path ground = StructureFiles.fileForId(kit.server, kit.record().backup());
            CapsuleRegistry.get(kit.server).deleteAfterSave(kit.level.dimension(), sharedId);
            kit.retract();
            kit.check(Files.isRegularFile(shared), "收回和旧的删除队列都不能清理共享胶囊");
            kit.check(!Files.exists(ground), "已成功保存的地形备份应清理");
            kit.hold(copy);
            kit.expandHeld(target.min());
            kit.check(kit.record() != null, "原有副本应仍可展开");
        });
    }

    /** The registry keeps footprints through save and load; a record without one is never retracted (T4, L6). */
    @GameTest(template = EMPTY)
    public static void registryKeepsFootprintAndRefusesBrokenRecord(GameTestHelper helper) {
        new TestKit(helper, "registry").run(kit -> {
            Vec3i size = new Vec3i(3, 4, 5);
            Footprint footprint = Footprint.none(size).plus(List.of(new BlockPos(0, 0, 0), new BlockPos(2, 3, 4), new BlockPos(1, 2, 3)));
            CapsuleRegistry original = new CapsuleRegistry();
            UUID id = UUID.randomUUID();
            original.add(new CapsuleRegistry.Expansion(id, kit.level.dimension(), kit.abs(8, 2, 8), size,
                    "housebridge:backup_test", footprint, kit.player.getUUID()));
            CapsuleRegistry loaded = CapsuleRegistry.load(original.save(new CompoundTag()));
            CapsuleRegistry.Expansion back = loaded.get(id);
            kit.check(back != null && back.origin().equals(kit.abs(8, 2, 8)) && back.size().equals(size)
                    && back.backup().equals("housebridge:backup_test") && back.owner().equals(kit.player.getUUID())
                    && back.dimension().equals(kit.level.dimension()), "存取后记录字段应不变");
            kit.check(back.footprint() != null && Arrays.equals(back.footprint().toLongArray(), footprint.toLongArray())
                    && back.footprint().count() == 3, "存取后房屋占用的格子应不变");

            // A damaged record (no footprint) must refuse to retract instead of treating it as empty.
            TestKit.House house = floorHouse(kit);
            Box target = kit.box(8, 2, 8, 10, 4, 10);
            kit.fill(target, Blocks.AIR);
            kit.expand(house, kit.abs(8, 2, 8));
            CapsuleRegistry live = CapsuleRegistry.get(kit.server);
            CapsuleRegistry.Expansion record = kit.record();
            live.remove(record.id());
            live.add(new CapsuleRegistry.Expansion(record.id(), record.dimension(), record.origin(), record.size(),
                    record.backup(), null, record.owner()));
            Map<BlockPos, BlockState> before = kit.snapshot(target);
            kit.expectError(kit::retract, "损坏");
            kit.assertUnchanged(before, "记录损坏时收回不应改动世界");
        });
    }

    /** A house that would stick out above the world is refused before anything happens. */
    @GameTest(template = EMPTY)
    public static void expandAboveBuildHeightRefused(GameTestHelper helper) {
        new TestKit(helper, "height").run(kit -> {
            TestKit.House house = kit.makeHouse(kit.abs(1, 2, 1));
            BlockPos top = new BlockPos(kit.abs(8, 2, 8).getX(), kit.level.getMaxBuildHeight() - 1, kit.abs(8, 2, 8).getZ());
            kit.expectError(() -> kit.prepare(house, top), "高度");
            kit.check(CapsuleOps.pending(kit.player) == null && kit.record() == null && kit.newFiles().isEmpty(), "报错时不应留下任何东西");
        });
    }

    /**
     * Not a check: times expand and retract of a full-size 64×256×64 house (hollow walls, a floor every 8 blocks,
     * 10 filled chests per floor) and logs milliseconds and heap growth. Runs in its own batch, far from the
     * other tests, and never fails the suite.
     */
    @GameTest(template = EMPTY, batch = "benchmark", required = false, timeoutTicks = 2400)
    public static void benchmarkFullSizeHouse(GameTestHelper helper) {
        new TestKit(helper, "bench").run(kit -> {
            BlockPos base = kit.abs(0, 1, 0);
            int height = Math.min(256, kit.level.getMaxBuildHeight() - base.getY());
            BlockPos sourceMin = base.offset(400, 0, 0);
            BlockPos targetMin = base.offset(400, 0, 200);
            Box source = new Box(sourceMin, sourceMin.offset(63, height - 1, 63));
            Box target = new Box(targetMin, targetMin.offset(63, height - 1, 63));
            kit.forceChunks(source);
            kit.forceChunks(target);
            int chests = 0;
            for (BlockPos pos : source.positions()) {
                BlockPos o = pos.subtract(source.min());
                boolean wall = o.getX() == 0 || o.getX() == 63 || o.getZ() == 0 || o.getZ() == 63;
                boolean floor = o.getY() % 8 == 0;
                if (wall || floor) {
                    kit.level.setBlock(pos, (wall ? Blocks.STONE_BRICKS : Blocks.OAK_PLANKS).defaultBlockState(), Block.UPDATE_CLIENTS | Block.UPDATE_KNOWN_SHAPE);
                } else if (o.getY() % 8 == 1 && o.getZ() == 2 && o.getX() % 6 == 2) {
                    kit.level.setBlock(pos, Blocks.CHEST.defaultBlockState(), Block.UPDATE_CLIENTS | Block.UPDATE_KNOWN_SHAPE);
                    kit.containerAt(pos).setItem(0, new ItemStack(Items.COBBLESTONE, 64));
                    chests++;
                }
            }
            TestKit.House house = kit.houseFrom(source, null);
            for (BlockPos pos : target.positions()) {
                if (pos.getY() == target.min().getY()) {
                    kit.level.setBlock(pos, Blocks.STONE.defaultBlockState(), Block.UPDATE_CLIENTS | Block.UPDATE_KNOWN_SHAPE);
                }
            }

            Runtime runtime = Runtime.getRuntime();
            long heap0 = runtime.totalMemory() - runtime.freeMemory();
            long start = System.nanoTime();
            kit.expand(house, targetMin);
            long expandMs = (System.nanoTime() - start) / 1_000_000;
            long heap1 = runtime.totalMemory() - runtime.freeMemory();
            start = System.nanoTime();
            kit.retract();
            long retractMs = (System.nanoTime() - start) / 1_000_000;
            long heap2 = runtime.totalMemory() - runtime.freeMemory();
            HouseBridge.LOGGER.info("[HouseBridge benchmark] box 64x{}x64, {} chests: expand {} ms (heap {} MB -> {} MB), retract {} ms (heap -> {} MB), max heap {} MB",
                    height, chests, expandMs, heap0 >> 20, heap1 >> 20, retractMs, heap2 >> 20, runtime.maxMemory() >> 20);
        });
    }

    /** A house that is just a 3×3 oak planks floor. */
    private static TestKit.House floorHouse(TestKit kit) {
        Box source = kit.box(1, 2, 1, 3, 4, 3);
        kit.fill(source, Blocks.AIR);
        kit.fill(kit.box(1, 2, 1, 3, 2, 3), Blocks.OAK_PLANKS);
        return kit.houseFrom(source, null);
    }

    /** The saved file holds every block of the box with the world's state, and the chest's items. */
    private static void assertFileMatchesWorld(TestKit kit, CompoundTag tag, BlockPos corner, Vec3i expectedSize,
                                               int expectedBlocks, BlockPos chestPos) {
        ListTag size = tag.getList("size", Tag.TAG_INT);
        kit.check(size.size() == 3 && new Vec3i(size.getInt(0), size.getInt(1), size.getInt(2)).equals(expectedSize),
                "size 应为 " + expectedSize.toShortString());
        ListTag palette = tag.getList("palette", Tag.TAG_COMPOUND);
        List<BlockState> states = new ArrayList<>();
        for (int i = 0; i < palette.size(); i++) {
            states.add(NbtUtils.readBlockState(kit.level.holderLookup(Registries.BLOCK), palette.getCompound(i)));
        }
        ListTag blocks = tag.getList("blocks", Tag.TAG_COMPOUND);
        kit.check(blocks.size() == expectedBlocks, "方块数应为 " + expectedBlocks + "，实际 " + blocks.size());
        boolean chestFound = false;
        for (int i = 0; i < blocks.size(); i++) {
            CompoundTag block = blocks.getCompound(i);
            ListTag pos = block.getList("pos", Tag.TAG_INT);
            BlockPos world = corner.offset(pos.getInt(0), pos.getInt(1), pos.getInt(2));
            BlockState saved = states.get(block.getInt("state"));
            kit.check(saved == kit.level.getBlockState(world),
                    world.toShortString() + " 文件里是 " + saved + "，世界里是 " + kit.level.getBlockState(world));
            if (world.equals(chestPos)) {
                chestFound = block.getCompound("nbt").getList("Items", Tag.TAG_COMPOUND).size() == 1;
            }
        }
        kit.check(chestFound, "箱子和里面的物品应一起保存");
    }
}
