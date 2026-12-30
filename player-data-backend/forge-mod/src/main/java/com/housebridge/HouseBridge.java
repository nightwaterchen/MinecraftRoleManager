package com.housebridge;

import com.housebridge.core.ServerEvents;
import com.housebridge.net.Network;
import com.mojang.logging.LogUtils;
import net.minecraftforge.common.MinecraftForge;
import net.minecraftforge.eventbus.api.IEventBus;
import net.minecraftforge.fml.common.Mod;
import net.minecraftforge.fml.javafmlmod.FMLJavaModLoadingContext;
import org.slf4j.Logger;

/** HouseBridge 房屋搬家: in-game selection, save, deploy and undo, ported from the Bedrock add-on. */
@Mod(HouseBridge.MODID)
public final class HouseBridge {
    public static final String MODID = "housebridge";
    public static final Logger LOGGER = LogUtils.getLogger();

    public HouseBridge() {
        IEventBus modBus = FMLJavaModLoadingContext.get().getModEventBus();
        ModItems.ITEMS.register(modBus);
        modBus.addListener(ModItems::addToCreativeTab);
        Network.register();
        MinecraftForge.EVENT_BUS.register(ServerEvents.class);
    }
}
