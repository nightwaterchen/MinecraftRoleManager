package com.housebridge.net;

import com.housebridge.client.ClientScreens;
import net.minecraft.network.FriendlyByteBuf;
import net.minecraftforge.api.distmarker.Dist;
import net.minecraftforge.fml.DistExecutor;
import net.minecraftforge.network.NetworkEvent;

import java.util.function.Supplier;

/** Server → client: open the adjust screen prefilled with the current corners ("x y z"). */
public record OpenAdjustPacket(String first, String second) {
    public void encode(FriendlyByteBuf buf) {
        buf.writeUtf(first);
        buf.writeUtf(second);
    }

    public static OpenAdjustPacket decode(FriendlyByteBuf buf) {
        return new OpenAdjustPacket(buf.readUtf(), buf.readUtf());
    }

    public void handle(Supplier<NetworkEvent.Context> context) {
        context.get().enqueueWork(() -> DistExecutor.unsafeRunWhenOn(Dist.CLIENT, () -> () -> ClientScreens.openAdjust(first, second)));
        context.get().setPacketHandled(true);
    }
}
