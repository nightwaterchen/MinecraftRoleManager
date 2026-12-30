using System.Buffers.Binary;
using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static partial class HouseTests
{
    private static void GroundedHouses(Action<string,Action> test, string root)
    {
        var bounds = new BlockBox(new(-4,-11,-4), new(4,-4,4));
        static BlockCell Cell(Edition edition, string name) => new(edition == Edition.Java ?
            Tag("{Name:\"minecraft:" + name + "\"}") : Tag("{name:\"minecraft:" + name + "\",states:{},version:18168865}"));
        static Cells Shell(Edition edition)
        {
            var cells = new Cells(edition);
            for (var x = -2; x <= 2; x++)
            for (var z = -2; z <= 2; z++)
            for (var y = -10; y <= -6; y++)
                if (x is -2 or 2 || z is -2 or 2 || y is -10 or -6)
                    cells.Values[new(x,y,z)] = Cell(edition,"stone_bricks");
            cells.Values[new(0,-9,-2)] = cells.Values[new(0,-8,-2)] = Cell(edition,"oak_door");
            cells.Values[new(-4,-9,-4)] = Cell(edition,"stone");
            cells.Values[new(-3,-10,-4)] = Cell(edition,"grass_block");
            cells.Values[new(-3,-11,-4)] = Cell(edition,"dirt");
            cells.Values[new(4,-10,3)] = Cell(edition,"deepslate_diamond_ore");
            cells.Values[new(4,-10,-4)] = Cell(edition,"oak_log");
            cells.Values[new(4,-9,-4)] = Cell(edition,"oak_leaves");
            return cells;
        }
        foreach (var edition in new[] { Edition.Java, Edition.Bedrock })
        {
            test($"{edition} one facade block finds the house, not the path, tree or adjacent house", () =>
            {
                var cells = Shell(edition);
                cells.Values[new(1,-8,2)] = Cell(edition,"stone");
                for (var z = 3; z < 10; z++)
                {
                    cells.Values[new(0,-10,z)] = Cell(edition,"oak_planks");
                    cells.Values[new(0,-11,z)] = Cell(edition,"grass_block");
                }
                cells.Values[new(-3,-9,1)] = Cell(edition,"oak_log");
                cells.Values[new(-3,-8,1)] = Cell(edition,"oak_leaves");
                cells.Values[new(1,-7,3)] = Cell(edition,"iron_ore");
                cells.Values[new(4,-7,0)] = Cell(edition,"stone_bricks");
                var auto = HouseFinder.Find(cells,new(0,-9,-2),edition);
                Check(auto.Bounds == new BlockBox(new(-2,-10,-2), new(2,-6,2)), "automatic selection leaked into a path or terrain");
                var other = HouseFinder.Find(cells,new(1,-8,2),edition);
                Check(other.Structure.SetEquals(auto.Structure),"infill click changed the recognized structure");
                var cut = HouseCut.Analyze(cells, auto.Bounds, auto);
                Check(cut.Kept==98 && cut.Rooms==27 && cut.StandingY==-9, "missing wall, interior or floor");
                var annex = bounds.Index(new(4,-7,0));
                var wall = bounds.Index(new(1,-8,2));
                var ore = bounds.Index(new(1,-7,3));
                cut = HouseCut.Analyze(cells,bounds,auto,new([ore],[wall]));
                Check(cut.Writes(annex,false) && cut.Writes(ore,false) && !cut.Writes(wall,true),"face expansion or manual override lost");
                Check(!cut.Writes(bounds.Index(new(0,-8,3)),true),"exterior air was included");
                Reject("invalid_edit",()=>HouseCut.Analyze(cells,bounds,auto,new([bounds.Volume],null)));
                Reject("not_building",()=>HouseFinder.Find(cells,new(0,-8,0),edition));
            });
            test($"{edition} underground room clears only the interior and restores selected terrain on demand", () =>
            {
                var reader = Shell(edition);
                var cut = HouseCut.Analyze(reader, bounds);
                Check(cut.Kept == 98 && cut.Removed == 6 && cut.Rooms == 27 && cut.StandingY == -9, "wrong shell, terrain, room or feet height");
                foreach (var keep in new[] {false,true})
                {
                    var written = new HashSet<BlockPos>();
                    bool Writes(int i) => cut.Writes(i,keep);
                    if (edition == Edition.Bedrock)
                    {
                        var nbt = BedrockStructures.Capture(reader,bounds,true,Writes);
                        BedrockStructures.Validate(nbt);
                        var layers = (NbtList)NbtData.At(nbt,["structure","block_indices"])!;
                        var blocks = BedrockStructures.LayerIndices(layers[0]);
                        Check(BedrockStructures.LayerIndices(layers[1]).All(n => n == -1),"secondary layer overwrote terrain");
                        for (var i = 0; i < blocks.Length; i++) if (blocks[i] != -1) written.Add(bounds.Position(i));
                    }
                    else
                    {
                        var nbt = JavaStructures.Capture(reader,bounds,true,3465,Writes);
                        JavaStructures.Validate(nbt);
                        foreach (var block in ((NbtList)nbt["blocks"]!).OfType<NbtCompound>())
                            written.Add(BlockPos.FromNbt(block["pos"]) + bounds.Min);
                    }
                    Check(written.Count == 125+(keep ? 6 : 0), "wrong write mask size");
                    Check(written.Contains(new(0,-8,0)) && written.Contains(new(0,-9,-2)), "missing interior air or door");
                    Check(!written.Contains(new(0,-8,3)), "outside air would clear terrain");
                    Check(written.Contains(new(4,-10,3)) == keep && written.Contains(new(-4,-9,-4)) == keep, "terrain toggle ignored");
                }
            });
        }
        test("Stairs follow roof edges across a diagonal but do not cross to detached buildings", () =>
        {
            var cells = Shell(Edition.Java);
            for (var i = 0; i < 5; i++)
                cells.Values[new(i-2,-5+i,-1)] = Cell(Edition.Java,"oak_stairs");
            cells.Values[new(2,-4,1)] = Cell(Edition.Java,"oak_planks");
            var found = HouseFinder.Find(cells,new(2,-1,-1),Edition.Java);
            Check(found.Bounds.Min==new BlockPos(-2,-10,-2) && found.Bounds.Max.Y==-1, "stepped roof missed a floor");
            var cut = HouseCut.Analyze(cells,found.Bounds,found);
            Check(!cut.Writes(found.Bounds.Index(new(2,-4,1)),true), "terrain restoration pulled in a detached structure");
        });
        test("A stone cellar needs building evidence and never floods into the mountain", () =>
        {
            var cells = new Cells(Edition.Java);
            var stone = Cell(Edition.Java,"stone");
            for (var x=-12; x<=12; x++)
            for (var z=-10; z<=10; z++)
            for (var y=-15; y<0; y++)
                if (Math.Abs(x)>=9 || Math.Abs(z)>=7 || y is <= -12 or >= -5) cells.Values[new(x,y,z)] = stone;
            var seed = new BlockPos(0,-5,0);
            var cave = HouseFinder.Find(cells,seed,Edition.Java);
            Check(cave.Structure.Count==1 && cave.Notice!=null,"a bare cave counted as a house");
            cells.Values[new(0,-11,-7)] = cells.Values[new(0,-10,-7)] = Cell(Edition.Java,"oak_door");
            var cellar = HouseFinder.Find(cells,seed,Edition.Java);
            Check(cellar.Bounds==new BlockBox(new(-9,-12,-7),new(9,-5,7)), "stone roof lost the room or picked the mountain");
            Check(cellar.Structure.SetEquals(HouseFinder.Find(cells,new(0,-10,-7),Edition.Java).Structure),"door and roof disagree");
            var cut = HouseCut.Analyze(cells,cellar.Bounds,cellar);
            Check(cut.Rooms==17*13*6 && cut.Kept+cut.Rooms==cellar.Bounds.Volume && cut.StandingY==-11,"stone room or standing plane is incomplete");
        });
        foreach (var edition in new[] { Edition.Java, Edition.Bedrock })
        {
            test($"{edition} a freestanding chest under the pointer does not hide a stone room", () =>
            {
                var cells = new Cells(edition);
                var stone = Cell(edition,"stone");
                var box = new BlockBox(new(-5,-10,-4),new(5,-5,4));
                for (var x=-7; x<=7; x++)
                for (var z=-6; z<=6; z++)
                for (var y=-12; y<=-3; y++)
                    if (Math.Abs(x)>=5 || Math.Abs(z)>=4 || y is <= -10 or >= -5) cells.Values[new(x,y,z)]=stone;
                var chest = new BlockPos(0,-9,0);
                cells.Values[chest] = Cell(edition,"chest") with { Entity=Tag("{id:\"minecraft:chest\"}") };
                Check(HouseFinder.Find(cells,new(0,-5,0),edition).Bounds==box, "underground storeroom missed the only construction evidence");
                cells.Values[new(0,-9,-4)] = cells.Values[new(0,-8,-4)] = Cell(edition,"oak_door");
                foreach (var seed in new[] { chest, new BlockPos(0,-5,0), new BlockPos(0,-9,-4) })
                {
                    var found = HouseFinder.Find(cells,seed,edition);
                    Check(found.Bounds==box, $"click at {seed} recognized {found.Bounds} instead of the furnished cellar");
                    var cut = HouseCut.Analyze(cells,box,found);
                    Check(cut.Rooms==9*7*4-1 && cut.Kept+cut.Rooms==box.Volume && cut.Writes(box.Index(chest),false),
                        "chest, interior or room wall missing");
                }
            });
        }
        test("A single 129-block house survives NBT save and reload, with edition-specific cutoffs", () =>
        {
            var cells = new Cells(Edition.Java);
            for (var x=0; x<129; x++)
                cells.Values[new(x,70,0)] = Cell(Edition.Java,"bricks");
            var found = HouseFinder.Find(cells,new(64,70,0),Edition.Java);
            Check(found.Bounds.Size==new BlockPos(129,1,1),"wide building clipped to the initial survey");
            var wide = JavaStructures.Capture(cells,found.Bounds,true,3465);
            var nbt = NbtData.Read(NbtData.Write(wide,Edition.Java,NbtCompression.GZip),Edition.Java);
            JavaStructures.Validate(nbt);
            Check(((NbtList)nbt["blocks"]!).Count==129 && BlockPos.FromNbt(nbt["size"]).X==129,"wide template lost blocks");
            Reject("selection_too_large",()=>HouseFinder.Find(cells,new(64,70,0),Edition.Bedrock));
            for (var x=129; x<=256; x++) cells.Values[new(x,70,0)] = Cell(Edition.Java,"bricks");
            Reject("selection_too_large",()=>HouseFinder.Find(cells,new(64,70,0),Edition.Java));
        });
        test("Open entrances, solid walls, trees, block entities and sealed natural caves stay distinct", () =>
        {
            var reader = Shell(Edition.Java);
            reader.Values.Remove(new(0,-9,-2)); reader.Values.Remove(new(0,-8,-2));
            reader.Values[new(1,-9,2)] = Cell(Edition.Java,"stone");
            reader.Values[new(4,-5,4)] = Cell(Edition.Java,"stone") with { Entity = Tag("{id:\"example:machine\"}") };
            var cut = HouseCut.Analyze(reader,bounds);
            Check(cut.Mask[bounds.Index(new(1,-9,2))] == HouseCut.Keep,"stone between constructed blocks lost");
            Check(cut.Mask[bounds.Index(new(0,-8,3))] == HouseCut.Outside,"opened outdoors");
            Check(cut.Mask[bounds.Index(new(1,-9,0))] == HouseCut.Room,"open house filled with terrain");
            Check(cut.Mask[bounds.Index(new(4,-5,4))] == HouseCut.Keep,"block entity lost");
            var cave = Shell(Edition.Java);
            foreach (var key in cave.Values.Keys.ToArray()) cave.Values[key] = Cell(Edition.Java,"stone");
            var natural = HouseCut.Analyze(cave,bounds);
            Check(natural.Kept == 0 && natural.Rooms == 0, "carved an unbuilt cave");
        });

        foreach (var edition in new[] {Edition.Java,Edition.Bedrock})
        {
            test($"{edition} builds a sparse, vanilla room for the engine tests via a role draft", () =>
            {
                var bedrock = edition == Edition.Bedrock;
                var world = Path.Combine(root,bedrock ? "source" : "java");
                var target = Path.Combine(root,bedrock ? "target" : "java");
                var player = bedrock ? "~local_player" : "local";
                var reader = Shell(edition);
                foreach (var p in reader.Values.Keys.ToArray())
                    if (Math.Abs(p.X) <= 2 && Math.Abs(p.Z) <= 2) reader.Values[p] = Cell(edition,"gold_block");
                var cut = HouseCut.Analyze(reader,bounds);
                Check(cut.Rooms == 27 && cut.Kept == 98 && cut.Removed == 6, "bad engine fixture");
                using var snapshot = WorldSnapshot.Open(world,readOnly:true);
                var manifest = new HouseManifest(1,Guid.NewGuid().ToString("N"),"地下试验室",snapshot.Info,
                    "minecraft:overworld",bounds,"box",true,DateTimeOffset.UtcNow,[],StandingOffset:2);
                bool Writes(int i) => cut.Writes(i,false);
                var structure = bedrock ? BedrockStructures.Capture(reader,bounds,true,Writes) :
                    JavaStructures.Capture(reader,bounds,true,3465,Writes);
                var path = Path.Combine(root,"engine-"+edition+".mchouse");
                HouseStore.Save(new(manifest,structure),path);
                Call(new {command="role-open",world,player});
                Call(new {command="role-attach-house",package=path});
                var output = Path.Combine(root,bedrock ? "engine-bedrock.mcworld" : "engine-java");
                Call(new {command="role-import",target,player,options=new ImportOptions("replace",["inventory"]),output});
                Call(new {command="role-close"});
                using var imported = WorldSnapshot.Open(output,readOnly:true);
                var record = PortableHouses.Capture(imported,player,[]);
                Check(record.Manifest.Houses?.Single().StandingOffset == 2,"engine fixture missing offset");
            });
            test($"{edition} map export through a role and recapture retains standing height", () =>
            {
                var bedrock = edition == Edition.Bedrock;
                var dir = Path.Combine(root,"foundation-" + edition);
                Directory.CreateDirectory(dir);
                var source = Path.Combine(root,bedrock ? "source" : "java");
                var target = Path.Combine(root,bedrock ? "target" : "java");
                var player = bedrock ? "~local_player" : "local";
                var output = Path.Combine(dir,"house.mchouse");
                var selection = new {mode="box", bounds=bedrock ? new BlockBox(new(-2,64,-2),new(2,67,2)) : new BlockBox(new(-16,64,-16),new(-13,67,-13))};
                var request = new {command="house-export",world=source,player,selection,standingY=66,name="带地基",output};
                Reject("invalid_foundation",()=>Call(request with {standingY=63}));
                Reject("invalid_foundation",()=>Call(request with {standingY=69}));
                Check(!File.Exists(output),"bad foundation wrote a file");
                Call(request);
                var house = HouseStore.Load(output);
                Check(house.Manifest.StandingOffset == 2,"missing map offset");
                var package = Path.Combine(dir,"player.mcplayer");
                Call(new {command="role-open",world=source,player});
                Call(new {command="role-attach-house",package=output});
                Call(new {command="role-save",output=package});
                Call(new {command="role-close"});
                var role = PackageStore.Load(package);
                Check(role.Manifest.Houses?.Single().StandingOffset == 2,"role missing offset");
                var options = new ImportOptions("replace",["inventory"]);
                var copy = Path.Combine(dir,bedrock ? "copy.mcworld" : "copy");
                Call(new {command="import",package,target,player,options,output=copy});
                var again = Path.Combine(dir,"again.mcplayer");
                Call(new {command="export",world=copy,player,output=again});
                var reread = PackageStore.Load(again);
                Check(reread.Manifest.Houses?.Single().StandingOffset == 2,"capsule or catalog missing offset");
                Check(NbtData.Equal(reread.Structures!.Single().Value,house.Structure),"structure changed during migration");
            });
        }
        test("Clicking one roof loads remote chunks, exports one large house and rejects its oversize neighbour", () =>
        {
            var world = Path.Combine(root,"wide");
            Directory.CreateDirectory(Path.Combine(world,"region"));
            var level = Tag("{Data:{LevelName:\"跨区房屋\",DataVersion:3465,Version:{Name:\"1.20.1\"},Player:{Pos:[64.5d,70.0d,5.5d],Dimension:\"minecraft:overworld\",UUID:[I;1,2,3,4],Inventory:[]}}}");
            File.WriteAllBytes(Path.Combine(world,"level.dat"),NbtData.Write(level,Edition.Java,NbtCompression.GZip));
            var region = new byte[19*4096];
            for (var cx=0; cx<17; cx++)
            {
                var chunk = Tag("{DataVersion:3465,xPos:"+cx+",zPos:0,Status:\"minecraft:full\",sections:[{Y:4b,block_states:{palette:[{Name:\"minecraft:air\"},{Name:\"minecraft:oak_planks\"},{Name:\"minecraft:stone_bricks\"}]}}]}");
                var states = (NbtCompound)NbtData.At(chunk,["sections","0","block_states"])!;
                var data = new long[256];
                for (var x=0; x<16; x++)
                for (var y=0; y<6; y++)
                for (var z=3; z<=14; z++)
                {
                    int px=cx*16+x;
                    if (z is 8 or 9 || px>(z<8 ? 128 : 256)) continue;
                    if (y is not (0 or 5) && z is not (3 or 7 or 10 or 14) && px!=0 && px!=(z<8 ? 128 : 256)) continue;
                    data[16*y+z] |= (z<8 ? 1L:2L) << (4*x);
                }
                states.Add(new NbtLongArray("data",data));
                var payload = NbtData.Write(chunk,Edition.Java,NbtCompression.ZLib);
                var offset=(2+cx)*4096;
                region[cx*4+2]=(byte)(2+cx); region[cx*4+3]=1;
                BinaryPrimitives.WriteInt32BigEndian(region.AsSpan(offset),payload.Length+1);
                region[offset+4]=2; payload.CopyTo(region,offset+5);
            }
            File.WriteAllBytes(Path.Combine(world,"region","r.0.0.mca"),region);
            const string player = "local";
            var selection = new {mode="building",seed=new BlockPos(64,69,5)};
            var view = JsonSerializer.SerializeToElement(Call(new {command="house-blocks",world,player,selection}),Json.Options);
            Check(view.GetProperty("size").Deserialize<BlockPos>(Json.Options)==new BlockPos(129,6,5),"failed to extend across chunk boundaries");
            Check(view.GetProperty("cut").GetProperty("rooms").GetInt32()==127*4*3,"missing interior cells in long gallery");
            var file=Path.Combine(root,"wide.mchouse");
            Call(new {command="house-export",world,player,selection,standingY=65,name="长廊",output=file});
            var house=HouseStore.Load(file);
            Check(((NbtList)house.Structure["blocks"]!).Count==129*6*5,"partial house export");
            var copy=Path.Combine(root,"wide-copy");
            Call(new {command="role-open",world,player});
            Call(new {command="role-attach-house",package=file});
            var options=new ImportOptions("replace",["inventory"]);
            var plan=JsonSerializer.SerializeToElement(Call(new {command="role-plan",target=world,player,options}),Json.Options);
            var warnings=plan.GetProperty("warnings").ToString();
            Check(warnings.Contains("0.3.1") && !warnings.Contains("0.2.0"),"conflicting capsule versions");
            Call(new {command="role-import",target=world,player,options,output=copy});
            Call(new {command="role-close"});
            using var target = WorldSnapshot.Open(copy,readOnly:true);
            var role=PortableHouses.Capture(target,player,[]);
            Check(role.Manifest.Houses?.Single().StandingOffset==1 && NbtData.Equal(house.Structure,role.Structures!.Single().Value),"large capsule lost its structure");
            var bad = Path.Combine(root,"too-wide.mchouse");
            Reject("selection_too_large",()=>Call(new {command="house-export",world,player,selection=new {mode="building",seed=new BlockPos(64,69,12)},standingY=65,output=bad}));
            Check(!File.Exists(bad),"silently truncated oversized house");
        });
        test("Native Java 1.21.1 template command uses the selected ground offset", () =>
        {
            var world = Path.Combine(root,"java-1.21.1");
            var path = Path.Combine(root,"native-foundation.mchouse");
            var selection = new {mode="box",bounds=new BlockBox(new(-16,64,-16),new(-13,67,-13))};
            Call(new {command="house-export",world,player="local",selection,standingY=67,name="原生地基",output=path});
            var result = Call(new {command="house-import",package=path,target=world,player="local",output=Path.Combine(root,"native-foundation")});
            var command = JsonSerializer.SerializeToElement(result,Json.Options).GetProperty("deployment").GetString();
            Check(command!.Contains("~ ~-3 ~"),"wrong relative Y");
        });
        test("Underground Java map exposes a room below zero without carving the surrounding hillside", () =>
        {
            var world = Path.Combine(root,"cellar");
            Directory.CreateDirectory(world);
            var level = Tag("{Data:{LevelName:\"地下藏书室\",DataVersion:3465,Version:{Name:\"1.20.1\"},Player:{Pos:[-8.5d,-1.0d,-8.5d],SpawnX:-8,SpawnY:-12,SpawnZ:-8,Dimension:\"minecraft:overworld\",UUID:[I;1,2,3,4],Inventory:[]}}}");
            File.WriteAllBytes(Path.Combine(world,"level.dat"),NbtData.Write(level,Edition.Java,NbtCompression.GZip));
            var chunk = Tag("{DataVersion:3465,xPos:-1,zPos:-1,Status:\"minecraft:full\",sections:[{Y:-1b,block_states:{}}],block_entities:[{id:\"minecraft:chest\",x:-12,y:-12,z:-12,Items:[]}]}");
            var states = (NbtCompound)NbtData.At(chunk,["sections","0","block_states"])!;
            var palette = new NbtList("palette",NbtTagType.Compound);
            foreach (var id in new[]{"air","stone","iron_ore","dirt","grass_block","stone_bricks","oak_planks","bookshelf","chest","glowstone"})
                palette.Add(Tag("{Name:\"minecraft:"+id+"\"}",null));
            var data = new long[256];
            for (var x=0; x<16; x++)
            for (var y=0; y<16; y++)
            for (var z=0; z<16; z++)
            {
                var index = y*256+z*16+x;
                var id = y==15 ? 4 : y>=13 ? 3 : (x+y*3+z*7)%19==0 ? 2 : 1;
                if (x is >=2 and <=13 && z is >=2 and <=13 && y is >=3 and <=9)
                {
                    id = y is 3 or 9 ? 6 : x is 2 or 13 || z is 2 or 13 ? 5 : 0;
                    if (y is >=4 and <=6 && x==3 && z is >=5 and <=11) id = 7;
                    if (y==4 && x==4 && z==4) id = 8;
                    if (y==8 && x is 4 or 11 && z is 4 or 11) id = 9;
                }
                data[index/16] |= (long)id << (index%16*4);
            }
            states.Add(palette); states.Add(new NbtLongArray("data",data));
            Region(Path.Combine(world,"region","r.-1.-1.mca"),chunk);
            var box = new BlockBox(new(-16,-16,-16),new(-1,-1,-1));
            var selection = new { mode="box",bounds=box };
            var view = JsonSerializer.SerializeToElement(Call(new {command="house-blocks",world,player="local",selection,refine=true}),Json.Options);
            var cut = view.GetProperty("cut");
            Check(view.GetProperty("respawn").GetProperty("y").GetInt32()==-12,"wrong respawn height");
            Check(cut.GetProperty("rooms").GetInt32()==474 && cut.GetProperty("removed").GetInt32()==3088,"wrong subterranean mask");
            var output = Path.Combine(root,"cellar.mchouse");
            Call(new {command="house-export",world,player="local",selection,standingY=-12,name="地下藏书室",output});
            var house = HouseStore.Load(output);
            Check(house.Manifest.StandingOffset==4 && ((NbtList)house.Structure["blocks"]!).Count==1008, "wrong cellar footprint");
            var seed = new BlockPos(-10,-7,-10);
            var found = JsonSerializer.SerializeToElement(Call(new {command="house-blocks",world,player="local",
                selection=new {mode="building",seed}}),Json.Options);
            var small = new BlockBox(new(-14,-13,-14),new(-3,-7,-3));
            Check(found.GetProperty("origin").Deserialize<BlockPos>(Json.Options)==small.Min &&
                  found.GetProperty("size").Deserialize<BlockPos>(Json.Options)==small.Size, "automatic cellar boundary wrong");
            Check(found.GetProperty("cut").GetProperty("rooms").GetInt32()==474,"room air was not included");
            var omit = new BlockPos(-14,-11,-9); var select = new BlockPos(-15,-11,-9);
            var edited = new {mode="building",seed,bounds=box,edits=new {add=new[]{box.Index(select)},remove=new[]{box.Index(omit)}}};
            var file = Path.Combine(root,"cellar-edited.mchouse");
            Call(new {command="house-export",world,player="local",selection=edited,standingY=-12,name="补选和剔除",output=file});
            var saved = HouseStore.Load(file);
            var records = ((NbtList)saved.Structure["blocks"]!).OfType<NbtCompound>()
                .Select(b=>BlockPos.FromNbt(b["pos"])+box.Min).ToHashSet();
            Check(records.Contains(select) && !records.Contains(omit) && records.Contains(new(-8,-10,-8)) && !records.Contains(new(-16,-10,-8)),
                "editor and saved template differ");
            Check(((NbtList)saved.Structure["blocks"]!).OfType<NbtCompound>().Count(b=>b["nbt"]!=null)==1, "lost chest data");
        });
    }
}
