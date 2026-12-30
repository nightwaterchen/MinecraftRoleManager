package com.housebridge.core;

import net.minecraft.core.BlockPos;
import net.minecraft.core.registries.Registries;
import net.minecraft.nbt.ByteTag;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.Tag;
import net.minecraft.resources.ResourceKey;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.level.Level;

import javax.annotation.Nullable;

/**
 * The selection and the "take hostile mobs along" option, kept in the player's Forge persisted data
 * (ForgeData.PlayerPersisted.HouseBridge) so they survive death and relog.
 */
public final class PlayerStore {
    private static final String ROOT = "HouseBridge";
    private static final String SELECTION = "Selection";
    private static final String HOSTILES = "Hostiles";

    private PlayerStore() {
    }

    public record Selection(ResourceKey<Level> dimension, BlockPos a, @Nullable BlockPos b) {
        public boolean complete() {
            return b != null;
        }
    }

    @Nullable
    public static Selection selection(ServerPlayer player) {
        CompoundTag tag = root(player).getCompound(SELECTION);
        ResourceKey<Level> dimension = dimension(tag.getString("Dimension"));
        BlockPos a = pos(tag.getIntArray("A"));
        if (dimension == null || a == null) {
            return null;
        }
        return new Selection(dimension, a, pos(tag.getIntArray("B")));
    }

    public static void setSelection(ServerPlayer player, @Nullable Selection selection) {
        CompoundTag tag = null;
        if (selection != null) {
            tag = new CompoundTag();
            tag.putString("Dimension", selection.dimension().location().toString());
            tag.putIntArray("A", ints(selection.a()));
            if (selection.b() != null) {
                tag.putIntArray("B", ints(selection.b()));
            }
        }
        write(player, SELECTION, tag);
    }

    /** Off by default: unnamed hostile mobs stay in the world on retract and are left out of saved selections. */
    public static boolean includeHostiles(ServerPlayer player) {
        return root(player).getBoolean(HOSTILES);
    }

    public static void setIncludeHostiles(ServerPlayer player, boolean include) {
        write(player, HOSTILES, ByteTag.valueOf(include));
    }

    /** Removes everything this mod stored on the player (used by GameTests). */
    public static void clear(ServerPlayer player) {
        CompoundTag persisted = player.getPersistentData().getCompound(Player.PERSISTED_NBT_TAG);
        persisted.remove(ROOT);
        player.getPersistentData().put(Player.PERSISTED_NBT_TAG, persisted);
    }

    private static CompoundTag root(ServerPlayer player) {
        return player.getPersistentData().getCompound(Player.PERSISTED_NBT_TAG).getCompound(ROOT);
    }

    // getCompound returns a detached empty tag when the key is missing, so every level is put back.
    private static void write(ServerPlayer player, String key, @Nullable Tag value) {
        CompoundTag data = player.getPersistentData();
        CompoundTag persisted = data.getCompound(Player.PERSISTED_NBT_TAG);
        CompoundTag mine = persisted.getCompound(ROOT);
        if (value == null) {
            mine.remove(key);
        } else {
            mine.put(key, value);
        }
        persisted.put(ROOT, mine);
        data.put(Player.PERSISTED_NBT_TAG, persisted);
    }

    @Nullable
    private static ResourceKey<Level> dimension(String id) {
        ResourceLocation location = ResourceLocation.tryParse(id);
        return id.isEmpty() || location == null ? null : ResourceKey.create(Registries.DIMENSION, location);
    }

    @Nullable
    private static BlockPos pos(int[] values) {
        return values.length == 3 ? new BlockPos(values[0], values[1], values[2]) : null;
    }

    private static int[] ints(BlockPos pos) {
        return new int[]{pos.getX(), pos.getY(), pos.getZ()};
    }
}
