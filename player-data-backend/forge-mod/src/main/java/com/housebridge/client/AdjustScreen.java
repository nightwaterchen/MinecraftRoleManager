package com.housebridge.client;

import com.housebridge.net.AdjustPacket;
import com.housebridge.net.Network;
import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.EditBox;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import org.lwjgl.glfw.GLFW;

/** 调整房屋范围: two "X Y Z" fields (ModalFormData in the Bedrock add-on). The server parses and checks them. */
public class AdjustScreen extends Screen {
    private static final int LABEL_COLOR = 0xA0A0A0;
    private String first;
    private String second;
    private int top;

    public AdjustScreen(String first, String second) {
        super(Component.literal("调整房屋范围"));
        this.first = first;
        this.second = second;
    }

    @Override
    protected void init() {
        int x = width / 2 - 100;
        top = Math.max(8, height / 2 - 70);
        EditBox firstBox = field(x, top + 32, first, "第一角 X Y Z");
        firstBox.setResponder(value -> first = value);
        EditBox secondBox = field(x, top + 72, second, "第二角 X Y Z");
        secondBox.setResponder(value -> second = value);
        addRenderableWidget(Button.builder(Component.literal("确定"), b -> submit()).bounds(x, top + 104, 96, 20).build());
        addRenderableWidget(Button.builder(Component.literal("取消"), b -> onClose()).bounds(x + 104, top + 104, 96, 20).build());
        setInitialFocus(firstBox);
    }

    private EditBox field(int x, int y, String value, String label) {
        EditBox box = new EditBox(font, x, y, 200, 20, Component.literal(label));
        box.setMaxLength(64);
        box.setValue(value);
        return addRenderableWidget(box);
    }

    private void submit() {
        onClose();
        Network.sendToServer(new AdjustPacket(first, second));
    }

    @Override
    public boolean keyPressed(int keyCode, int scanCode, int modifiers) {
        if (keyCode == GLFW.GLFW_KEY_ENTER || keyCode == GLFW.GLFW_KEY_KP_ENTER) {
            submit();
            return true;
        }
        return super.keyPressed(keyCode, scanCode, modifiers);
    }

    @Override
    public boolean isPauseScreen() {
        return false;
    }

    @Override
    public void render(GuiGraphics graphics, int mouseX, int mouseY, float partialTick) {
        renderBackground(graphics);
        int x = width / 2 - 100;
        graphics.drawCenteredString(font, title, width / 2, top, 0xFFFFFF);
        graphics.drawString(font, "第一角 X Y Z（例如 10 64 -20）", x, top + 21, LABEL_COLOR);
        graphics.drawString(font, "第二角 X Y Z（例如 20 74 -10）", x, top + 61, LABEL_COLOR);
        super.render(graphics, mouseX, mouseY, partialTick);
    }
}
