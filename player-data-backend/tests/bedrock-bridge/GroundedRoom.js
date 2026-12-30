// Only imported by the isolated test server. The add-on and native structure
// come from the same role migration that generated the test .mcworld.
import { world, system, BlockPermutation, StructureSaveMode } from "@minecraft/server";
import { deploymentOrigin, end } from "./logic.js";
import { catalog } from "./catalog.js";

system.runTimeout(async () => {
    try {
        const dimension = world.getDimension("overworld");
        dimension.runCommand("tickingarea add circle 0 80 0 2 housebridge_test");
        await system.waitTicks(100);
        const [id, house] = Object.entries(catalog)[0];
        if (BlockPermutation.resolve(id).type.id !== id || house.standingOffset !== 2) throw Error("missing deployer or wrong ground");
        const origin = deploymentOrigin({x:0,y:86,z:0},82.25,house);
        if (origin.y !== 80) throw Error("wrong origin " + origin.y);
        dimension.runCommand("fill 0 80 0 8 87 8 stone");
        const backup = world.structureManager.createFromWorld("housebridge:baseline",dimension,origin,end(origin,house.size),
            {includeBlocks:true,includeEntities:false,saveMode:StructureSaveMode.World});
        world.structureManager.place(house.structure,dimension,origin,{includeEntities:false});
        await system.waitTicks(4);
        const check = restoring => {
            for (let x=0; x<9; x++) for (let y=0; y<8; y++) for (let z=0; z<9; z++) {
                const outside = x<2 || x>6 || z<2 || z>6 || y<1 || y>5;
                const inside = x>2 && x<6 && z>2 && z<6 && y>1 && y<5;
                const wanted = restoring || outside ? "stone" : inside ? "air" : "gold_block";
                const found = dimension.getBlock({x,y:origin.y+y,z}).typeId;
                if (found !== "minecraft:"+wanted) throw Error([x,y,z].join(",")+" expected "+wanted+", got "+found);
            }
        };
        check(false);
        world.structureManager.place(backup,dimension,origin,{includeEntities:false});
        await system.waitTicks(4);
        check(true);
        console.warn("HB_ENGINE_PASS feet=82 bottom=80 structure=98 room=27 preserved=523 restored=648");
    } catch (e) { console.error("HB_ENGINE_FAIL "+e+" "+e.stack); }
},40);
