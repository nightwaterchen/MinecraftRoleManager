package com.housebridge.core;

import com.housebridge.HouseBridge;
import com.housebridge.core.CapsuleRegistry.Expansion;
import com.housebridge.item.DeployerItem;
import net.minecraft.core.BlockPos;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.LiquidBlock;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureTemplate;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureTemplateManager;

import javax.annotation.Nullable;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.ThreadLocalRandom;

/**
 * House capsule: expand a house from the capsule item and pack it back up. No materials are involved.
 * Plain server methods: the item, the packets and the GameTests all call these.
 */
public final class CapsuleOps {
    /** GameTests set this to throw after a retract has changed the world, to exercise the put-back. Null otherwise. */
    @Nullable
    public static Runnable afterRetractChangeForTests;

    private static final Map<UUID, PendingExpand> PENDING = new HashMap<>();

    private CapsuleOps() {
    }

    /**
     * Checks an expansion at {@code origin} (the house's lowest north-west corner) and remembers it until it is
     * confirmed. Nothing changes yet; {@link PendingExpand#overwritten()} tells whether a confirm screen is needed.
     */
    public static PendingExpand prepare(ServerPlayer player, InteractionHand hand, BlockPos origin) {
        if (WorldOps.busy()) {
            throw new HouseException("另一项房屋操作正在进行，请稍后再右键胶囊");
        }
        // A new right-click replaces any earlier unanswered expansion, even if this one fails.
        PENDING.remove(player.getUUID());
        WorldOps.requirePermission(player);
        DeployerItem.House house = DeployerItem.read(player.getItemInHand(hand));
        if (house == null) {
            throw new HouseException("胶囊缺少房屋编号，请用后端重新导入房屋");
        }
        if (house.expanded() != null) {
            throw new HouseException("这个胶囊已经展开在 " + house.expanded().where() + "，潜行右键收回后才能再展开");
        }
        ServerLevel level = player.serverLevel();
        StructureTemplate template = loadHouse(level.getServer(), house.id());
        if (house.standingOffset() != null) {
            int offset = house.standingOffset();
            if (offset < 0 || offset > template.getSize().getY()) {
                throw new HouseException("胶囊的地基高度超出房屋范围");
            }
            origin = new BlockPos(origin.getX(), player.blockPosition().getY() - offset, origin.getZ());
        }
        Box box = Box.at(origin, template.getSize());
        WorldOps.requireLoaded(level, box);
        requireFree(level, box);
        Footprint footprint = Footprint.of(template.getSize(), WorldOps.blocks(template, box.min()), house.standingOffset() != null);
        long token = ThreadLocalRandom.current().nextLong();
        PendingExpand pending = new PendingExpand(token, level.dimension(), box, house.id(), house.name(), hand,
                footprint.count(), WorldOps.countOverwritten(level, box, footprint), house.standingOffset());
        PENDING.put(player.getUUID(), pending);
        WorldOps.drawOutline(player, level, box);
        return pending;
    }

    @Nullable
    public static PendingExpand pending(ServerPlayer player) {
        return PENDING.get(player.getUUID());
    }

    public static void forget(UUID player) {
        PENDING.remove(player);
    }

    public static void forgetAll() {
        PENDING.clear();
    }

    /** "取消": drops the pending expansion, changes nothing else. */
    public static void cancel(ServerPlayer player, long token) {
        PendingExpand pending = PENDING.get(player.getUUID());
        if (pending != null && pending.token() == token) {
            PENDING.remove(player.getUUID());
        }
    }

    /**
     * Expands: backs up the whole box, places the selected blocks (including any explicit room air) and its
     * entities, records the expansion and marks the capsule. The capsule is not consumed.
     */
    public static void confirm(ServerPlayer player, long token) {
        if (WorldOps.busy()) {
            throw new HouseException("另一项操作正在进行，请稍后重试");
        }
        PendingExpand pending = PENDING.get(player.getUUID());
        if (pending == null || pending.token() != token) {
            throw new HouseException("展开确认已失效，请重新用胶囊右键");
        }
        // Consumed before any other check, so a second click on the same screen can never expand again.
        PENDING.remove(player.getUUID());
        WorldOps.requirePermission(player);

        ItemStack stack = player.getItemInHand(pending.hand());
        DeployerItem.House house = DeployerItem.read(stack);
        if (house == null || !house.id().equals(pending.house()) || house.expanded() != null
                || !java.util.Objects.equals(house.standingOffset(), pending.standingOffset())) {
            throw new HouseException("胶囊已不在手中或已经展开，请重新右键");
        }
        MinecraftServer server = player.serverLevel().getServer();
        ServerLevel level = server.getLevel(pending.dimension());
        if (level == null) {
            throw new HouseException("展开所在的维度不存在");
        }
        StructureTemplate template = loadHouse(server, house.id());
        Box box = Box.at(pending.box().min(), template.getSize());
        WorldOps.requireLoaded(level, box);
        requireFree(level, box);
        Footprint footprint = Footprint.of(template.getSize(), WorldOps.blocks(template, box.min()), house.standingOffset() != null);
        CapsuleRegistry registry = CapsuleRegistry.get(server);
        UUID id = UUID.randomUUID();

        WorldOps.lock("另一项操作正在进行，请稍后重试");
        StructureTemplate backup = null;
        Path backupFile = null;
        Set<UUID> entitiesBefore = Set.of();
        boolean placing = false;
        try {
            backup = WorldOps.capture(level, box, null);
            String backupName = StructureFiles.newName("backup");
            Path written = StructureFiles.file(server, backupName);
            StructureFiles.write(written, backup.save(new CompoundTag()));
            // Only a file this call wrote may be deleted by the put-back below.
            backupFile = written;
            entitiesBefore = entityIds(level, box);
            placing = true;
            WorldOps.placeBlocks(level, template, box.min(), footprint);
            WorldOps.updateBoundary(level, box);
            EntityCapture.spawn(level, template, box.min());
            registry.add(new Expansion(id, level.dimension(), box.min(), box.size(), StructureFiles.id(backupName),
                    footprint, player.getUUID()));
            DeployerItem.markExpanded(stack, new DeployerItem.Expanded(id, level.dimension(), box.min()));
        } catch (Throwable e) {
            if (backupFile != null) {
                undoExpand(player, level, box, footprint, placing ? backup : null, entitiesBefore, backupFile, registry, id, stack);
            }
            throw e;
        } finally {
            WorldOps.unlock();
        }
        saveNow(server, level);
        Messages.send(player, "房屋已展开在 " + box.min().getX() + " " + box.min().getY() + " " + box.min().getZ()
                + "。潜行右键胶囊可以把它收回。");
    }

    /**
     * Packs an expanded house back up, comparing the box with the ground backup taken before expanding:
     * <ul>
     * <li>positions the house wrote: the current block is packed, then the ground comes back;</li>
     * <li>other positions now holding a different, non-air block: placed by the player, packed, set to air
     * (the player already took what stood there; bringing the ground back would duplicate it);</li>
     * <li>other positions dug to air: stay air (no ore farming);</li>
     * <li>other positions with the same block as before: untouched and not packed.</li>
     * </ul>
     * Non-player entities in the box are packed too (unnamed hostile mobs only if the player's option says so).
     * The capsule file is written before the world changes; any failure puts the box back and keeps the record.
     */
    public static void retract(ServerPlayer player, InteractionHand hand) {
        if (WorldOps.busy()) {
            throw new HouseException("另一项房屋操作正在进行，请稍后重试");
        }
        ItemStack stack = player.getItemInHand(hand);
        DeployerItem.House house = DeployerItem.read(stack);
        if (house == null || house.expanded() == null) {
            throw new HouseException("胶囊还没有展开");
        }
        WorldOps.requirePermission(player);
        MinecraftServer server = player.serverLevel().getServer();
        CapsuleRegistry registry = CapsuleRegistry.get(server);
        Expansion record = registry.get(house.expanded().id());
        if (record == null) {
            throw new HouseException("这个胶囊已经收回过了：复制出来的胶囊在第一次收回后就失效了");
        }
        if (!player.serverLevel().dimension().equals(record.dimension())) {
            throw new HouseException("房屋展开在 " + record.dimension().location() + "，请回到那里再收回");
        }
        Footprint footprint = record.footprint();
        if (footprint == null) {
            throw new HouseException("这条展开记录缺少房屋占用的格子（记录已损坏），不能安全收回；请保留存档副本");
        }
        ServerLevel level = player.serverLevel();
        Box box = record.box();
        WorldOps.requireLoaded(level, box);
        Path backupFile = StructureFiles.fileForId(server, record.backup());
        if (!Files.isRegularFile(backupFile)) {
            throw new HouseException("展开前的地形备份不见了，无法收回");
        }
        StructureTemplate ground = StructureFiles.readTemplate(level, backupFile);
        BlockState[] before = statesByIndex(ground, box);
        boolean hostiles = PlayerStore.includeHostiles(player);

        WorldOps.lock("另一项房屋操作正在进行，请稍后重试");
        try {
            // State compares decide; block entity NBT is only saved for the positions that get packed.
            TemplateWriter capsule = new TemplateWriter(box.size());
            // An empty cellar stays empty on the next deployment. Never turn outside air, removed
            // terrain or a wall the player just mined into a new terrain-clearing position.
            Set<BlockPos> rooms = new HashSet<>();
            if (house.standingOffset() != null) {
                for (var info : WorldOps.blocks(loadHouse(server, house.id()), box.min())) {
                    if (info.state().isAir()) rooms.add(info.pos());
                }
            }
            List<BlockPos> toAir = new ArrayList<>();
            for (BlockPos pos : box.positions()) {
                BlockPos offset = pos.subtract(box.min());
                BlockState now = level.getBlockState(pos);
                if (footprint.contains(offset)) {
                    if (!now.isAir() && !isFlowing(now)) {
                        capsule.add(offset, now, blockEntityTag(level, pos));
                    } else if (now.isAir() && rooms.contains(offset)) {
                        capsule.add(offset, Blocks.AIR.defaultBlockState(), null);
                    }
                } else if (!now.isAir() && now.getBlock() != before[box.index(offset)].getBlock()) {
                    if (!isFlowing(now)) {
                        capsule.add(offset, now, blockEntityTag(level, pos));
                    }
                    toAir.add(pos.immutable());
                }
            }
            EntityCapture entities = EntityCapture.of(level, box, hostiles);
            int packs = house.packs() + 1;
            String capsuleName = StructureFiles.capsuleName(record.id(), packs);
            Path capsuleFile = StructureFiles.file(server, capsuleName);
            if (Files.exists(capsuleFile)) {
                // A previous failed rollback may have left the only copy of some contents here.
                capsuleName = StructureFiles.capsuleName(UUID.randomUUID(), packs);
                capsuleFile = StructureFiles.file(server, capsuleName);
            }

            // Only the positions about to change are remembered for a put-back.
            List<BlockPos> airOffsets = new ArrayList<>();
            for (BlockPos pos : toAir) {
                airOffsets.add(pos.subtract(box.min()));
            }
            Footprint changing = footprint.plus(airOffsets);
            StructureTemplate current = WorldOps.snapshot(level, box, changing);
            Set<UUID> dropsBefore = WorldOps.dropsInside(level, box);
            StructureFiles.write(capsuleFile, capsule.build(entities.entries()));
            try {
                entities.removeFromWorld();
                WorldOps.placeBlocks(level, ground, box.min(), footprint);
                for (BlockPos pos : toAir) {
                    WorldOps.setQuietly(level, pos, Blocks.AIR.defaultBlockState());
                }
                WorldOps.sweepNewDrops(level, box, dropsBefore);
                WorldOps.updateBoundary(level, box);
                if (afterRetractChangeForTests != null) {
                    afterRetractChangeForTests.run();
                }
            } catch (Throwable e) {
                try {
                    putBack(level, box, current, changing, entities);
                } catch (Throwable restoreError) {
                    e.addSuppressed(restoreError);
                    HouseBridge.LOGGER.error("HouseBridge could not put back a failed retract; capsule kept at {}", capsuleFile, e);
                    throw new HouseException("收回失败且自动恢复未完成；已保留救援胶囊 "
                            + capsuleFile.getFileName() + "。请先退出并保留此存档副本。", e);
                }
                StructureFiles.deleteQuietly(capsuleFile);
                throw e;
            }

            DeployerItem.repack(stack, StructureFiles.id(capsuleName), packs);
            registry.remove(record.id());
            registry.deleteAfterSave(record.dimension(), record.backup());
            saveNow(server, level);
            Messages.send(player, "已收回：方块 " + capsule.count() + "、实体 " + entities.count()
                    + (entities.hostilesLeft() > 0 ? "（留下 " + entities.hostilesLeft() + " 个敌对生物）" : ""));
        } finally {
            WorldOps.unlock();
        }
    }

    /** Saves players, the capsule registry and this dimension now, as an autosave would. */
    private static void saveNow(MinecraftServer server, ServerLevel level) {
        server.getPlayerList().saveAll();
        server.overworld().getDataStorage().save();
        level.save(null, false, false);
    }

    /** Called after a dimension was saved: ground backups of retracted houses can go now. */
    public static void deleteSavedBackups(ServerLevel level) {
        MinecraftServer server = level.getServer();
        for (String id : CapsuleRegistry.get(server).takeDeletions(level.dimension())) {
            if (!id.startsWith(StructureFiles.id("backup_"))) {
                continue;
            }
            try {
                StructureFiles.deleteQuietly(StructureFiles.fileForId(server, id));
            } catch (HouseException e) {
                HouseBridge.LOGGER.warn("Ignoring invalid backup id {}", id);
            }
        }
    }

    private static void requireFree(ServerLevel level, Box box) {
        Expansion other = CapsuleRegistry.get(level.getServer()).overlapping(level.dimension(), box);
        if (other != null) {
            throw new HouseException("这里和已经展开的房屋（" + other.origin().getX() + " " + other.origin().getY() + " "
                    + other.origin().getZ() + "）重叠，请换个位置或先收回那一处");
        }
    }

    private static BlockState[] statesByIndex(StructureTemplate ground, Box box) {
        BlockState[] states = new BlockState[box.volume()];
        Arrays.fill(states, Blocks.AIR.defaultBlockState());
        for (StructureTemplate.StructureBlockInfo info : WorldOps.blocks(ground, box.min())) {
            states[box.index(info.pos())] = info.state();
        }
        return states;
    }

    @Nullable
    private static CompoundTag blockEntityTag(ServerLevel level, BlockPos pos) {
        BlockEntity entity = level.getBlockEntity(pos);
        return entity == null ? null : entity.saveWithId();
    }

    /** Flowing liquid left over in the box is just cleared, not packed. */
    private static boolean isFlowing(BlockState state) {
        return state.getBlock() instanceof LiquidBlock && !state.getFluidState().isSource();
    }

    private static Set<UUID> entityIds(ServerLevel level, Box box) {
        Set<UUID> ids = new HashSet<>();
        for (Entity entity : level.getEntities((Entity) null, box.area(), e -> !(e instanceof Player))) {
            ids.add(entity.getUUID());
        }
        return ids;
    }

    private static StructureTemplate loadHouse(MinecraftServer server, ResourceLocation id) {
        StructureTemplateManager manager = server.getStructureManager();
        StructureTemplate template = manager.get(id).orElse(null);
        if (template == null) {
            // get() caches misses; forget it so the house works once the file is in place.
            manager.remove(id);
            throw new HouseException("找不到房屋结构 " + id + "，请检查存档备份或用后端重新导入房屋");
        }
        return template;
    }

    /** A failed expansion: ground back on the footprint, the house's entities removed, no record, capsule unmarked. */
    private static void undoExpand(ServerPlayer player, ServerLevel level, Box box, Footprint footprint,
                                   @Nullable StructureTemplate touchedGround, Set<UUID> entitiesBefore, Path backupFile,
                                   CapsuleRegistry registry, UUID id, ItemStack stack) {
        try {
            if (touchedGround != null) {
                for (Entity entity : level.getEntities((Entity) null, box.area(), e -> !(e instanceof Player))) {
                    if (!entitiesBefore.contains(entity.getUUID()) && !entity.isPassenger()) {
                        EntityCapture.removeQuietly(entity);
                    }
                }
                WorldOps.placeBlocks(level, touchedGround, box.min(), footprint);
                WorldOps.updateBoundary(level, box);
            }
            registry.remove(id);
            DeployerItem.clearExpanded(stack);
            StructureFiles.deleteQuietly(backupFile);
        } catch (Throwable restoreError) {
            HouseBridge.LOGGER.error("HouseBridge could not undo a failed expansion; backup kept at {}", backupFile, restoreError);
            Messages.send(player, "自动恢复未完成，保留了地形备份；请先退出并保留此存档副本。");
        }
    }

    /** A failed retract: the changed positions exactly as they were just before, entities back, record kept. */
    private static void putBack(ServerLevel level, Box box, StructureTemplate current, Footprint changing,
                                EntityCapture entities) {
        WorldOps.placeBlocks(level, current, box.min(), changing);
        entities.restoreToWorld(level);
        WorldOps.updateBoundary(level, box);
    }
}
