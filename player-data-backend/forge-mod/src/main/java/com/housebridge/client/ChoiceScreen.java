package com.housebridge.client;

import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import net.minecraft.util.FormattedCharSequence;

import java.util.ArrayList;
import java.util.List;

/**
 * Vanilla-style text + buttons screen, the Java stand-in for ActionFormData / MessageFormData.
 * Buttons stack vertically (menu) or sit side by side (two-button confirm).
 */
public class ChoiceScreen extends Screen {
    public record Choice(String label, Runnable action, boolean active) {
        public Choice(String label, Runnable action) {
            this(label, action, true);
        }
    }

    private static final int LINE_HEIGHT = 10;
    private final List<Component> paragraphs;
    private final boolean sideBySide;
    private final Runnable onEscape;
    private final List<Choice> choices;
    private List<FormattedCharSequence> lines = List.of();
    private int titleY;

    public ChoiceScreen(Component title, List<Component> paragraphs, boolean sideBySide, Runnable onEscape, List<Choice> choices) {
        super(title);
        this.paragraphs = paragraphs;
        this.sideBySide = sideBySide;
        this.onEscape = onEscape;
        this.choices = choices;
    }

    @Override
    protected void init() {
        List<FormattedCharSequence> wrapped = new ArrayList<>();
        for (Component paragraph : paragraphs) {
            wrapped.addAll(font.split(paragraph, Math.min(width - 40, 360)));
        }
        lines = wrapped;
        int buttonsHeight = sideBySide ? 20 : choices.size() * 24 - 4;
        int contentHeight = 20 + lines.size() * LINE_HEIGHT + 16 + buttonsHeight;
        titleY = Math.max(8, (height - contentHeight) / 2);
        int y = titleY + 20 + lines.size() * LINE_HEIGHT + 16;
        if (sideBySide) {
            int buttonWidth = 150;
            int gap = 8;
            int x = width / 2 - (choices.size() * buttonWidth + (choices.size() - 1) * gap) / 2;
            for (Choice choice : choices) {
                addRenderableWidget(button(choice, x, y, buttonWidth));
                x += buttonWidth + gap;
            }
        } else {
            for (Choice choice : choices) {
                addRenderableWidget(button(choice, width / 2 - 100, y, 200));
                y += 24;
            }
        }
    }

    private Button button(Choice choice, int x, int y, int buttonWidth) {
        Button button = Button.builder(Component.literal(choice.label()), b -> choose(choice)).bounds(x, y, buttonWidth, 20).build();
        button.active = choice.active();
        return button;
    }

    // Close first, then act: the action may make the server open another screen.
    private void choose(Choice choice) {
        if (minecraft != null) {
            minecraft.setScreen(null);
        }
        choice.action().run();
    }

    /** Escape counts as the cancel answer (for a deploy: keep the blocks). */
    @Override
    public void onClose() {
        onEscape.run();
        super.onClose();
    }

    @Override
    public boolean isPauseScreen() {
        return false;
    }

    @Override
    public void render(GuiGraphics graphics, int mouseX, int mouseY, float partialTick) {
        renderBackground(graphics);
        graphics.drawCenteredString(font, title, width / 2, titleY, 0xFFFFFF);
        int y = titleY + 20;
        for (FormattedCharSequence line : lines) {
            graphics.drawCenteredString(font, line, width / 2, y, 0xFFFFFF);
            y += LINE_HEIGHT;
        }
        super.render(graphics, mouseX, mouseY, partialTick);
    }
}
