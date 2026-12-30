package com.housebridge.core;

import com.housebridge.HouseBridge;
import net.minecraft.network.chat.Component;
import net.minecraft.server.level.ServerPlayer;

public final class Messages {
    public static final String PREFIX = "§6[房屋搬家] §r";

    private Messages() {
    }

    public static void send(ServerPlayer player, String text) {
        player.sendSystemMessage(Component.literal(PREFIX + text));
    }

    /** Runs a player action; user-facing errors become chat messages, like run() in main.js. */
    public static void guard(ServerPlayer player, Runnable action) {
        try {
            action.run();
        } catch (HouseException e) {
            send(player, e.getMessage());
        } catch (RuntimeException e) {
            HouseBridge.LOGGER.error("HouseBridge action failed for {}", player.getGameProfile().getName(), e);
            send(player, "操作失败：" + e);
        }
    }
}
