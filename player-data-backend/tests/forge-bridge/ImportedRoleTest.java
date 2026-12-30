package com.housebridge.gametest;

import com.housebridge.HouseBridge;
import com.housebridge.core.StructureFiles;
import com.housebridge.item.DeployerItem;
import net.minecraft.gametest.framework.GameTest;
import net.minecraft.gametest.framework.GameTestHelper;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.Tag;
import net.minecraft.world.effect.MobEffectInstance;
import net.minecraft.world.effect.MobEffects;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.block.Blocks;
import net.minecraftforge.gametest.GameTestHolder;
import net.minecraftforge.gametest.PrefixGameTestTemplate;

import java.nio.file.Path;

// Only included in the isolated integration build. Fixture produced by tests/role-ui.cjs.
@GameTestHolder(HouseBridge.MODID)
@PrefixGameTestTemplate(false)
public final class ImportedRoleTest {
    @GameTest(template = "empty")
    public static void importedFriendWithHouseAndEffect(GameTestHelper helper) {
        new TestKit(helper, "fromdesktop").run(kit -> {
            var fixture = Path.of(System.getenv("MC_IMPORT_FIXTURE"));
            CompoundTag record = StructureFiles.read(fixture.resolve("playerdata/ffffffff-ffff-ffff-ffff-ffffffffffff.dat"));
            var effect = MobEffectInstance.load(record.getList("ActiveEffects", Tag.TAG_COMPOUND).getCompound(0));
            kit.check(effect != null && effect.getEffect() == MobEffects.WEAKNESS && effect.getDuration() == 2400 &&
                effect.getAmplifier() == 1, "虚弱 II 无法按原时长读取");
            var inventory = kit.player.getInventory();
            inventory.load(record.getList("Inventory", Tag.TAG_COMPOUND));
            kit.check(inventory.getItem(7).is(Items.DIAMOND) && inventory.getItem(7).getCount() == 9, "角色快捷栏不一致");
            kit.check(inventory.getItem(0).is(Items.BREAD), "仓库取回物品丢失");
            kit.check(kit.player.getItemBySlot(net.minecraft.world.entity.EquipmentSlot.HEAD).is(Items.IRON_HELMET), "预设头盔没有装备到头部");
            inventory.selected = 2;
            var capsule = DeployerItem.read(kit.capsule());
            kit.check(capsule != null && capsule.expanded() == null, "房屋胶囊无法读取");
            var file = kit.track(StructureFiles.fileForId(kit.server, capsule.id().toString()));
            var template = fixture.resolve("generated/housebridge/structures").resolve(file.getFileName());
            StructureFiles.write(file, StructureFiles.read(template));
            kit.expandHeld(kit.abs(1, 2, 1));
            kit.check(kit.diamondsIn(kit.abs(2, 3, 2)) == 2, "展开时丢失箱内物品");
            kit.place(kit.abs(3, 2, 3), Blocks.OAK_PLANKS.defaultBlockState());
            kit.retract();
            kit.check(kit.level.isEmptyBlock(kit.abs(2, 3, 2)), "收回后原地没有恢复");
            kit.expandHeld(kit.abs(8, 2, 8));
            kit.check(kit.diamondsIn(kit.abs(9, 3, 9)) == 2, "再次展开后箱中物品不一致");
            kit.check(kit.level.getBlockState(kit.abs(10, 2, 10)).is(Blocks.OAK_PLANKS), "再次展开后改建丢失");
            kit.retract();
        });
    }
}
