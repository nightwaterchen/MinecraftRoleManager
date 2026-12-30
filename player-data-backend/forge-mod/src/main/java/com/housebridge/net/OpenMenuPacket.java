package com.housebridge.net;

import com.housebridge.client.ClientScreens;
import net.minecraft.network.FriendlyByteBuf;
import net.minecraftforge.api.distmarker.Dist;
import net.minecraftforge.fml.DistExecutor;
import net.minecraftforge.network.NetworkEvent;

import java.util.function.Supplier;

/** Server → client: open the selection menu with the selection text and the hostile-mob option. */
public record OpenMenuPacket(String body, boolean includeHostiles) {
    public void encode(FriendlyByteBuf buf) {
        buf.writeUtf(body);
        buf.writeBoolean(includeHostiles);
    }

    public static OpenMenuPacket decode(FriendlyByteBuf buf) {
        return new OpenMenuPacket(buf.readUtf(), buf.readBoolean());
    }

    public void handle(Supplier<NetworkEvent.Context> context) {
        context.get().enqueueWork(() -> DistExecutor.unsafeRunWhenOn(Dist.CLIENT, () -> () -> ClientScreens.openMenu(body, includeHostiles)));
        context.get().setPacketHandled(true);
    }
}
