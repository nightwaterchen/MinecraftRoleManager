package com.housebridge.core;

import net.minecraft.core.Vec3i;
import net.minecraft.network.chat.Component;
import net.minecraft.resources.ResourceKey;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.level.Level;

import java.util.List;

/**
 * An expansion that would cover existing blocks and waits for the player's answer; the token is consumed by
 * the first confirm or cancel. {@code overwritten} = non-air world blocks on the footprint (0 = no screen).
 */
public record PendingExpand(long token, ResourceKey<Level> dimension, Box box, ResourceLocation house, String name,
                            InteractionHand hand, int blocks, int overwritten, Integer standingOffset) {

    public String title() {
        return "展开 · " + name;
    }

    public List<Component> lines() {
        Vec3i size = box.size();
        String alignment = standingOffset == null
                ? "放置处是房屋最低的西北角，向东、向上、向南展开。"
                : "从点击处向东、向南展开。地基对齐脚底 Y=" + (box.min().getY() + standingOffset)
                    + "，底部 Y=" + box.min().getY() + "。";
        String air = standingOffset == null ? "空气格不改动原地形。" : "清空屋内空间，屋外和剔除处保留地形。";
        return List.of(
                Component.literal("尺寸 " + size.getX() + "×" + size.getY() + "×" + size.getZ() + "，写入 " + blocks + " 格"),
                Component.literal(alignment),
                Component.literal("覆盖 " + overwritten + " 个已有方块，收回时恢复。" + air),
                Component.literal("箱子里的物品和房屋里的生物、盔甲架、物品展示框会一起展开。胶囊不消耗，潜行右键胶囊即可收回。"));
    }
}
