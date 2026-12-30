package com.housebridge.net;

import com.housebridge.core.HouseException;
import com.housebridge.core.SelectionOps;
import com.housebridge.item.SelectorItem;
import net.minecraft.network.FriendlyByteBuf;
import net.minecraftforge.network.NetworkEvent;

import java.util.function.Supplier;

/** Client → server: the two corner fields of the adjust screen, parsed and checked on the server. */
public record AdjustPacket(String first, String second) {
    private static final int MAX_LENGTH = 64;

    public void encode(FriendlyByteBuf buf) {
        buf.writeUtf(first, MAX_LENGTH);
        buf.writeUtf(second, MAX_LENGTH);
    }

    public static AdjustPacket decode(FriendlyByteBuf buf) {
        return new AdjustPacket(buf.readUtf(MAX_LENGTH), buf.readUtf(MAX_LENGTH));
    }

    public void handle(Supplier<NetworkEvent.Context> context) {
        Network.onServer(context, player -> {
            if (!SelectorItem.isHeld(player)) {
                throw new HouseException("请手持房屋选区工具");
            }
            SelectionOps.adjust(player, first, second);
        });
    }
}
