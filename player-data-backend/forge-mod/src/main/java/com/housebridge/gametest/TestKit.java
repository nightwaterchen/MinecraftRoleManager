package com.housebridge.gametest;

import com.housebridge.core.Box;
import com.housebridge.core.CapsuleOps;
import com.housebridge.core.CapsuleRegistry;
import com.housebridge.core.HouseException;
import com.housebridge.core.PendingExpand;
import com.housebridge.core.PlayerStore;
import com.housebridge.core.StructureFiles;
import com.housebridge.item.DeployerItem;
import com.mojang.authlib.GameProfile;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Direction;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.gametest.framework.GameTestAssertException;
import net.minecraft.gametest.framework.GameTestHelper;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.network.chat.Component;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.players.ServerOpListEntry;
import net.minecraft.world.Container;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.ExperienceOrb;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.decoration.ArmorStand;
import net.minecraft.world.entity.decoration.ItemFrame;
import net.minecraft.world.entity.item.ItemEntity;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.GameType;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.entity.ChestBlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureTemplate;
import net.minecraft.world.phys.Vec3;
import net.minecraftforge.common.util.FakePlayer;
import net.minecraftforge.common.util.FakePlayerFactory;

import javax.annotation.Nullable;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;
import java.util.UUID;
import java.util.function.Consumer;
import java.util.stream.Collectors;
import java.util.stream.Stream;

/**
 * Per-test fixture: its own fake player (an operator unless asked otherwise), and cleanup of every file,
 * template, capsule record, entity and op entry the test made, even when the test fails half way.
 */
final class TestKit {
    private static final Block[] PATTERN = {Blocks.STONE, Blocks.GLASS, Blocks.OAK_PLANKS, Blocks.AIR, Blocks.GOLD_BLOCK};

    final GameTestHelper helper;
    final ServerLevel level;
    final MinecraftServer server;
    final FakePlayer player;
    private final Set<Path> filesAtStart;
    private final List<Path> files = new ArrayList<>();
    private final List<ResourceLocation> templates = new ArrayList<>();
    private final List<long[]> forced = new ArrayList<>();

    /** A house template written to generated/housebridge/structures, and the source box it was copied from. */
    record House(String id, Box source) {
        ItemStack capsule() {
            return DeployerItem.create(id, "测试小屋", source.size());
        }
    }

    TestKit(GameTestHelper helper, String name) {
        this(helper, name, true);
    }

    TestKit(GameTestHelper helper, String name, boolean operator) {
        this.helper = helper;
        this.level = helper.getLevel();
        this.server = level.getServer();
        UUID uuid = UUID.nameUUIDFromBytes(("housebridge-test:" + name).getBytes(StandardCharsets.UTF_8));
        this.player = FakePlayerFactory.get(level, new GameProfile(uuid, "hb_" + name));
        // Fake players are cached per server, so reset whatever an earlier run left behind.
        resetPlayer();
        setOperator(operator);
        Vec3 feet = Vec3.atBottomCenterOf(abs(5, 2, 13));
        player.setPos(feet.x, feet.y, feet.z);
        filesAtStart = ourFiles();
    }

    /** The GameTest server's default op level is 0 (PlayerList.op would grant nothing), so level 4 is set directly. */
    void setOperator(boolean operator) {
        server.getPlayerList().getOps().remove(player.getGameProfile());
        if (operator) {
            server.getPlayerList().getOps().add(new ServerOpListEntry(player.getGameProfile(), 4, false));
        }
    }

    BlockPos abs(int x, int y, int z) {
        return helper.absolutePos(new BlockPos(x, y, z));
    }

    Box box(int x1, int y1, int z1, int x2, int y2, int z2) {
        return new Box(abs(x1, y1, z1), abs(x2, y2, z2));
    }

    Vec3 center(int x, int y, int z) {
        return Vec3.atBottomCenterOf(abs(x, y, z));
    }

    /** A far away spot whose chunk nothing has loaded. */
    BlockPos far() {
        return abs(2, 2, 2).offset(1_000_000, 0, 1_000_000);
    }

    void check(boolean condition, String message) {
        if (!condition) {
            throw new GameTestAssertException(message);
        }
    }

    void expectError(Runnable action, String expectedText) {
        try {
            action.run();
        } catch (HouseException e) {
            check(e.getMessage().contains(expectedText), "错误信息应包含「" + expectedText + "」，实际：" + e.getMessage());
            return;
        }
        throw new GameTestAssertException("应当报错：" + expectedText);
    }

    // ---- blocks ----

    /** Fills the box with a mixed pattern that includes air. */
    void fillPattern(Box box, int seed) {
        for (BlockPos pos : box.positions()) {
            int index = Math.floorMod(pos.getX() * 3 + pos.getY() * 5 + pos.getZ() * 7 + seed, PATTERN.length);
            level.setBlockAndUpdate(pos, PATTERN[index].defaultBlockState());
        }
    }

    void fill(Box box, Block block) {
        for (BlockPos pos : box.positions()) {
            level.setBlockAndUpdate(pos, block.defaultBlockState());
        }
    }

    void set(BlockPos pos, Block block) {
        level.setBlockAndUpdate(pos, block.defaultBlockState());
    }

    /** Sets a block state exactly (no neighbour updates), e.g. a wall torch. */
    void place(BlockPos pos, BlockState state) {
        level.setBlock(pos, state, Block.UPDATE_CLIENTS);
    }

    BlockState state(BlockPos pos) {
        return level.getBlockState(pos);
    }

    /** Loads and force-loads the chunks of a box and its one-block shell (for areas outside the test structure). */
    void forceChunks(Box box) {
        for (int cx = (box.min().getX() - 1) >> 4; cx <= (box.max().getX() + 1) >> 4; cx++) {
            for (int cz = (box.min().getZ() - 1) >> 4; cz <= (box.max().getZ() + 1) >> 4; cz++) {
                level.setChunkForced(cx, cz, true);
                level.getChunk(cx, cz);
                forced.add(new long[]{cx, cz});
            }
        }
    }

    void putContainer(BlockPos pos, Block block, int slot, ItemStack stack) {
        level.setBlockAndUpdate(pos, block.defaultBlockState());
        containerAt(pos).setItem(slot, stack);
    }

    void putChestWithDiamonds(BlockPos pos) {
        putContainer(pos, Blocks.CHEST, 0, new ItemStack(Items.DIAMOND, 3));
    }

    Container containerAt(BlockPos pos) {
        check(level.getBlockEntity(pos) instanceof Container, "这里应有容器：" + pos.toShortString() + "，实际 " + state(pos));
        return (Container) level.getBlockEntity(pos);
    }

    int countIn(BlockPos pos, Item item) {
        Container container = containerAt(pos);
        int count = 0;
        for (int slot = 0; slot < container.getContainerSize(); slot++) {
            if (container.getItem(slot).is(item)) {
                count += container.getItem(slot).getCount();
            }
        }
        return count;
    }

    int diamondsIn(BlockPos pos) {
        return level.getBlockEntity(pos) instanceof ChestBlockEntity ? countIn(pos, Items.DIAMOND) : -1;
    }

    Map<BlockPos, BlockState> snapshot(Box box) {
        Map<BlockPos, BlockState> states = new HashMap<>();
        for (BlockPos pos : box.positions()) {
            states.put(pos.immutable(), level.getBlockState(pos));
        }
        return states;
    }

    void assertUnchanged(Map<BlockPos, BlockState> before, String what) {
        before.forEach((pos, state) -> check(level.getBlockState(pos) == state,
                what + "：" + pos.toShortString() + " 应为 " + state + "，实际 " + level.getBlockState(pos)));
    }

    // ---- player ----

    void give(ItemStack... stacks) {
        for (ItemStack stack : stacks) {
            player.getInventory().add(stack.copy());
        }
    }

    /** Main inventory plus offhand, by item. */
    int count(Item item) {
        int count = 0;
        for (ItemStack stack : inventory()) {
            if (stack.is(item)) {
                count += stack.getCount();
            }
        }
        return count;
    }

    private List<ItemStack> inventory() {
        List<ItemStack> slots = new ArrayList<>(player.getInventory().items);
        slots.addAll(player.getInventory().offhand);
        return slots;
    }

    private void take(Item item, int count) {
        for (ItemStack stack : inventory()) {
            if (count > 0 && stack.is(item)) {
                count -= stack.split(count).getCount();
            }
        }
        check(count == 0, "背包里的 " + item + " 不够");
    }

    /** Breaks a block the way a survival player would, handing its item over instead of dropping it. */
    void mine(BlockPos pos) {
        BlockState state = level.getBlockState(pos);
        place(pos, Blocks.AIR.defaultBlockState());
        give(new ItemStack(state.getBlock().asItem()));
    }

    /** Places one of the player's own blocks, taking the item from the inventory. */
    void placeOwn(BlockPos pos, Block block) {
        take(block.asItem(), 1);
        place(pos, block.defaultBlockState());
    }

    /** Moves {@code count} of the player's items into a container slot. */
    void storeFromInventory(BlockPos pos, int slot, Item item, int count) {
        take(item, count);
        containerAt(pos).setItem(slot, new ItemStack(item, count));
    }

    // ---- entities ----

    ArmorStand spawnArmorStand(Vec3 at, @Nullable ItemStack helmet) {
        ArmorStand stand = new ArmorStand(level, at.x, at.y, at.z);
        if (helmet != null) {
            stand.setItemSlot(EquipmentSlot.HEAD, helmet);
        }
        level.addFreshEntity(stand);
        return stand;
    }

    /** An item frame at {@code pos} facing {@code facing}, hanging on the block behind it. */
    ItemFrame spawnItemFrame(BlockPos pos, Direction facing, ItemStack item) {
        ItemFrame frame = new ItemFrame(level, pos, facing);
        frame.setItem(item);
        level.addFreshEntity(frame);
        return frame;
    }

    <T extends Entity> T spawn(EntityType<T> type, Vec3 at, @Nullable String name) {
        T entity = type.create(level);
        check(entity != null, "无法生成 " + type);
        entity.moveTo(at.x, at.y, at.z, 0, 0);
        if (name != null) {
            entity.setCustomName(Component.literal(name));
        }
        level.addFreshEntity(entity);
        return entity;
    }

    /** Adds an entity built by the caller (vehicles, paintings) to the world. */
    <T extends Entity> T add(T entity) {
        level.addFreshEntity(entity);
        return entity;
    }

    /** Item entities within {@code margin} blocks of the box. */
    List<ItemEntity> itemsAround(Box box, int margin) {
        return level.getEntitiesOfClass(ItemEntity.class, box.area().inflate(margin));
    }

    /** Experience orbs within {@code margin} blocks of the box. */
    int orbsAround(Box box, int margin) {
        return level.getEntitiesOfClass(ExperienceOrb.class, box.area().inflate(margin)).size();
    }

    /** Entities whose position is in the box, counted per type id. */
    Map<String, Integer> typeCounts(Box box) {
        Map<String, Integer> counts = new TreeMap<>();
        for (Entity entity : entitiesIn(box)) {
            counts.merge(EntityType.getKey(entity.getType()).toString(), 1, Integer::sum);
        }
        return counts;
    }

    private static final String GOLD_RECIPE = "minecraft:gold_ingot_from_smelting_raw_gold";

    /** Gives a furnace stored experience, as if it had smelted {@code count} raw gold. */
    void setRecipesUsed(BlockPos pos, int count) {
        BlockEntity furnace = level.getBlockEntity(pos);
        check(furnace != null, "这里应有熔炉：" + pos.toShortString());
        CompoundTag tag = furnace.saveWithId();
        CompoundTag used = new CompoundTag();
        used.putInt(GOLD_RECIPE, count);
        tag.put("RecipesUsed", used);
        furnace.load(tag);
    }

    int recipesUsed(BlockPos pos) {
        BlockEntity furnace = level.getBlockEntity(pos);
        return furnace == null ? -1 : furnace.saveWithId().getCompound("RecipesUsed").getInt(GOLD_RECIPE);
    }

    ItemEntity spawnItem(Vec3 at, ItemStack stack) {
        ItemEntity item = new ItemEntity(level, at.x, at.y, at.z, stack, 0, 0, 0);
        level.addFreshEntity(item);
        return item;
    }

    /** Non-player entities whose position is inside the box. */
    List<Entity> entitiesIn(Box box) {
        return level.getEntities((Entity) null, box.area(), e -> !(e instanceof Player) && box.area().contains(e.position()));
    }

    void discardEntitiesIn(Box box) {
        entitiesIn(box).forEach(Entity::discard);
    }

    // ---- houses and capsules ----

    /** A 3×3×3 house copied from a patterned source box (air included). */
    House makeHouse(BlockPos sourceMin) {
        Box source = new Box(sourceMin, sourceMin.offset(2, 2, 2));
        fillPattern(source, 1);
        return houseFrom(source, null);
    }

    /** Writes the source box (blocks, block entities and entities) as a house template, like house-import does. */
    House houseFrom(Box source, @Nullable Block ignore) {
        StructureTemplate template = new StructureTemplate();
        template.fillFromWorld(level, source.min(), source.size(), true, ignore);
        String name = "h" + UUID.randomUUID().toString().replace("-", "");
        Path file = track(StructureFiles.file(server, name));
        StructureFiles.write(file, template.save(new CompoundTag()));
        String id = StructureFiles.id(name);
        templates.add(new ResourceLocation(id));
        return new House(id, source);
    }

    /** Puts a new capsule in the main hand; whatever was there moves into the inventory. */
    void holdCapsule(House house) {
        hold(house.capsule());
    }

    void hold(ItemStack stack) {
        ItemStack previous = player.getMainHandItem().copy();
        player.setItemInHand(InteractionHand.MAIN_HAND, stack);
        if (!previous.isEmpty()) {
            player.getInventory().add(previous);
        }
    }

    ItemStack capsule() {
        return player.getMainHandItem();
    }

    PendingExpand prepare(House house, BlockPos origin) {
        holdCapsule(house);
        return CapsuleOps.prepare(player, InteractionHand.MAIN_HAND, origin);
    }

    /** prepare + confirm with a fresh capsule of {@code house}. */
    PendingExpand expand(House house, BlockPos origin) {
        holdCapsule(house);
        return expandHeld(origin);
    }

    /** prepare + confirm with the capsule already in the main hand. */
    PendingExpand expandHeld(BlockPos origin) {
        PendingExpand pending = CapsuleOps.prepare(player, InteractionHand.MAIN_HAND, origin);
        CapsuleOps.confirm(player, pending.token());
        return pending;
    }

    void retract() {
        CapsuleOps.retract(player, InteractionHand.MAIN_HAND);
    }

    @Nullable
    CapsuleRegistry.Expansion record() {
        DeployerItem.House house = DeployerItem.read(capsule());
        return house == null || house.expanded() == null ? null : CapsuleRegistry.get(server).get(house.expanded().id());
    }

    /** The structure file the capsule in hand points at (a packed capsule after a retract). */
    CompoundTag capsuleFile() {
        DeployerItem.House house = DeployerItem.read(capsule());
        check(house != null, "手里应是胶囊");
        return StructureFiles.read(StructureFiles.fileForId(server, house.id().toString()));
    }

    // ---- bookkeeping ----

    /**
     * Everything countable in the given boxes plus the player's inventory: blocks and items counted as their
     * item (so mining a block or placing one keeps the count), other entities by type.
     */
    Map<String, Integer> totals(Box... boxes) {
        Map<String, Integer> totals = new TreeMap<>();
        for (ItemStack stack : inventory()) {
            add(totals, stack);
        }
        for (Box box : boxes) {
            for (BlockPos pos : box.positions()) {
                BlockState state = level.getBlockState(pos);
                if (!state.isAir()) {
                    Item item = state.getBlock().asItem();
                    totals.merge(item != Items.AIR ? "item:" + BuiltInRegistries.ITEM.getKey(item)
                            : "block:" + BuiltInRegistries.BLOCK.getKey(state.getBlock()), 1, Integer::sum);
                }
                if (level.getBlockEntity(pos) instanceof Container container) {
                    for (int slot = 0; slot < container.getContainerSize(); slot++) {
                        add(totals, container.getItem(slot));
                    }
                }
            }
            for (Entity entity : entitiesIn(box)) {
                addEntity(totals, entity);
            }
        }
        return totals;
    }

    /** An entity with whatever it carries: gear, frame item, cart or boat contents, riders; orbs as experience. */
    private static void addEntity(Map<String, Integer> totals, Entity entity) {
        if (entity instanceof ItemEntity item) {
            add(totals, item.getItem());
            return;
        }
        if (entity instanceof ExperienceOrb orb) {
            totals.merge("xp", orb.getValue(), Integer::sum);
            return;
        }
        totals.merge("entity:" + EntityType.getKey(entity.getType()), 1, Integer::sum);
        if (entity instanceof LivingEntity living) {
            for (EquipmentSlot slot : EquipmentSlot.values()) {
                add(totals, living.getItemBySlot(slot));
            }
        }
        if (entity instanceof ItemFrame frame) {
            add(totals, frame.getItem());
        }
        if (entity instanceof Container container) {
            for (int slot = 0; slot < container.getContainerSize(); slot++) {
                add(totals, container.getItem(slot));
            }
        }
    }

    static void add(Map<String, Integer> totals, String key, int count) {
        totals.merge(key, count, Integer::sum);
    }

    private static void add(Map<String, Integer> totals, ItemStack stack) {
        if (!stack.isEmpty()) {
            totals.merge("item:" + BuiltInRegistries.ITEM.getKey(stack.getItem()), stack.getCount(), Integer::sum);
        }
    }

    Path track(Path file) {
        files.add(file);
        return file;
    }

    Set<Path> files(String prefix) {
        Path directory = StructureFiles.directory(server);
        if (!Files.isDirectory(directory)) {
            return Set.of();
        }
        try (Stream<Path> stream = Files.list(directory)) {
            return stream.filter(p -> p.getFileName().toString().startsWith(prefix)).collect(Collectors.toSet());
        } catch (IOException e) {
            throw new GameTestAssertException("无法列出结构目录：" + e);
        }
    }

    /** selection_, backup_ and capsule_ files written since this kit was created. */
    Set<Path> newFiles() {
        Set<Path> now = ourFiles();
        now.removeAll(filesAtStart);
        return now;
    }

    Set<Path> newFiles(String prefix) {
        return newFiles().stream().filter(p -> p.getFileName().toString().startsWith(prefix)).collect(Collectors.toSet());
    }

    private Set<Path> ourFiles() {
        Set<Path> all = new HashSet<>(files("selection_"));
        all.addAll(files("backup_"));
        all.addAll(files("capsule_"));
        return all;
    }

    /** Runs the test body, always cleans up, and marks success if nothing failed. */
    void run(Consumer<TestKit> body) {
        try {
            body.accept(this);
        } finally {
            cleanup();
        }
        helper.succeed();
    }

    private void cleanup() {
        CapsuleOps.afterRetractChangeForTests = null;
        CapsuleRegistry registry = CapsuleRegistry.get(server);
        for (CapsuleRegistry.Expansion expansion : registry.all()) {
            if (expansion.owner().equals(player.getUUID())) {
                registry.remove(expansion.id());
            }
        }
        for (Path file : newFiles()) {
            String name = file.getFileName().toString();
            if (name.startsWith("capsule_")) {
                server.getStructureManager().remove(new ResourceLocation(StructureFiles.id(name.substring(0, name.length() - 4))));
            }
            StructureFiles.deleteQuietly(file);
        }
        files.forEach(StructureFiles::deleteQuietly);
        templates.forEach(id -> server.getStructureManager().remove(id));
        discardEntitiesIn(box(0, 0, 0, 15, 16, 15));
        forced.forEach(chunk -> level.setChunkForced((int) chunk[0], (int) chunk[1], false));
        server.getPlayerList().getOps().remove(player.getGameProfile());
        resetPlayer();
    }

    private void resetPlayer() {
        CapsuleOps.forget(player.getUUID());
        PlayerStore.clear(player);
        player.getInventory().clearContent();
        player.setGameMode(GameType.SURVIVAL);
    }
}
