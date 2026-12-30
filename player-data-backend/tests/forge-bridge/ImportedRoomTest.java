package com.housebridge.gametest;

import com.housebridge.HouseBridge;
import com.housebridge.core.StructureFiles;
import com.housebridge.item.DeployerItem;
import net.minecraft.gametest.framework.GameTest;
import net.minecraft.gametest.framework.GameTestHelper;
import net.minecraft.nbt.Tag;
import net.minecraft.world.level.block.Blocks;
import net.minecraftforge.gametest.GameTestHolder;
import net.minecraftforge.gametest.PrefixGameTestTemplate;

import java.nio.file.Path;

// The .NET test runner built this structure and placed it into a new player's inventory.
// This bridge only exists in the isolated GameTest build.
@GameTestHolder(HouseBridge.MODID)
@PrefixGameTestTemplate(false)
public final class ImportedRoomTest {
    @GameTest(template = "empty")
    public static void importedGroundedRoom(GameTestHelper helper) {
        new TestKit(helper, "imported_ground").run(kit -> {
            var fixture = Path.of(System.getenv("MC_FOUNDATION_FIXTURE"));
            var player = StructureFiles.read(fixture.resolve("level.dat")).getCompound("Data").getCompound("Player");
            var inventory = kit.player.getInventory();
            inventory.load(player.getList("Inventory", Tag.TAG_COMPOUND));
            for (int i = 0; i < 9; i++)
                if (inventory.getItem(i).getItem() instanceof DeployerItem) inventory.selected = i;
            var capsule = DeployerItem.read(kit.capsule());
            kit.check(capsule != null && Integer.valueOf(2).equals(capsule.standingOffset()), "导入胶囊缺少地基标记");
            var file = kit.track(StructureFiles.fileForId(kit.server, capsule.id().toString()));
            var template = fixture.resolve("generated/housebridge/structures").resolve(file.getFileName());
            StructureFiles.write(file, StructureFiles.read(template));
            for (int y : new int[]{4,5}) {
                var feet = kit.abs(1,y,1);
                kit.player.setPos(feet.getX()+.5,feet.getY(),feet.getZ()+.5);
                var bottom = kit.abs(3,y-2,3);
                kit.fill(kit.box(3,y-2,3,11,y+5,11),Blocks.STONE);
                var pending = kit.expandHeld(kit.abs(3,7,3));
                kit.check(pending.box().min().equals(bottom) && pending.overwritten() == 125, "地基或稀疏写入统计不正确");
                for (int x = 0; x < 9; x++) for (int h = 0; h < 8; h++) for (int z = 0; z < 9; z++) {
                    boolean outer = x < 2 || z < 2 || x > 6 || z > 6 || h < 1 || h > 5;
                    boolean inner = x > 2 && z > 2 && x < 6 && z < 6 && h > 1 && h < 5;
                    var block = kit.state(bottom.offset(x,h,z));
                    kit.check(outer ? block.is(Blocks.STONE) : inner ? block.isAir() : block.is(Blocks.GOLD_BLOCK),
                        "导入房屋覆盖出错 " + x + "," + h + "," + z);
                }
                kit.retract();
                kit.check(kit.state(bottom.offset(3,2,3)).is(Blocks.STONE), "撤回后原地形没有恢复");
            }
        });
    }
}
