package com.housebridge.net;

import com.housebridge.client.ClientScreens;
import com.housebridge.core.PendingExpand;
import net.minecraft.network.FriendlyByteBuf;
import net.minecraft.network.chat.Component;
import net.minecraftforge.api.distmarker.Dist;
import net.minecraftforge.fml.DistExecutor;
import net.minecraftforge.network.NetworkEvent;

import java.util.ArrayList;
import java.util.List;
import java.util.function.Supplier;

/** Server → client: confirm an expansion that would cover existing blocks (answered with its token). */
public record OpenConfirmPacket(long token, String title, List<Component> lines) {
    private static final int MAX_LINES = 64;

    public static OpenConfirmPacket expand(PendingExpand pending) {
        return new OpenConfirmPacket(pending.token(), pending.title(), pending.lines());
    }

    public void encode(FriendlyByteBuf buf) {
        buf.writeLong(token);
        buf.writeUtf(title);
        buf.writeVarInt(lines.size());
        lines.forEach(buf::writeComponent);
    }

    public static OpenConfirmPacket decode(FriendlyByteBuf buf) {
        long token = buf.readLong();
        String title = buf.readUtf();
        int count = buf.readVarInt();
        if (count < 0 || count > MAX_LINES) {
            throw new IllegalArgumentException("Too many confirm lines: " + count);
        }
        List<Component> lines = new ArrayList<>();
        for (int i = 0; i < count; i++) {
            lines.add(buf.readComponent());
        }
        return new OpenConfirmPacket(token, title, lines);
    }

    public void handle(Supplier<NetworkEvent.Context> context) {
        context.get().enqueueWork(() -> DistExecutor.unsafeRunWhenOn(Dist.CLIENT, () -> () -> ClientScreens.openConfirm(this)));
        context.get().setPacketHandled(true);
    }
}
