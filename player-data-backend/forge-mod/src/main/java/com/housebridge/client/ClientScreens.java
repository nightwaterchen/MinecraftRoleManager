package com.housebridge.client;

import com.housebridge.net.DeployAnswerPacket;
import com.housebridge.net.MenuActionPacket;
import com.housebridge.net.MenuActionPacket.Action;
import com.housebridge.net.Network;
import com.housebridge.net.OpenConfirmPacket;
import net.minecraft.client.Minecraft;
import net.minecraft.network.chat.Component;

import java.util.ArrayList;
import java.util.List;

/** Client only: opens the screens the server asks for. Buttons only send requests; the server decides. */
public final class ClientScreens {
    private ClientScreens() {
    }

    public static void openMenu(String body, boolean includeHostiles) {
        List<Component> paragraphs = new ArrayList<>();
        for (String paragraph : body.split("\n")) {
            paragraphs.add(Component.literal(paragraph));
        }
        Minecraft.getInstance().setScreen(new ChoiceScreen(Component.literal("房屋搬家"), paragraphs, false, () -> { }, List.of(
                new ChoiceScreen.Choice("保存当前选区", () -> send(Action.SAVE)),
                new ChoiceScreen.Choice("调整两角坐标", () -> send(Action.ADJUST)),
                new ChoiceScreen.Choice("清除选区", () -> send(Action.CLEAR)),
                new ChoiceScreen.Choice("收回时带上敌对生物：" + (includeHostiles ? "开" : "关"), () -> send(Action.TOGGLE_HOSTILES)))));
    }

    public static void openAdjust(String first, String second) {
        Minecraft.getInstance().setScreen(new AdjustScreen(first, second));
    }

    public static void openConfirm(OpenConfirmPacket packet) {
        Runnable cancel = () -> Network.sendToServer(new DeployAnswerPacket(packet.token(), false));
        Minecraft.getInstance().setScreen(new ChoiceScreen(Component.literal(packet.title()), packet.lines(), true, cancel, List.of(
                new ChoiceScreen.Choice("取消", cancel),
                new ChoiceScreen.Choice("展开", () -> Network.sendToServer(new DeployAnswerPacket(packet.token(), true))))));
    }

    private static void send(Action action) {
        Network.sendToServer(new MenuActionPacket(action));
    }
}
