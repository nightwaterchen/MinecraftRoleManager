package com.housebridge.net;

import com.housebridge.core.CapsuleOps;
import net.minecraft.network.FriendlyByteBuf;
import net.minecraftforge.network.NetworkEvent;

import java.util.function.Supplier;

/** Client → server: answer to the expand confirm screen. */
public record DeployAnswerPacket(long token, boolean confirm) {
    public void encode(FriendlyByteBuf buf) {
        buf.writeLong(token);
        buf.writeBoolean(confirm);
    }

    public static DeployAnswerPacket decode(FriendlyByteBuf buf) {
        return new DeployAnswerPacket(buf.readLong(), buf.readBoolean());
    }

    public void handle(Supplier<NetworkEvent.Context> context) {
        Network.onServer(context, player -> {
            if (confirm) {
                CapsuleOps.confirm(player, token);
            } else {
                CapsuleOps.cancel(player, token);
            }
        });
    }
}
