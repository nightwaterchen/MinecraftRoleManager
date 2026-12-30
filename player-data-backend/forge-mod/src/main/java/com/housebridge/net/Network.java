package com.housebridge.net;

import com.housebridge.HouseBridge;
import com.housebridge.core.Messages;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.server.level.ServerPlayer;
import net.minecraftforge.common.util.FakePlayer;
import net.minecraftforge.network.NetworkDirection;
import net.minecraftforge.network.NetworkEvent;
import net.minecraftforge.network.NetworkRegistry;
import net.minecraftforge.network.PacketDistributor;
import net.minecraftforge.network.simple.SimpleChannel;

import java.util.Optional;
import java.util.function.Consumer;
import java.util.function.Supplier;

/** One SimpleChannel; protocol "1" must match exactly, so client and server both need the mod. */
public final class Network {
    private static final String PROTOCOL = "1";
    public static final SimpleChannel CHANNEL = NetworkRegistry.newSimpleChannel(
            new ResourceLocation(HouseBridge.MODID, "main"), () -> PROTOCOL, PROTOCOL::equals, PROTOCOL::equals);

    private Network() {
    }

    public static void register() {
        int id = 0;
        Optional<NetworkDirection> toServer = Optional.of(NetworkDirection.PLAY_TO_SERVER);
        Optional<NetworkDirection> toClient = Optional.of(NetworkDirection.PLAY_TO_CLIENT);
        CHANNEL.registerMessage(id++, MenuActionPacket.class, MenuActionPacket::encode, MenuActionPacket::decode, MenuActionPacket::handle, toServer);
        CHANNEL.registerMessage(id++, AdjustPacket.class, AdjustPacket::encode, AdjustPacket::decode, AdjustPacket::handle, toServer);
        CHANNEL.registerMessage(id++, DeployAnswerPacket.class, DeployAnswerPacket::encode, DeployAnswerPacket::decode, DeployAnswerPacket::handle, toServer);
        CHANNEL.registerMessage(id++, OpenMenuPacket.class, OpenMenuPacket::encode, OpenMenuPacket::decode, OpenMenuPacket::handle, toClient);
        CHANNEL.registerMessage(id++, OpenAdjustPacket.class, OpenAdjustPacket::encode, OpenAdjustPacket::decode, OpenAdjustPacket::handle, toClient);
        CHANNEL.registerMessage(id++, OpenConfirmPacket.class, OpenConfirmPacket::encode, OpenConfirmPacket::decode, OpenConfirmPacket::handle, toClient);
    }

    public static void sendTo(ServerPlayer player, Object message) {
        // Fake players (GameTests, machines from other mods) have no client to open screens on.
        if (player instanceof FakePlayer) {
            return;
        }
        CHANNEL.send(PacketDistributor.PLAYER.with(() -> player), message);
    }

    public static void sendToServer(Object message) {
        CHANNEL.sendToServer(message);
    }

    /** Runs a client request on the server thread; every request is re-validated by the called method. */
    static void onServer(Supplier<NetworkEvent.Context> context, Consumer<ServerPlayer> action) {
        NetworkEvent.Context ctx = context.get();
        ServerPlayer player = ctx.getSender();
        if (player != null) {
            ctx.enqueueWork(() -> Messages.guard(player, () -> action.accept(player)));
        }
        ctx.setPacketHandled(true);
    }
}
