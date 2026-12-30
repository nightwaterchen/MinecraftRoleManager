package com.housebridge.core;

import com.housebridge.core.PlayerStore.Selection;
import net.minecraft.core.BlockPos;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Blocks;

/** Selection tool actions. Plain server methods: packets and GameTests both call these. */
public final class SelectionOps {
    private SelectionOps() {
    }

    /**
     * First click = corner A, second click = corner B. A click after a complete selection,
     * or in another dimension, starts a new selection.
     */
    public static void selectCorner(ServerPlayer player, ResourceKey<Level> dimension, BlockPos pos) {
        Selection old = PlayerStore.selection(player);
        Selection selection = old != null && !old.complete() && old.dimension().equals(dimension)
                ? new Selection(dimension, old.a(), pos.immutable())
                : new Selection(dimension, pos.immutable(), null);
        if (selection.complete()) {
            Box.of(selection.a(), selection.b());
        }
        PlayerStore.setSelection(player, selection);
        Messages.send(player, selection.complete()
                ? "第二角已选择。潜行右键打开保存、调整与撤回菜单。"
                : "第一角已选择，再右键另一个角。");
    }

    public static String menuText(ServerPlayer player) {
        Selection selection = PlayerStore.selection(player);
        if (selection == null || !selection.complete()) {
            return "持选区工具依次右键两个角。潜行右键打开此菜单。";
        }
        return "选区 " + format(selection.a()) + " → " + format(selection.b()) + "\n"
                + selection.dimension().location() + "\n"
                + "方块、箱内物品和生物、画、盔甲架都会保存；无名的敌对生物按下面的开关决定。";
    }

    /** The menu's hostile option: flips it and returns the new value. */
    public static boolean toggleHostiles(ServerPlayer player) {
        boolean include = !PlayerStore.includeHostiles(player);
        PlayerStore.setIncludeHostiles(player, include);
        Messages.send(player, "收回房屋和保存选区时带上敌对生物：" + (include ? "开" : "关") + "（有名字的敌对生物总会带上）");
        return include;
    }

    public static Selection requireComplete(ServerPlayer player) {
        Selection selection = PlayerStore.selection(player);
        if (selection == null || !selection.complete()) {
            throw new HouseException("请先选择两个角");
        }
        return selection;
    }

    public static void clear(ServerPlayer player) {
        PlayerStore.setSelection(player, null);
        Messages.send(player, "选区已清除");
    }

    /** Values typed into the adjust screen, e.g. "10 64 -20". */
    public static void adjust(ServerPlayer player, String first, String second) {
        Selection selection = requireComplete(player);
        BlockPos a = parse(first);
        BlockPos b = parse(second);
        Box.of(a, b);
        PlayerStore.setSelection(player, new Selection(selection.dimension(), a, b));
        Messages.send(player, "范围已调整，潜行右键可保存");
    }

    /**
     * Saves the selected box (blocks and block entities, structure voids skipped, plus the entities in it with
     * the same hostile rule as retract) to generated/housebridge/structures/selection_*.nbt with a HouseBridge
     * root compound for the backend.
     * Returns the structure id.
     */
    public static String save(ServerPlayer player) {
        Selection selection = requireComplete(player);
        WorldOps.requirePermission(player);
        Box box = Box.of(selection.a(), selection.b());
        WorldOps.lock("另一项房屋操作正在进行，请稍后重试");
        try {
            MinecraftServer server = player.serverLevel().getServer();
            ServerLevel level = server.getLevel(selection.dimension());
            if (level == null) {
                throw new HouseException("选区所在的维度不存在：" + selection.dimension().location());
            }
            WorldOps.requireLoaded(level, box);
            CompoundTag tag = WorldOps.capture(level, box, Blocks.STRUCTURE_VOID).save(new CompoundTag());
            tag.put("entities", EntityCapture.of(level, box, PlayerStore.includeHostiles(player)).entries());
            // Contract with the backend: names and types must not change.
            CompoundTag info = new CompoundTag();
            info.putString("Dimension", selection.dimension().location().toString());
            info.putIntArray("Origin", new int[]{box.min().getX(), box.min().getY(), box.min().getZ()});
            info.putString("Player", player.getUUID().toString());
            info.putLong("SavedAt", System.currentTimeMillis());
            tag.put("HouseBridge", info);
            String name = StructureFiles.newName("selection");
            StructureFiles.write(StructureFiles.file(server, name), tag);
            String id = StructureFiles.id(name);
            Messages.send(player, "已保存 " + id + "\n保存退出世界后，在后端“列出游戏内选区”中提取房屋包。");
            return id;
        } finally {
            WorldOps.unlock();
        }
    }

    /** "x y z", the format the adjust screen shows and parses. */
    public static String format(BlockPos pos) {
        return pos.getX() + " " + pos.getY() + " " + pos.getZ();
    }

    static BlockPos parse(String value) {
        String[] parts = value.trim().split("\\s+");
        if (parts.length != 3) {
            throw new HouseException("请输入三个整数坐标");
        }
        try {
            return new BlockPos(Integer.parseInt(parts[0]), Integer.parseInt(parts[1]), Integer.parseInt(parts[2]));
        } catch (NumberFormatException e) {
            throw new HouseException("请输入三个整数坐标");
        }
    }
}
