package com.housebridge.net;

import com.housebridge.core.HouseException;
import com.housebridge.core.PlayerStore;
import com.housebridge.core.PlayerStore.Selection;
import com.housebridge.core.SelectionOps;
import com.housebridge.item.SelectorItem;
import net.minecraft.network.FriendlyByteBuf;
import net.minecraftforge.network.NetworkEvent;

import java.util.function.Supplier;

/** Client → server: a button of the selection menu. */
public record MenuActionPacket(Action action) {
    public enum Action { SAVE, ADJUST, CLEAR, TOGGLE_HOSTILES }

    public void encode(FriendlyByteBuf buf) {
        buf.writeEnum(action);
    }

    public static MenuActionPacket decode(FriendlyByteBuf buf) {
        return new MenuActionPacket(buf.readEnum(Action.class));
    }

    public void handle(Supplier<NetworkEvent.Context> context) {
        Network.onServer(context, player -> {
            if (!SelectorItem.isHeld(player)) {
                throw new HouseException("请手持房屋选区工具");
            }
            switch (action) {
                case SAVE -> SelectionOps.save(player);
                case ADJUST -> {
                    Selection selection = SelectionOps.requireComplete(player);
                    Network.sendTo(player, new OpenAdjustPacket(SelectionOps.format(selection.a()), SelectionOps.format(selection.b())));
                }
                case CLEAR -> SelectionOps.clear(player);
                case TOGGLE_HOSTILES -> {
                    SelectionOps.toggleHostiles(player);
                    // Reopen the menu so the button shows the new setting.
                    Network.sendTo(player, new OpenMenuPacket(SelectionOps.menuText(player), PlayerStore.includeHostiles(player)));
                }
            }
        });
    }
}
