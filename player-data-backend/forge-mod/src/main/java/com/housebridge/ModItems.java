package com.housebridge;

import com.housebridge.item.DeployerItem;
import com.housebridge.item.SelectorItem;
import net.minecraft.world.item.CreativeModeTabs;
import net.minecraft.world.item.Item;
import net.minecraftforge.event.BuildCreativeModeTabContentsEvent;
import net.minecraftforge.registries.DeferredRegister;
import net.minecraftforge.registries.ForgeRegistries;
import net.minecraftforge.registries.RegistryObject;

public final class ModItems {
    public static final DeferredRegister<Item> ITEMS = DeferredRegister.create(ForgeRegistries.ITEMS, HouseBridge.MODID);

    public static final RegistryObject<Item> SELECTOR =
            ITEMS.register("selector", () -> new SelectorItem(new Item.Properties().stacksTo(1)));
    public static final RegistryObject<Item> DEPLOYER =
            ITEMS.register("deployer", () -> new DeployerItem(new Item.Properties().stacksTo(1)));

    private ModItems() {
    }

    /** Only the selector goes in the creative tab: a deployer without a house id does nothing. */
    static void addToCreativeTab(BuildCreativeModeTabContentsEvent event) {
        if (event.getTabKey() == CreativeModeTabs.TOOLS_AND_UTILITIES) {
            event.accept(SELECTOR);
        }
    }
}
