package com.housebridge.core;

import net.minecraft.core.BlockPos;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.DoubleTag;
import net.minecraft.nbt.IntTag;
import net.minecraft.nbt.ListTag;
import net.minecraft.nbt.Tag;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.monster.Enemy;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureTemplate;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.Vec3;
import net.minecraftforge.entity.PartEntity;

import java.util.ArrayList;
import java.util.List;

/**
 * The non-player entities standing in a box, saved as vanilla structure-template entity entries
 * ({pos, blockPos, nbt}, positions relative to the box). Passengers ride along inside their vehicle's NBT.
 * Unnamed hostile mobs are left out unless the player's option asks for them.
 */
public final class EntityCapture {
    private record Packed(Entity root, CompoundTag entry) {
    }

    private final List<Packed> packed = new ArrayList<>();
    private int hostilesLeft;

    private EntityCapture() {
    }

    public static EntityCapture of(ServerLevel level, Box box, boolean includeHostiles) {
        EntityCapture capture = new EntityCapture();
        AABB area = box.area();
        BlockPos min = box.min();
        for (Entity entity : level.getEntities((Entity) null, area, e -> !(e instanceof Player) && area.contains(e.position()))) {
            // Passengers travel inside their vehicle; parts belong to their parent; some entities never save.
            if (entity.isPassenger() || entity instanceof PartEntity<?> || !entity.shouldBeSaved()) {
                continue;
            }
            if (entity instanceof Enemy && !entity.hasCustomName() && !includeHostiles) {
                capture.hostilesLeft++;
                continue;
            }
            CompoundTag nbt = new CompoundTag();
            if (!entity.save(nbt)) {
                continue;
            }
            requirePassengerTree(entity, nbt, true);
            Vec3 relative = entity.position().subtract(min.getX(), min.getY(), min.getZ());
            BlockPos relativeBlock = entity.blockPosition().subtract(min);
            CompoundTag entry = new CompoundTag();
            entry.put("pos", doubles(relative.x, relative.y, relative.z));
            ListTag blockPos = new ListTag();
            blockPos.add(IntTag.valueOf(relativeBlock.getX()));
            blockPos.add(IntTag.valueOf(relativeBlock.getY()));
            blockPos.add(IntTag.valueOf(relativeBlock.getZ()));
            entry.put("blockPos", blockPos);
            entry.put("nbt", nbt);
            capture.packed.add(new Packed(entity, entry));
        }
        return capture;
    }

    public ListTag entries() {
        ListTag list = new ListTag();
        for (Packed p : packed) {
            list.add(p.entry().copy());
        }
        return list;
    }

    public int count() {
        return packed.size();
    }

    public int hostilesLeft() {
        return hostilesLeft;
    }

    /**
     * Takes the packed entities (and whoever rides them, players excepted) out of the world. CHANGED_DIMENSION
     * is a removal that drops nothing: a discarded chest minecart or chest boat would spill the contents that
     * are already packed in its NBT.
     */
    public void removeFromWorld() {
        for (Packed p : packed) {
            removeQuietly(p.root());
        }
    }

    public static void removeQuietly(Entity entity) {
        for (Entity passenger : entity.getIndirectPassengers()) {
            if (!(passenger instanceof Player)) {
                passenger.remove(Entity.RemovalReason.CHANGED_DIMENSION);
            }
        }
        entity.remove(Entity.RemovalReason.CHANGED_DIMENSION);
    }

    /** Puts removed entities back from their saved NBT at their old spots, after a failed retract. */
    public void restoreToWorld(ServerLevel level) {
        List<Entity> added = new ArrayList<>();
        try {
            for (Packed p : packed) {
                CompoundTag nbt = p.entry().getCompound("nbt").copy();
                if (!p.root().isRemoved()) {
                    requirePassengerTree(p.root(), nbt, true);
                    continue;
                }
                Entity entity = loadTree(level, nbt);
                if (entity.getSelfAndPassengers().anyMatch(e -> level.getEntity(e.getUUID()) != null)) {
                    nbt = nbt.copy();
                    stripUuids(nbt);
                    entity = loadTree(level, nbt);
                }
                addTree(level, entity, added);
            }
        } catch (Throwable error) {
            undoAdded(added);
            throw error;
        }
    }

    /**
     * Spawns a template's entities at {@code origin} with their passengers (vanilla template placement drops
     * them). Each NBT is moved by the same whole-block offset: Pos, hanging entities' TileX/Y/Z and leash knot
     * coordinates, passengers included, so paintings keep their exact wall spot. UUIDs are renewed.
     */
    public static void spawn(ServerLevel level, StructureTemplate template, BlockPos origin) {
        List<Entity> added = new ArrayList<>();
        try {
            for (StructureTemplate.StructureEntityInfo info : template.entityInfoList) {
                // Vanilla saves a separate empty entry for riders already serialized in their vehicle.
                if (info.nbt.isEmpty()) {
                    continue;
                }
                Vec3 at = Vec3.atLowerCornerOf(origin).add(info.pos);
                CompoundTag nbt = info.nbt.copy();
                ListTag pos = nbt.getList("Pos", Tag.TAG_DOUBLE);
                if (pos.size() == 3) {
                    shift(nbt, at.subtract(pos.getDouble(0), pos.getDouble(1), pos.getDouble(2)));
                } else {
                    // No saved position (hand-made template): put it where the template says.
                    nbt.put("Pos", doubles(at.x, at.y, at.z));
                    if (nbt.contains("TileX")) {
                        BlockPos tile = origin.offset(info.blockPos);
                        nbt.putInt("TileX", tile.getX());
                        nbt.putInt("TileY", tile.getY());
                        nbt.putInt("TileZ", tile.getZ());
                    }
                }
                stripUuids(nbt);
                addTree(level, loadTree(level, nbt), added);
            }
        } catch (Throwable error) {
            undoAdded(added);
            throw error;
        }
    }

    private static Entity loadTree(ServerLevel level, CompoundTag nbt) {
        Entity entity = EntityType.loadEntityRecursive(nbt, level, e -> e);
        if (entity == null) {
            throw new HouseException("无法读取房屋实体：" + nbt.getString("id"));
        }
        requirePassengerTree(entity, nbt, false);
        return entity;
    }

    private static void requirePassengerTree(Entity entity, CompoundTag nbt, boolean skipPlayers) {
        List<Entity> riders = entity.getPassengers().stream().filter(e -> !skipPlayers || !(e instanceof Player)).toList();
        ListTag passengers = nbt.getList("Passengers", Tag.TAG_COMPOUND);
        if (riders.size() != passengers.size()) {
            throw new HouseException("房屋实体的乘客未完整保存或恢复：" + nbt.getString("id"));
        }
        for (int i = 0; i < riders.size(); i++) {
            requirePassengerTree(riders.get(i), passengers.getCompound(i), skipPlayers);
        }
    }

    private static void addTree(ServerLevel level, Entity entity, List<Entity> added) {
        List<Entity> tree = entity.getSelfAndPassengers().toList();
        for (Entity member : tree) {
            // Track attempted additions too: a listener can throw after an entity has entered the world.
            added.add(member);
            if (!level.addFreshEntity(member) || member.isRemoved()) {
                throw new HouseException("无法放置房屋实体：" + member.getType());
            }
        }
        if (!entity.getSelfAndPassengers().toList().equals(tree)) {
            throw new HouseException("房屋实体的乘客未完整进入世界：" + entity.getType());
        }
    }

    private static void undoAdded(List<Entity> added) {
        for (int i = added.size() - 1; i >= 0; i--) {
            added.get(i).remove(Entity.RemovalReason.CHANGED_DIMENSION);
        }
    }

    private static void shift(CompoundTag nbt, Vec3 delta) {
        ListTag pos = nbt.getList("Pos", Tag.TAG_DOUBLE);
        if (pos.size() == 3) {
            nbt.put("Pos", doubles(pos.getDouble(0) + delta.x, pos.getDouble(1) + delta.y, pos.getDouble(2) + delta.z));
        }
        int dx = (int) Math.round(delta.x);
        int dy = (int) Math.round(delta.y);
        int dz = (int) Math.round(delta.z);
        if (nbt.contains("TileX")) {
            nbt.putInt("TileX", nbt.getInt("TileX") + dx);
            nbt.putInt("TileY", nbt.getInt("TileY") + dy);
            nbt.putInt("TileZ", nbt.getInt("TileZ") + dz);
        }
        CompoundTag leash = nbt.getCompound("Leash");
        if (leash.contains("X")) {
            leash.putInt("X", leash.getInt("X") + dx);
            leash.putInt("Y", leash.getInt("Y") + dy);
            leash.putInt("Z", leash.getInt("Z") + dz);
        }
        ListTag passengers = nbt.getList("Passengers", Tag.TAG_COMPOUND);
        for (int i = 0; i < passengers.size(); i++) {
            shift(passengers.getCompound(i), delta);
        }
    }

    private static void stripUuids(CompoundTag nbt) {
        nbt.remove("UUID");
        ListTag passengers = nbt.getList("Passengers", Tag.TAG_COMPOUND);
        for (int i = 0; i < passengers.size(); i++) {
            stripUuids(passengers.getCompound(i));
        }
    }

    private static ListTag doubles(double x, double y, double z) {
        ListTag list = new ListTag();
        list.add(DoubleTag.valueOf(x));
        list.add(DoubleTag.valueOf(y));
        list.add(DoubleTag.valueOf(z));
        return list;
    }
}
