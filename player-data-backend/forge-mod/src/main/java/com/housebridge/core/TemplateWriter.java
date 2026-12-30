package com.housebridge.core;

import net.minecraft.core.BlockPos;
import net.minecraft.core.Vec3i;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.IntTag;
import net.minecraft.nbt.ListTag;
import net.minecraft.nbt.NbtUtils;
import net.minecraft.world.level.block.state.BlockState;

import javax.annotation.Nullable;
import java.util.HashMap;
import java.util.Map;

/** Builds a vanilla structure template (size, palette, blocks, entities, DataVersion) from chosen blocks. */
public final class TemplateWriter {
    private final Vec3i size;
    private final Map<BlockState, Integer> paletteIndex = new HashMap<>();
    private final ListTag palette = new ListTag();
    private final ListTag blocks = new ListTag();
    private int count;

    public TemplateWriter(Vec3i size) {
        this.size = size;
    }

    /** {@code blockEntity} is the saveWithId() NBT; its x/y/z are dropped like vanilla templates do. */
    public void add(BlockPos offset, BlockState state, @Nullable CompoundTag blockEntity) {
        Integer index = paletteIndex.get(state);
        if (index == null) {
            index = palette.size();
            paletteIndex.put(state, index);
            palette.add(NbtUtils.writeBlockState(state));
        }
        CompoundTag block = new CompoundTag();
        block.put("pos", ints(offset.getX(), offset.getY(), offset.getZ()));
        block.putInt("state", index);
        if (blockEntity != null) {
            CompoundTag nbt = blockEntity.copy();
            nbt.remove("x");
            nbt.remove("y");
            nbt.remove("z");
            block.put("nbt", nbt);
        }
        blocks.add(block);
        count++;
    }

    public int count() {
        return count;
    }

    public CompoundTag build(ListTag entities) {
        CompoundTag tag = new CompoundTag();
        tag.put("size", ints(size.getX(), size.getY(), size.getZ()));
        tag.put("palette", palette);
        tag.put("blocks", blocks);
        tag.put("entities", entities);
        return NbtUtils.addCurrentDataVersion(tag);
    }

    private static ListTag ints(int x, int y, int z) {
        ListTag list = new ListTag();
        list.add(IntTag.valueOf(x));
        list.add(IntTag.valueOf(y));
        list.add(IntTag.valueOf(z));
        return list;
    }
}
