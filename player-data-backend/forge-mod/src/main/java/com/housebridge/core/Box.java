package com.housebridge.core;

import net.minecraft.core.BlockPos;
import net.minecraft.core.Vec3i;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.Vec3;

import java.util.ArrayList;
import java.util.List;

/** Inclusive bounds shared with the Java desktop exporter. Undo stores the full footprint. */
public record Box(BlockPos min, BlockPos max) {
    public static final int MAX_X = 256;
    public static final int MAX_Y = 384;
    public static final int MAX_Z = 256;
    public static final int MAX_VOLUME = 2_097_152;

    public static Box of(BlockPos a, BlockPos b) {
        // long arithmetic: corners typed into the adjust screen may be far apart.
        long sx = Math.abs((long) a.getX() - b.getX()) + 1;
        long sy = Math.abs((long) a.getY() - b.getY()) + 1;
        long sz = Math.abs((long) a.getZ() - b.getZ()) + 1;
        if (sx > MAX_X || sy > MAX_Y || sz > MAX_Z || sx * sy * sz > MAX_VOLUME) {
            throw new HouseException("单栋各边最多 256×384×256 格，包围体积最多 2,097,152 格");
        }
        return new Box(
                new BlockPos(Math.min(a.getX(), b.getX()), Math.min(a.getY(), b.getY()), Math.min(a.getZ(), b.getZ())),
                new BlockPos(Math.max(a.getX(), b.getX()), Math.max(a.getY(), b.getY()), Math.max(a.getZ(), b.getZ())));
    }

    /** The box whose lowest north-west corner is {@code origin}, extending +X +Y +Z. */
    public static Box at(BlockPos origin, Vec3i size) {
        if (size.getX() < 1 || size.getY() < 1 || size.getZ() < 1) {
            throw new HouseException("房屋结构为空");
        }
        return of(origin, origin.offset(size.getX() - 1, size.getY() - 1, size.getZ() - 1));
    }

    public Vec3i size() {
        return new Vec3i(max.getX() - min.getX() + 1, max.getY() - min.getY() + 1, max.getZ() - min.getZ() + 1);
    }

    public int volume() {
        Vec3i size = size();
        return size.getX() * size.getY() * size.getZ();
    }

    public boolean contains(BlockPos pos) {
        return pos.getX() >= min.getX() && pos.getX() <= max.getX()
                && pos.getY() >= min.getY() && pos.getY() <= max.getY()
                && pos.getZ() >= min.getZ() && pos.getZ() <= max.getZ();
    }

    public boolean intersects(Box other) {
        return min.getX() <= other.max.getX() && max.getX() >= other.min.getX()
                && min.getY() <= other.max.getY() && max.getY() >= other.min.getY()
                && min.getZ() <= other.max.getZ() && max.getZ() >= other.min.getZ();
    }

    /** Index of an offset inside the box, for per-position arrays. */
    public int index(BlockPos offset) {
        Vec3i size = size();
        return offset.getX() + size.getX() * (offset.getY() + size.getY() * offset.getZ());
    }

    /** The box as an entity search area (block corners, upper bounds exclusive). */
    public AABB area() {
        return new AABB(min.getX(), min.getY(), min.getZ(), max.getX() + 1, max.getY() + 1, max.getZ() + 1);
    }

    public Iterable<BlockPos> positions() {
        return BlockPos.betweenClosed(min, max);
    }

    /** Points along the 12 edges of the box's outer faces, at most 13 per edge. */
    public List<Vec3> outline() {
        int[] lo = {min.getX(), min.getY(), min.getZ()};
        int[] hi = {max.getX() + 1, max.getY() + 1, max.getZ() + 1};
        int[] size = {hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]};
        List<Vec3> points = new ArrayList<>();
        for (int axis = 0; axis < 3; axis++) {
            int first = (axis + 1) % 3;
            int second = (axis + 2) % 3;
            int steps = Math.min(12, size[axis]);
            for (int a : new int[]{lo[first], hi[first]}) {
                for (int b : new int[]{lo[second], hi[second]}) {
                    for (int i = 0; i <= steps; i++) {
                        double[] p = new double[3];
                        p[axis] = lo[axis] + (double) size[axis] * i / steps;
                        p[first] = a;
                        p[second] = b;
                        points.add(new Vec3(p[0], p[1], p[2]));
                    }
                }
            }
        }
        return points;
    }
}
