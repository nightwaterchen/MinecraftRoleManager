package com.housebridge.core;

import com.housebridge.core.PlayerStore.Selection;
import com.housebridge.item.ClickGuard;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraftforge.event.TickEvent;
import net.minecraftforge.event.entity.player.PlayerEvent;
import net.minecraftforge.event.level.LevelEvent;
import net.minecraftforge.event.server.ServerStoppedEvent;
import net.minecraftforge.eventbus.api.SubscribeEvent;
import net.minecraftforge.fml.LogicalSide;

/** Forge-bus events: the once-a-second outline (system.runInterval in main.js), backup cleanup and resets. */
public final class ServerEvents {
    private ServerEvents() {
    }

    @SubscribeEvent
    public static void onPlayerTick(TickEvent.PlayerTickEvent event) {
        if (event.phase != TickEvent.Phase.END || event.side != LogicalSide.SERVER
                || !(event.player instanceof ServerPlayer player) || player.tickCount % 20 != 0) {
            return;
        }
        try {
            Selection selection = PlayerStore.selection(player);
            if (selection != null && selection.complete() && selection.dimension().equals(player.serverLevel().dimension())) {
                WorldOps.drawOutline(player, player.serverLevel(), Box.of(selection.a(), selection.b()));
            }
            PendingExpand pending = CapsuleOps.pending(player);
            if (pending != null && pending.dimension().equals(player.serverLevel().dimension())) {
                WorldOps.drawOutline(player, player.serverLevel(), pending.box());
            }
        } catch (HouseException ignored) {
            // An invalid stored selection simply draws nothing.
        }
    }

    /** Fires after the dimension's chunks and the world data (with the capsule registry) were written. */
    @SubscribeEvent
    public static void onLevelSaved(LevelEvent.Save event) {
        if (event.getLevel() instanceof ServerLevel level) {
            CapsuleOps.deleteSavedBackups(level);
        }
    }

    @SubscribeEvent
    public static void onLoggedOut(PlayerEvent.PlayerLoggedOutEvent event) {
        CapsuleOps.forget(event.getEntity().getUUID());
        ClickGuard.forget(event.getEntity().getUUID());
    }

    @SubscribeEvent
    public static void onServerStopped(ServerStoppedEvent event) {
        CapsuleOps.forgetAll();
        ClickGuard.forgetAll();
        WorldOps.unlock();
    }
}
