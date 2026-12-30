package com.housebridge.core;

import net.minecraft.core.BlockPos;
import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.Clearable;
import net.minecraft.core.registries.Registries;
import net.minecraft.nbt.ListTag;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.ExperienceOrb;
import net.minecraft.world.entity.item.ItemEntity;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.LevelReader;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.entity.AbstractFurnaceBlockEntity;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructurePlaceSettings;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureProcessor;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureProcessorType;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureTemplate;
import net.minecraft.world.phys.Vec3;
import net.minecraftforge.common.capabilities.ForgeCapabilities;
import net.minecraftforge.items.IItemHandlerModifiable;

import javax.annotation.Nullable;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;

/** World access shared by selection, expand and retract, plus the busy lock from main.js and the permission check. */
public final class WorldOps {
    /** Placement writes blocks with their known shapes; the box boundary is updated separately afterwards. */
    private static final int PLACE_FLAGS = Block.UPDATE_CLIENTS | Block.UPDATE_KNOWN_SHAPE;
    private static boolean busy;

    private WorldOps() {
    }

    public static boolean busy() {
        return busy;
    }

    public static void lock(String busyMessage) {
        if (busy) {
            throw new HouseException(busyMessage);
        }
        busy = true;
    }

    public static void unlock() {
        busy = false;
    }

    /** Saving, expanding and retracting write files and change the world: singleplayer owner or operator level 2 only. */
    public static void requirePermission(ServerPlayer player) {
        MinecraftServer server = player.serverLevel().getServer();
        if (!server.isSingleplayerOwner(player.getGameProfile()) && !player.hasPermissions(2)) {
            throw new HouseException("需要管理员权限（2 级）才能保存选区、展开或收回房屋");
        }
    }

    /**
     * Fails without loading anything when the box leaves the build height or the box or the one-block shell
     * around it (touched by the boundary update) has an unloaded chunk.
     */
    public static void requireLoaded(ServerLevel level, Box box) {
        if (box.min().getY() < level.getMinBuildHeight() || box.max().getY() >= level.getMaxBuildHeight()) {
            throw new HouseException("区域超出世界高度范围（" + level.getMinBuildHeight() + " 到 " + (level.getMaxBuildHeight() - 1) + "）");
        }
        for (int cx = (box.min().getX() - 1) >> 4; cx <= (box.max().getX() + 1) >> 4; cx++) {
            for (int cz = (box.min().getZ() - 1) >> 4; cz <= (box.max().getZ() + 1) >> 4; cz++) {
                if (!level.getChunkSource().hasChunk(cx, cz)) {
                    throw new HouseException("区域有未加载区块，请靠近并等待加载");
                }
            }
        }
    }

    /** Non-air world blocks on the footprint, i.e. what an expansion would cover. */
    public static int countOverwritten(ServerLevel level, Box box, Footprint footprint) {
        int count = 0;
        for (BlockPos pos : box.positions()) {
            if (footprint.contains(pos.subtract(box.min())) && !level.getBlockState(pos).isAir()) {
                count++;
            }
        }
        return count;
    }

    /** Blocks and block entities (chest contents) of the box, without entities. */
    public static StructureTemplate capture(ServerLevel level, Box box, @Nullable Block ignore) {
        StructureTemplate template = new StructureTemplate();
        template.fillFromWorld(level, box.min(), box.size(), false, ignore);
        return template;
    }

    public static StructurePlaceSettings settings() {
        return new StructurePlaceSettings().setIgnoreEntities(true).setKeepLiquids(false).setKnownShape(true);
    }

    /** The template's blocks in the order placeInWorld would use (the access transformer opens palettes). */
    public static List<StructureTemplate.StructureBlockInfo> blocks(StructureTemplate template, BlockPos origin) {
        return settings().getRandomPalette(template.palettes, origin).blocks();
    }

    /**
     * Writes the template's blocks (with block entity data, container contents included) on the footprint
     * only, with their known shapes. World containers about to be replaced are emptied first (their items
     * are in a backup or a capsule), and drops that still appear inside the box are removed; drops outside
     * the box are never touched.
     */
    public static void placeBlocks(ServerLevel level, StructureTemplate template, BlockPos origin, Footprint footprint) {
        Box box = Box.at(origin, template.getSize());
        for (BlockPos pos : box.positions()) {
            if (footprint.contains(pos.subtract(box.min()))) {
                emptyContainer(level, pos);
            }
        }
        Set<UUID> dropsBefore = dropsInside(level, box);
        template.placeInWorld(level, origin, origin, settings().addProcessor(new FootprintFilter(footprint)),
                level.getRandom(), PLACE_FLAGS);
        sweepNewDrops(level, box, dropsBefore);
    }

    /**
     * After a box changed with known shapes, lets the world around it react with normal block updates:
     * a torch or sign on an outer wall that lost its support breaks and drops its item.
     */
    public static void updateBoundary(ServerLevel level, Box box) {
        for (BlockPos pos : box.positions()) {
            if (onBoundary(box, pos)) {
                BlockState state = level.getBlockState(pos);
                BlockPos immutable = pos.immutable();
                state.updateNeighbourShapes(level, immutable, Block.UPDATE_ALL);
                level.updateNeighborsAt(immutable, state.getBlock());
            }
        }
    }

    /** Sets a block without spilling its container contents (the caller has saved them) and without shape updates. */
    public static void setQuietly(ServerLevel level, BlockPos pos, BlockState state) {
        emptyContainer(level, pos);
        level.setBlock(pos, state, PLACE_FLAGS);
    }

    /** Item entities and experience orbs whose block position is inside the box. */
    public static Set<UUID> dropsInside(ServerLevel level, Box box) {
        Set<UUID> ids = new HashSet<>();
        for (Entity drop : drops(level, box)) {
            ids.add(drop.getUUID());
        }
        return ids;
    }

    /** Removes drops that appeared inside the box since {@code before} (spills of replaced blocks). */
    public static void sweepNewDrops(ServerLevel level, Box box, Set<UUID> before) {
        for (Entity drop : drops(level, box)) {
            if (!before.contains(drop.getUUID())) {
                drop.discard();
            }
        }
    }

    private static List<Entity> drops(ServerLevel level, Box box) {
        return level.getEntities((Entity) null, box.area(),
                e -> (e instanceof ItemEntity || e instanceof ExperienceOrb) && box.contains(e.blockPosition()));
    }

    /**
     * A template of just some positions of the box (blocks and block entities, as they are now), e.g. the
     * positions a retract is about to change, so they can be put back exactly.
     */
    public static StructureTemplate snapshot(ServerLevel level, Box box, Footprint positions) {
        TemplateWriter writer = new TemplateWriter(box.size());
        for (BlockPos pos : box.positions()) {
            BlockPos offset = pos.subtract(box.min());
            if (positions.contains(offset)) {
                BlockEntity entity = level.getBlockEntity(pos);
                writer.add(offset, level.getBlockState(pos), entity == null ? null : entity.saveWithId());
            }
        }
        StructureTemplate template = new StructureTemplate();
        template.load(level.holderLookup(Registries.BLOCK), writer.build(new ListTag()));
        return template;
    }

    /** Empties a container without reading it through getItem (which would roll an unopened loot table). */
    public static void emptyContainer(ServerLevel level, BlockPos pos) {
        BlockEntity entity = level.getBlockEntity(pos);
        if (entity == null) {
            return;
        }
        if (entity instanceof AbstractFurnaceBlockEntity furnace) {
            // onRemove would pop the stored recipe experience, which the saved NBT still carries.
            furnace.recipesUsed.clear();
        }
        if (entity instanceof Clearable clearable) {
            clearable.clearContent();
            return;
        }
        entity.getCapability(ForgeCapabilities.ITEM_HANDLER).ifPresent(handler -> {
            if (handler instanceof IItemHandlerModifiable slots) {
                for (int slot = 0; slot < slots.getSlots(); slot++) {
                    slots.setStackInSlot(slot, ItemStack.EMPTY);
                }
            }
        });
    }

    private static boolean onBoundary(Box box, BlockPos pos) {
        return pos.getX() == box.min().getX() || pos.getX() == box.max().getX()
                || pos.getY() == box.min().getY() || pos.getY() == box.max().getY()
                || pos.getZ() == box.min().getZ() || pos.getZ() == box.max().getZ();
    }

    /** Skips template blocks outside the footprint. Never serialized, so its type is only a placeholder. */
    private static final class FootprintFilter extends StructureProcessor {
        private final Footprint footprint;

        FootprintFilter(Footprint footprint) {
            this.footprint = footprint;
        }

        // original = the template block (template-relative position), placed = the same block at its world position.
        @Nullable
        @Override
        public StructureTemplate.StructureBlockInfo processBlock(LevelReader level, BlockPos offset, BlockPos pivot,
                                                                 StructureTemplate.StructureBlockInfo original,
                                                                 StructureTemplate.StructureBlockInfo placed,
                                                                 StructurePlaceSettings settings) {
            return footprint.contains(original.pos()) ? placed : null;
        }

        @Override
        protected StructureProcessorType<?> getType() {
            return StructureProcessorType.NOP;
        }
    }

    /** Flame particles along the box edges, sent only to this player. */
    public static void drawOutline(ServerPlayer player, ServerLevel level, Box box) {
        if (player.serverLevel() != level) {
            return;
        }
        for (Vec3 p : box.outline()) {
            level.sendParticles(player, ParticleTypes.FLAME, true, p.x, p.y, p.z, 1, 0, 0, 0, 0);
        }
    }

    /** Puts the stack in the inventory, or drops it at the player's feet when there is no room. */
    public static void give(ServerPlayer player, ItemStack stack) {
        player.getInventory().add(stack);
        if (!stack.isEmpty()) {
            ItemEntity drop = new ItemEntity(player.serverLevel(), player.getX(), player.getY(), player.getZ(), stack, 0, 0, 0);
            player.serverLevel().addFreshEntity(drop);
        }
    }
}
