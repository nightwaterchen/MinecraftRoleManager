package com.housebridge.core;

import net.minecraft.core.BlockPos;
import net.minecraft.core.Vec3i;
import net.minecraft.core.registries.Registries;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.ListTag;
import net.minecraft.nbt.Tag;
import net.minecraft.resources.ResourceKey;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.server.MinecraftServer;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.saveddata.SavedData;

import javax.annotation.Nullable;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;

/**
 * Every currently expanded house capsule of the world (saved in data/housebridge_capsules.dat):
 * where it stands, its backup of the ground before expanding, and the footprint it wrote.
 * A capsule item only refers to its record by Id, so a duplicated item cannot retract twice.
 */
public final class CapsuleRegistry extends SavedData {
    private static final String NAME = "housebridge_capsules";

    /** {@code footprint} is null only for a damaged record; such a record must never be retracted. */
    public record Expansion(UUID id, ResourceKey<Level> dimension, BlockPos origin, Vec3i size, String backup,
                            @Nullable Footprint footprint, UUID owner) {
        public Box box() {
            return Box.at(origin, size);
        }
    }

    /** A structure file (old backup or capsule) no longer needed once its dimension has been saved. */
    private record Deletion(ResourceKey<Level> dimension, String backup) {
    }

    private final Map<UUID, Expansion> expansions = new LinkedHashMap<>();
    private final List<Deletion> deletions = new ArrayList<>();

    public static CapsuleRegistry get(MinecraftServer server) {
        return server.overworld().getDataStorage().computeIfAbsent(CapsuleRegistry::load, CapsuleRegistry::new, NAME);
    }

    @Nullable
    public Expansion get(UUID id) {
        return expansions.get(id);
    }

    public void add(Expansion expansion) {
        expansions.put(expansion.id(), expansion);
        setDirty();
    }

    public void remove(UUID id) {
        expansions.remove(id);
        setDirty();
    }

    @Nullable
    public Expansion overlapping(ResourceKey<Level> dimension, Box box) {
        for (Expansion expansion : expansions.values()) {
            if (expansion.dimension().equals(dimension) && expansion.box().intersects(box)) {
                return expansion;
            }
        }
        return null;
    }

    public List<Expansion> all() {
        return List.copyOf(expansions.values());
    }

    /**
     * The world on disk may still show the expanded house (and its record) until the dimension is saved,
     * and retracting it again would need this backup, so it is deleted after that save.
     */
    public void deleteAfterSave(ResourceKey<Level> dimension, String backup) {
        deletions.add(new Deletion(dimension, backup));
        setDirty();
    }

    public List<String> takeDeletions(ResourceKey<Level> dimension) {
        List<String> due = new ArrayList<>();
        deletions.removeIf(deletion -> {
            if (deletion.dimension().equals(dimension)) {
                due.add(deletion.backup());
                return true;
            }
            return false;
        });
        if (!due.isEmpty()) {
            setDirty();
        }
        return due;
    }

    @Override
    public CompoundTag save(CompoundTag tag) {
        ListTag list = new ListTag();
        for (Expansion expansion : expansions.values()) {
            CompoundTag entry = new CompoundTag();
            entry.putUUID("Id", expansion.id());
            entry.putString("Dimension", expansion.dimension().location().toString());
            entry.putIntArray("Origin", new int[]{expansion.origin().getX(), expansion.origin().getY(), expansion.origin().getZ()});
            entry.putIntArray("Size", new int[]{expansion.size().getX(), expansion.size().getY(), expansion.size().getZ()});
            entry.putString("Backup", expansion.backup());
            if (expansion.footprint() != null) {
                entry.putLongArray("Footprint", expansion.footprint().toLongArray());
            }
            entry.putUUID("Owner", expansion.owner());
            list.add(entry);
        }
        tag.put("Expansions", list);
        ListTag pending = new ListTag();
        for (Deletion deletion : deletions) {
            CompoundTag entry = new CompoundTag();
            entry.putString("Dimension", deletion.dimension().location().toString());
            entry.putString("Backup", deletion.backup());
            pending.add(entry);
        }
        tag.put("DeleteAfterSave", pending);
        return tag;
    }

    public static CapsuleRegistry load(CompoundTag tag) {
        CapsuleRegistry registry = new CapsuleRegistry();
        ListTag list = tag.getList("Expansions", Tag.TAG_COMPOUND);
        for (int i = 0; i < list.size(); i++) {
            CompoundTag entry = list.getCompound(i);
            ResourceKey<Level> dimension = dimension(entry.getString("Dimension"));
            int[] origin = entry.getIntArray("Origin");
            int[] size = entry.getIntArray("Size");
            if (dimension == null || origin.length != 3 || size.length != 3 || !entry.hasUUID("Id")) {
                continue;
            }
            Vec3i boxSize = new Vec3i(size[0], size[1], size[2]);
            registry.expansions.put(entry.getUUID("Id"), new Expansion(entry.getUUID("Id"), dimension,
                    new BlockPos(origin[0], origin[1], origin[2]), boxSize, entry.getString("Backup"),
                    entry.contains("Footprint", Tag.TAG_LONG_ARRAY) ? Footprint.load(boxSize, entry.getLongArray("Footprint")) : null,
                    entry.hasUUID("Owner") ? entry.getUUID("Owner") : new UUID(0, 0)));
        }
        ListTag pending = tag.getList("DeleteAfterSave", Tag.TAG_COMPOUND);
        for (int i = 0; i < pending.size(); i++) {
            ResourceKey<Level> dimension = dimension(pending.getCompound(i).getString("Dimension"));
            if (dimension != null) {
                registry.deletions.add(new Deletion(dimension, pending.getCompound(i).getString("Backup")));
            }
        }
        return registry;
    }

    @Nullable
    private static ResourceKey<Level> dimension(String id) {
        ResourceLocation location = ResourceLocation.tryParse(id);
        return id.isEmpty() || location == null ? null : ResourceKey.create(Registries.DIMENSION, location);
    }
}
