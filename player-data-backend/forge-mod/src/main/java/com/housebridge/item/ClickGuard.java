package com.housebridge.item;

import net.minecraft.server.level.ServerPlayer;

import java.util.HashMap;
import java.util.Map;
import java.util.UUID;

/**
 * Holding right-click repeats the use every 4 ticks; only the first of such a burst counts
 * (the Java counterpart of isFirstEvent in main.js).
 */
public final class ClickGuard {
    private static final long QUIET_TICKS = 5;
    private static final Map<UUID, Long> LAST_CLICK = new HashMap<>();

    private ClickGuard() {
    }

    public static boolean accept(ServerPlayer player) {
        long now = player.serverLevel().getGameTime();
        Long last = LAST_CLICK.put(player.getUUID(), now);
        return last == null || now < last || now - last > QUIET_TICKS;
    }

    public static void forget(UUID player) {
        LAST_CLICK.remove(player);
    }

    public static void forgetAll() {
        LAST_CLICK.clear();
    }
}
