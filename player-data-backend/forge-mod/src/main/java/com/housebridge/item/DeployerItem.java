package com.housebridge.item;

import com.housebridge.ModItems;
import com.housebridge.core.CapsuleOps;
import com.housebridge.core.HouseException;
import com.housebridge.core.Messages;
import com.housebridge.core.PendingExpand;
import com.housebridge.net.Network;
import com.housebridge.net.OpenConfirmPacket;
import net.minecraft.ChatFormatting;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Vec3i;
import net.minecraft.core.registries.Registries;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.network.chat.Component;
import net.minecraft.resources.ResourceKey;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.InteractionResultHolder;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.TooltipFlag;
import net.minecraft.world.item.context.BlockPlaceContext;
import net.minecraft.world.item.context.UseOnContext;
import net.minecraft.world.level.Level;

import javax.annotation.Nullable;
import java.util.List;
import java.util.UUID;

/**
 * The house capsule (item id housebridge:deployer, kept for the backend contract). {@code tag.HouseBridge}
 * holds House (structure id), Name, optional Size (IntArray), Packs (times packed in game) and, while the
 * house stands in the world, Expanded{Id, Dimension, Origin}. Right-click a block face to expand,
 * sneak + right-click anywhere to pack the house back up. The capsule is never consumed.
 */
public class DeployerItem extends Item {
    public static final String TAG = "HouseBridge";
    private static final String EXPANDED = "Expanded";

    public DeployerItem(Properties properties) {
        super(properties);
    }

    public record Expanded(UUID id, ResourceKey<Level> dimension, BlockPos origin) {
        public String where() {
            return origin.getX() + " " + origin.getY() + " " + origin.getZ();
        }
    }

    public record House(ResourceLocation id, String name, @Nullable Vec3i size, int packs, @Nullable Expanded expanded,
                        @Nullable Integer standingOffset) {
    }

    @Nullable
    public static House read(ItemStack stack) {
        if (!stack.is(ModItems.DEPLOYER.get())) {
            return null;
        }
        CompoundTag tag = stack.getTagElement(TAG);
        ResourceLocation id = tag == null ? null : ResourceLocation.tryParse(tag.getString("House"));
        if (id == null || tag.getString("House").isEmpty()) {
            return null;
        }
        String name = tag.getString("Name").isEmpty() ? id.toString() : tag.getString("Name");
        int[] size = tag.getIntArray("Size");
        return new House(id, name, size.length == 3 ? new Vec3i(size[0], size[1], size[2]) : null,
                tag.getInt("Packs"), expanded(tag.getCompound(EXPANDED)),
                tag.contains("StandingOffset", net.minecraft.nbt.Tag.TAG_INT) ? tag.getInt("StandingOffset") : null);
    }

    public static ItemStack create(String house, String name, @Nullable Vec3i size) {
        ItemStack stack = new ItemStack(ModItems.DEPLOYER.get());
        CompoundTag tag = stack.getOrCreateTagElement(TAG);
        tag.putString("House", house);
        tag.putString("Name", name);
        if (size != null) {
            tag.putIntArray("Size", new int[]{size.getX(), size.getY(), size.getZ()});
        }
        return stack;
    }

    public static void markExpanded(ItemStack stack, Expanded expanded) {
        CompoundTag tag = new CompoundTag();
        tag.putUUID("Id", expanded.id());
        tag.putString("Dimension", expanded.dimension().location().toString());
        tag.putIntArray("Origin", new int[]{expanded.origin().getX(), expanded.origin().getY(), expanded.origin().getZ()});
        stack.getOrCreateTagElement(TAG).put(EXPANDED, tag);
    }

    public static void clearExpanded(ItemStack stack) {
        stack.getOrCreateTagElement(TAG).remove(EXPANDED);
    }

    /** After a retract: the capsule now holds the packed-up house. */
    public static void repack(ItemStack stack, String house, int packs) {
        CompoundTag tag = stack.getOrCreateTagElement(TAG);
        tag.putString("House", house);
        tag.putInt("Packs", packs);
        tag.remove(EXPANDED);
    }

    @Nullable
    private static Expanded expanded(CompoundTag tag) {
        int[] origin = tag.getIntArray("Origin");
        ResourceLocation dimension = ResourceLocation.tryParse(tag.getString("Dimension"));
        if (!tag.hasUUID("Id") || origin.length != 3 || dimension == null || tag.getString("Dimension").isEmpty()) {
            return null;
        }
        return new Expanded(tag.getUUID("Id"), ResourceKey.create(Registries.DIMENSION, dimension),
                new BlockPos(origin[0], origin[1], origin[2]));
    }

    /** The click sets the north-west corner. Calibrated houses align the chosen floor to the player's feet. */
    @Override
    public InteractionResult useOn(UseOnContext context) {
        if (context.getLevel().isClientSide()) {
            return InteractionResult.SUCCESS;
        }
        // Holding right-click repeats the use every 4 ticks; only the first click of a burst counts.
        if (context.getPlayer() instanceof ServerPlayer player && ClickGuard.accept(player)) {
            Messages.guard(player, () -> useOnBlock(player, context.getHand(), new BlockPlaceContext(context).getClickedPos()));
        }
        return InteractionResult.CONSUME;
    }

    /** Sneak + right-click in the air packs an expanded house back up. */
    @Override
    public InteractionResultHolder<ItemStack> use(Level level, Player player, InteractionHand hand) {
        ItemStack stack = player.getItemInHand(hand);
        House house = read(stack);
        if (house == null || house.expanded() == null || !player.isShiftKeyDown()) {
            return InteractionResultHolder.pass(stack);
        }
        if (player instanceof ServerPlayer serverPlayer && ClickGuard.accept(serverPlayer)) {
            Messages.guard(serverPlayer, () -> CapsuleOps.retract(serverPlayer, hand));
        }
        return InteractionResultHolder.sidedSuccess(stack, level.isClientSide());
    }

    private static void useOnBlock(ServerPlayer player, InteractionHand hand, BlockPos origin) {
        House house = read(player.getItemInHand(hand));
        if (house == null) {
            throw new HouseException("胶囊缺少房屋编号，请用后端重新导入房屋");
        }
        if (house.expanded() != null) {
            if (player.isShiftKeyDown()) {
                CapsuleOps.retract(player, hand);
            } else {
                Messages.send(player, "房屋已展开在 " + house.expanded().where() + "，潜行右键胶囊收回。");
            }
            return;
        }
        PendingExpand pending = CapsuleOps.prepare(player, hand, origin);
        if (pending.overwritten() == 0) {
            CapsuleOps.confirm(player, pending.token());
        } else {
            Network.sendTo(player, OpenConfirmPacket.expand(pending));
        }
    }

    @Override
    public Component getName(ItemStack stack) {
        House house = read(stack);
        if (house == null) {
            return super.getName(stack);
        }
        if (house.expanded() != null) {
            BlockPos at = house.expanded().origin();
            return Component.translatable("item.housebridge.deployer.expanded", house.name(), at.getX(), at.getY(), at.getZ());
        }
        return Component.translatable("item.housebridge.deployer.named", house.name());
    }

    @Override
    public void appendHoverText(ItemStack stack, @Nullable Level level, List<Component> tooltip, TooltipFlag flag) {
        House house = read(stack);
        if (house != null && house.size() != null) {
            tooltip.add(Component.translatable("tooltip.housebridge.size",
                    house.size().getX(), house.size().getY(), house.size().getZ()).withStyle(ChatFormatting.GRAY));
        }
        if (house != null && house.expanded() != null) {
            tooltip.add(Component.translatable("tooltip.housebridge.expanded", house.expanded().where(),
                    house.expanded().dimension().location().toString()).withStyle(ChatFormatting.GOLD));
        } else {
            tooltip.add(Component.translatable("tooltip.housebridge.deployer").withStyle(ChatFormatting.GRAY));
            if (house != null && house.standingOffset() != null) {
                tooltip.add(Component.literal("地基对齐脚底，下方 " + house.standingOffset() + " 层").withStyle(ChatFormatting.GRAY));
            }
        }
        if (house != null && flag.isAdvanced()) {
            tooltip.add(Component.literal(house.id().toString()).withStyle(ChatFormatting.DARK_GRAY));
        }
    }
}
