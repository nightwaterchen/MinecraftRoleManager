package com.housebridge.core;

import net.minecraft.core.BlockPos;
import net.minecraft.core.Vec3i;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.levelgen.structure.templatesystem.StructureTemplate;

import java.util.BitSet;
import java.util.List;

/**
 * Offsets written by an expansion, including explicit indoor air in sparse desktop templates.
 * Recorded when the house is expanded and kept in {@link CapsuleRegistry}, never recomputed from a file.
 */
public final class Footprint {
    private final Vec3i size;
    private final BitSet bits;

    private Footprint(Vec3i size, BitSet bits) {
        this.size = size;
        this.bits = bits;
    }

    /** Air, cave air, void air and structure void are skipped: the world there is left as it is. */
    public static boolean writes(BlockState state) {
        return !state.isAir() && !state.is(Blocks.STRUCTURE_VOID);
    }

    public static Footprint of(Vec3i size, List<StructureTemplate.StructureBlockInfo> blocks, boolean indoorAir) {
        Footprint footprint = new Footprint(size, new BitSet());
        for (StructureTemplate.StructureBlockInfo info : blocks) {
            if ((writes(info.state()) || indoorAir && info.state().isAir()) && footprint.inside(info.pos())) {
                footprint.bits.set(footprint.index(info.pos()));
            }
        }
        return footprint;
    }

    /** No position at all (used to place only a template's entities). */
    public static Footprint none(Vec3i size) {
        return new Footprint(size, new BitSet());
    }

    /** Every position of the box. */
    public static Footprint all(Vec3i size) {
        BitSet bits = new BitSet();
        bits.set(0, size.getX() * size.getY() * size.getZ());
        return new Footprint(size, bits);
    }

    /** This footprint plus some more offsets (a new object; this one is not changed). */
    public Footprint plus(Iterable<BlockPos> offsets) {
        Footprint more = new Footprint(size, (BitSet) bits.clone());
        for (BlockPos offset : offsets) {
            if (inside(offset)) {
                more.bits.set(index(offset));
            }
        }
        return more;
    }

    public static Footprint load(Vec3i size, long[] words) {
        return new Footprint(size, BitSet.valueOf(words));
    }

    public long[] toLongArray() {
        return bits.toLongArray();
    }

    public boolean contains(BlockPos offset) {
        return inside(offset) && bits.get(index(offset));
    }

    public int count() {
        return bits.cardinality();
    }

    private boolean inside(BlockPos offset) {
        return offset.getX() >= 0 && offset.getY() >= 0 && offset.getZ() >= 0
                && offset.getX() < size.getX() && offset.getY() < size.getY() && offset.getZ() < size.getZ();
    }

    private int index(BlockPos offset) {
        return offset.getX() + size.getX() * (offset.getY() + size.getY() * offset.getZ());
    }
}
