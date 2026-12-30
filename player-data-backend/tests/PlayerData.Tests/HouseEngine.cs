using System.Text.Json.Nodes;
using fNbt;
using PlayerData.Core;

internal static class HouseEngine
{
    public static int Read(string worldPath)
    {
        using var world = WorldSnapshot.Open(worldPath);
        var bytes = world.Database.Get("structuretemplate_housebridge:selection_0_engine_test")!;
        Console.WriteLine(NbtData.Read(bytes, Edition.Bedrock).ToSnbt()); return 0;
    }
    public static int Prepare(string fixture, string output)
    {
        using var world = WorldSnapshot.Open(fixture, true);
        var folder = Path.Combine(output, "worlds", "HouseBridgeEngineTest"); Directory.CreateDirectory(folder);
        WorldSnapshot.CopyDirectory(Path.Combine(world.Root, "behavior_packs"), Path.Combine(folder, "behavior_packs"), _ => true);
        File.Copy(Path.Combine(world.Root, "world_behavior_packs.json"), Path.Combine(folder, "world_behavior_packs.json"));
        var pack = Path.Combine(folder, "behavior_packs", "housebridge");
        var structurePath = Directory.GetFiles(pack, "*.mcstructure", SearchOption.AllDirectories).Single();
        var nbt = NbtData.Read(File.ReadAllBytes(structurePath), Edition.Bedrock);
        var data = (NbtCompound)NbtData.At(nbt, ["structure", "palette", "default", "block_position_data"])!;
        var entity = (NbtCompound)data.First();
        NbtData.Set(entity, ["block_entity_data", "Items", "0", "Name"], new NbtString("minecraft:diamond"));
        File.WriteAllBytes(structurePath, NbtData.Write(nbt, Edition.Bedrock));
        var id = JsonNode.Parse(File.ReadAllText(Path.Combine(pack, "housebridge-catalog.json")))!.AsObject().First().Key;
        File.WriteAllText(Path.Combine(pack, "scripts", "engine-test.js"), "import {world,system,BlockPermutation,StructureSaveMode} from '@minecraft/server';\n" +
            "system.runTimeout(async()=>{try {const dim=world.getDimension('overworld'); dim.runCommand('tickingarea add circle 0 80 0 2 housebridge_test'); await system.waitTicks(100);\n" +
            "const id=" + System.Text.Json.JsonSerializer.Serialize(id) + "; console.warn('HB_TEST_REGISTERED '+BlockPermutation.resolve(id).type.id);\n" +
            "world.structureManager.place(id,dim,{x:0,y:80,z:0},{includeEntities:false}); await system.waitTicks(4);\n" +
            "const chest=dim.getBlock({x:1,y:81,z:1}); if(chest.typeId!=='minecraft:chest') throw Error('chest type '+chest.typeId); const item=chest.getComponent('inventory').container.getItem(0); if(item.typeId!=='minecraft:diamond'||item.amount!==3) throw Error('chest inventory differs');\n" +
            "const backup=world.structureManager.createFromWorld('housebridge:selection_0_engine_test',dim,{x:0,y:80,z:0},{x:4,y:83,z:4},{includeBlocks:true,includeEntities:false,saveMode:StructureSaveMode.World});\n" +
            "dim.getBlock({x:1,y:81,z:1}).setType('minecraft:air');world.structureManager.place(backup,dim,{x:0,y:80,z:0},{includeEntities:false});await system.waitTicks(4);\n" +
            "if(dim.getBlock({x:1,y:81,z:1}).getComponent('inventory').container.getItem(0).amount!==3)throw Error('restore failed'); console.warn('HB_ENGINE_PASS chest=diamond:3 saved-selection restored native structure');\n" +
            "}catch(e){console.error('HB_ENGINE_FAIL '+e+' '+e.stack);}},40);\n");
        File.AppendAllText(Path.Combine(pack, "scripts", "main.js"), "\nimport './engine-test.js';\n");
        File.WriteAllText(Path.Combine(output, "server.properties"), "server-name=HouseBridge Engine Test\ngamemode=creative\ndifficulty=peaceful\nallow-cheats=true\nmax-players=1\nonline-mode=true\nallow-list=true\nserver-port=19142\nserver-portv6=19143\nenable-lan-visibility=false\nview-distance=4\ntick-distance=4\nlevel-name=HouseBridgeEngineTest\nlevel-seed=12345\ncontent-log-file-enabled=true\ncontent-log-console-output-enabled=true\n");
        Console.WriteLine("Prepared isolated engine fixture " + folder); return 0;
    }
}
