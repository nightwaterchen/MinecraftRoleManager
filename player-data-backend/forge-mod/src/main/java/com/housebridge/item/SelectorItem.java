package com.housebridge.item;

import com.housebridge.ModItems;
import com.housebridge.core.Messages;
import com.housebridge.core.PlayerStore;
import com.housebridge.core.SelectionOps;
import com.housebridge.net.Network;
import com.housebridge.net.OpenMenuPacket;
import net.minecraft.ChatFormatting;
import net.minecraft.network.chat.Component;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.TooltipFlag;
import net.minecraft.world.item.context.UseOnContext;
import net.minecraft.world.level.Level;

import javax.annotation.Nullable;
import java.util.List;

/** 房屋选区工具: right-click a block = corner A / B, sneak + right-click = menu. */
public class SelectorItem extends Item {
    public SelectorItem(Properties properties) {
        super(properties);
    }

    public static boolean isHeld(ServerPlayer player) {
        return player.getMainHandItem().is(ModItems.SELECTOR.get()) || player.getOffhandItem().is(ModItems.SELECTOR.get());
    }

    /**
     * Runs before the clicked block's own use (Forge hook), so clicking a chest or door selects
     * a corner instead of opening it, like event.cancel in the Bedrock add-on.
     */
    @Override
    public InteractionResult onItemUseFirst(ItemStack stack, UseOnContext context) {
        if (context.getLevel().isClientSide()) {
            return InteractionResult.SUCCESS;
        }
        if (!(context.getPlayer() instanceof ServerPlayer player)) {
            return InteractionResult.PASS;
        }
        if (!ClickGuard.accept(player)) {
            return InteractionResult.SUCCESS;
        }
        Messages.guard(player, () -> {
            if (player.isShiftKeyDown()) {
                Network.sendTo(player, new OpenMenuPacket(SelectionOps.menuText(player), PlayerStore.includeHostiles(player)));
            } else {
                SelectionOps.selectCorner(player, player.serverLevel().dimension(), context.getClickedPos());
            }
        });
        return InteractionResult.SUCCESS;
    }

    @Override
    public void appendHoverText(ItemStack stack, @Nullable Level level, List<Component> tooltip, TooltipFlag flag) {
        tooltip.add(Component.translatable("tooltip.housebridge.selector").withStyle(ChatFormatting.GRAY));
    }
}
