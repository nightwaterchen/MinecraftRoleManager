using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class WorldMapTests
{
    private static readonly BackendService Service = new();
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static void Reject(string code, Action action) { try { action(); } catch (BackendException ex) when (ex.Code == code) { return; } throw new Exception("Expected " + code); }
    private static NbtCompound Tag(string snbt, string? name = "") { var tag = (NbtCompound)NbtTag.ParseSnbt(snbt); tag.Name = name; return tag; }
    private static Dictionary<string, string> Hashes(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(p => Path.GetRelativePath(folder, p), p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));

    private sealed record Map(JsonElement Raw, int MinX, int MinZ, int Scale, int Width, int Height, byte[] Land, byte[] Water)
    {
        public int Int(string key) => Raw.GetProperty(key).GetInt32();
        public bool Note(string text) => Raw.GetProperty("notes").EnumerateArray().Any(n => n.GetString()!.Contains(text));
        int Index(int x, int z) => (z - MinZ) / Scale * Width + (x - MinX) / Scale;
        public short LandAt(int x, int z) => BinaryPrimitives.ReadInt16LittleEndian(Land.AsSpan(Index(x, z) * 2));
        public byte WaterAt(int x, int z) => Water[Index(x, z)];
    }
    private static Map Call(object request)
    {
        var r = JsonSerializer.SerializeToElement(Service.Execute(JsonSerializer.SerializeToElement(request, Json.Options)), Json.Options);
        var map = new Map(r, r.GetProperty("minX").GetInt32(), r.GetProperty("minZ").GetInt32(), r.GetProperty("scale").GetInt32(), r.GetProperty("width").GetInt32(), r.GetProperty("height").GetInt32(),
            Convert.FromBase64String(r.GetProperty("land").GetString()!), Convert.FromBase64String(r.GetProperty("water").GetString()!));
        Check(map.Land.Length == map.Width * map.Height * 2 && map.Water.Length == map.Width * map.Height, "grid buffers do not match width x height");
        return map;
    }

    public static void Run(Action<string, Action> test, string run)
    {
        var root = Path.Combine(run, "world-map"); Directory.CreateDirectory(root);
        var java = JavaWorld(Path.Combine(root, "java")); var bedrock = BedrockWorld(Path.Combine(root, "bedrock"));
        var javaBefore = Hashes(java); var bedrockBefore = Hashes(bedrock);
        test("world-map reads Java heightmaps: leaf-free land, water depth, old/external chunks, unexplored and corrupt chunks", () =>
        {
            var map = Call(new { command = "world-map", world = java, player = "local" });
            Check(map.Raw.GetProperty("dimension").GetString() == "minecraft:overworld" && map.Scale == 1 && (map.MinX, map.MinZ, map.Width, map.Height) == (-16, -16, 64, 32), "extent or scale wrong");
            Check(map.Int("chunks") == 3 && map.Int("skippedChunks") == 1 && map.Note("1 个区块还没生成完整"), "chunk counts wrong");
            Check(map.LandAt(0, 0) == 70 && map.LandAt(0, 1) == 71 && map.WaterAt(0, 0) == 0, "land column wrong");
            Check(map.LandAt(10, 3) == 62 && map.WaterAt(10, 3) == 12, "water column wrong");
            Check(map.LandAt(2, 2) == 70 && map.WaterAt(2, 2) == 0, "grass above the floor counted as water");
            Check(map.LandAt(40, 9) == 80 && map.WaterAt(40, 9) == 0, "1.15 spanning-packed chunk wrong or leaves counted as land");
            Check(map.LandAt(-15, -16) == -10 && map.LandAt(-1, -1) == -10, "external .mcc chunk or below-zero height wrong");
            Check(map.LandAt(-16, -16) == WorldMap.Unexplored, "empty column not unexplored");
            Check(map.LandAt(20, 5) == WorldMap.Unexplored && map.LandAt(5, -5) == WorldMap.Unexplored, "chunk without heightmaps or missing chunk not unexplored");
            var player = map.Raw.GetProperty("player");
            Check(player.GetProperty("x").GetInt32() == 5 && player.GetProperty("y").GetInt32() == 71 && player.GetProperty("z").GetInt32() == 3, "player position wrong");
        });
        test("world-map picks the power-of-two scale and averages land and majority water per cell", () =>
        {
            var four = Call(new { command = "world-map", world = java, maxPixels = 16 });
            Check(four.Scale == 4 && (four.MinX, four.MinZ, four.Width, four.Height) == (-16, -16, 16, 8), "scale 4 grid wrong");
            Check(four.LandAt(4, 0) == 68 && four.WaterAt(4, 0) == 0, "mixed cell: land average or minority water wrong");
            Check(four.LandAt(8, 0) == 62 && four.WaterAt(8, 0) == 12, "all-water cell wrong");
            Check(four.LandAt(20, 0) == WorldMap.Unexplored, "unexplored cell wrong at scale 4");
            var sixteen = Call(new { command = "world-map", world = java, maxPixels = 4 });
            Check(sixteen.Scale == 16 && (sixteen.Width, sixteen.Height) == (4, 2), "scale 16 grid wrong");
            Check(sixteen.LandAt(0, 0) == 66 && sixteen.WaterAt(0, 0) == 12, "majority-water chunk cell wrong");
            Check(Call(new { command = "world-map", world = java, maxPixels = 1 }).Scale == 64, "scale not capped at 64");
        });
        test("world-map center/radius window, player-centred default and argument checks", () =>
        {
            var window = Call(new { command = "world-map", world = java, center = new { x = 3, z = 3 }, radius = 2 });
            Check((window.MinX, window.MinZ, window.Width, window.Height, window.Scale) == (1, 1, 4, 4, 1) && window.LandAt(1, 1) == 71 && window.LandAt(4, 2) == 70, "window wrong");
            Check(window.Raw.GetProperty("player").ValueKind == JsonValueKind.Null, "player reported without a player request");
            var around = Call(new { command = "world-map", world = java, player = "local", radius = 8 });
            Check((around.MinX, around.MinZ, around.Width) == (-3, -5, 16) && around.LandAt(5, 3) == 71, "player-centred window wrong");
            var far = Call(new { command = "world-map", world = java, center = new { x = 100000, z = 100000 }, radius = 16 });
            Check(far.Int("chunks") == 0 && far.Land.Chunk(2).All(c => BinaryPrimitives.ReadInt16LittleEndian(c) == WorldMap.Unexplored) && far.Note("没有已探索"), "far window not unexplored");
            var nether = Call(new { command = "world-map", world = java, dimension = "minecraft:the_nether" });
            Check(nether.Width == 0 && nether.Int("chunks") == 0, "missing dimension folder not empty");
            Reject("invalid_argument", () => Call(new { command = "world-map", world = java, center = new { x = 0, z = 0 } }));
            Reject("missing_argument", () => Call(new { command = "world-map", world = java, radius = 5 }));
            Reject("invalid_argument", () => Call(new { command = "world-map", world = java, maxPixels = 0 }));
        });
        test("world-map reads Bedrock Data3D/Data2D heights per dimension and reports no water", () =>
        {
            var map = Call(new { command = "world-map", world = bedrock, player = "~local_player" });
            Check((map.MinX, map.MinZ, map.Width, map.Height, map.Scale) == (0, 0, 32, 16, 1) && map.Int("chunks") == 2, "Bedrock extent wrong");
            Check(map.LandAt(5, 3) == 62 && map.LandAt(3, 5) == 58, "Data3D height or column order wrong");
            Check(map.LandAt(20, 7) == 40 && map.LandAt(31, 15) == WorldMap.Unexplored, "Data2D height or empty column wrong");
            Check(map.Water.All(w => w == 0) && map.Note("基岩版暂不区分水面"), "Bedrock water or note wrong");
            Check(map.Raw.GetProperty("player").GetProperty("x").GetInt32() == 3, "Bedrock player wrong");
            var nether = Call(new { command = "world-map", world = bedrock, dimension = "minecraft:nether" });
            Check((nether.Width, nether.Height) == (16, 16) && nether.LandAt(0, 0) == 100 && nether.Int("chunks") == 1, "Bedrock nether wrong");
        });
        test("world-map decodes taller datapack worlds by section count (11-bit heightmaps share 52 longs with 12-bit)", () =>
        {
            var map = Call(new { command = "world-map", world = TallWorld(Path.Combine(root, "java-tall"), 68) });
            // indices 86 and 254 are not the first entry of their long, so an 11-bit vs 12-bit mix-up shifts them
            Check(map.LandAt(6, 5) == 69 && map.LandAt(14, 15) == 1000, "11-bit heightmap decoded with the wrong width");
            // A 2032-high dimension (127 sections) plus one light-only section below it: 128 entries would wrongly suggest 12 bits.
            var lit = Call(new { command = "world-map", world = TallWorld(Path.Combine(root, "java-tall-lit"), 127, lightOnly: 1) });
            Check(lit.LandAt(6, 5) == 69 && lit.LandAt(14, 15) == 1000, "light-only section counted towards the world height");
        });
        test("Interactive terrain samples the actual treetop and roof, without changing ordinary overview heights", () =>
        {
            var world = Path.Combine(root,"surface");
            Directory.CreateDirectory(Path.Combine(world,"region"));
            File.Copy(Path.Combine(java,"level.dat"),Path.Combine(world,"level.dat"));
            var chunk = Tag("{DataVersion:3465,xPos:0,zPos:0,yPos:-4,Status:\"minecraft:full\"}");
            var states = new long[256];
            states[6*16+5] = 1L << (7*4);
            var section = Tag("{Y:4b,block_states:{palette:[{Name:\"minecraft:oak_leaves\",Properties:{persistent:\"false\"}},{Name:\"minecraft:bricks\"}]}}",null);
            ((NbtCompound)section["block_states"]!).Add(new NbtLongArray("data",states));
            chunk.Add(new NbtList("sections",NbtTagType.Compound) { section });
            chunk.Add(Heightmaps((_,_)=>135,(_,_)=>135,(_,_)=>130));
            File.WriteAllBytes(Path.Combine(world,"region","r.0.0.mca"),Region((0,2,NbtData.Write(chunk,Edition.Java,NbtCompression.ZLib))));
            var map = Call(new { command="world-map", world, center=new {x=8,z=8}, radius=8, surface=true });
            var palette = map.Raw.GetProperty("surfacePalette");
            var ids = Convert.FromBase64String(map.Raw.GetProperty("surfaceIds").GetString()!);
            string? Block(int x, int z) => palette[BinaryPrimitives.ReadUInt16LittleEndian(ids.AsSpan((16*z+x)*2))-1].GetString();
            Check(map.LandAt(7,5)==70 && Block(7,5)=="minecraft:bricks" && Block(6,5)=="minecraft:oak_leaves","wrong surface ids");
            var ordinary = Call(new { command="world-map",world });
            Check(ordinary.LandAt(7,5)==65,"the ordinary overview should omit leaves");
            var shortData = Call(new { command="world-map",world=java,center=new {x=8,z=8},radius=8,surface=true });
            Check(shortData.LandAt(2,2)==70,"absent material data lost terrain height");
        });
        test("world-map leaves the Java and Bedrock worlds byte-identical", () =>
        {
            Check(javaBefore.All(p => Hashes(java)[p.Key] == p.Value) && Hashes(java).Count == javaBefore.Count, "Java world changed");
            Check(bedrockBefore.All(p => Hashes(bedrock)[p.Key] == p.Value) && Hashes(bedrock).Count == bedrockBefore.Count, "Bedrock world changed");
        });
    }

    // Heightmap value = top block y + 1 - minY; modern packing is 9 bits, 7 per long (37 longs); pre-1.16 packs 9 bits across longs (36 longs).
    private static long[] Pack(Func<int, int, int> value, bool spanning = false)
    {
        var longs = new long[spanning ? 36 : 37];
        for (var k = 0; k < 256; k++)
        {
            var v = (ulong)value(k & 15, k >> 4);
            if (!spanning) { longs[k / 7] |= (long)(v << (k % 7 * 9)); continue; }
            var bit = k * 9; longs[bit >> 6] |= (long)(v << (bit & 63));
            if ((bit & 63) + 9 > 64) longs[(bit >> 6) + 1] |= (long)(v >> (64 - (bit & 63)));
        }
        return longs;
    }
    private static NbtCompound Heightmaps(Func<int, int, int> surface, Func<int, int, int> floor, Func<int, int, int> noLeaves, bool spanning = false, Func<int, int, int>? motion = null) => new("Heightmaps")
    {
        new NbtLongArray("WORLD_SURFACE", Pack(surface, spanning)), new NbtLongArray("OCEAN_FLOOR", Pack(floor, spanning)),
        new NbtLongArray("MOTION_BLOCKING", Pack(motion ?? surface, spanning)), new NbtLongArray("MOTION_BLOCKING_NO_LEAVES", Pack(noLeaves, spanning))
    };
    private static long[] PackBits(Func<int, int, int> value, int bits)
    {
        var per = 64 / bits; var longs = new long[(256 + per - 1) / per];
        for (var k = 0; k < 256; k++) longs[k / per] |= (long)((ulong)value(k & 15, k >> 4) << (k % per * bits));
        return longs;
    }
    // Datapack dimension with `blockSections` sections from y = -64 (68 → 1088 high, 127 → 2032 high): both need 11 bits, which
    // share 52 longs with 12 bits. Light-only sections (no block_states) sit just below, as the game saves them for lighting.
    private static string TallWorld(string root, int blockSections, int lightOnly = 0)
    {
        Directory.CreateDirectory(Path.Combine(root, "region"));
        File.WriteAllBytes(Path.Combine(root, "level.dat"), NbtData.Write(Tag("{Data:{LevelName:\"高世界\",DataVersion:3955,Version:{Name:\"1.21.1\"}}}"), Edition.Java, NbtCompression.GZip));
        var chunk = Tag("{DataVersion:3955,xPos:0,zPos:0,yPos:-4,Status:\"minecraft:full\"}");
        var sections = new NbtList("sections", NbtTagType.Compound);
        for (var y = -4 - lightOnly; y < -4; y++) sections.Add(new NbtCompound { new NbtByte("Y", unchecked((byte)(sbyte)y)), new NbtByteArray("SkyLight", new byte[2048]) });
        for (var y = -4; y < -4 + blockSections; y++)
            sections.Add(new NbtCompound { new NbtByte("Y", unchecked((byte)(sbyte)y)), new NbtCompound("block_states") { new NbtList("palette", NbtTagType.Compound) { new NbtCompound { new NbtString("Name", "minecraft:air") } } } });
        chunk.Add(sections);
        int Height(int x, int z) => x == 14 && z == 15 ? 1065 : 134;   // top y 69, one column at y 1000 (index 254: not first in its long)
        chunk.Add(new NbtCompound("Heightmaps")
        {
            new NbtLongArray("WORLD_SURFACE", PackBits(Height, 11)), new NbtLongArray("OCEAN_FLOOR", PackBits(Height, 11)),
            new NbtLongArray("MOTION_BLOCKING", PackBits(Height, 11)), new NbtLongArray("MOTION_BLOCKING_NO_LEAVES", PackBits(Height, 11))
        });
        File.WriteAllBytes(Path.Combine(root, "region", "r.0.0.mca"), Region((0, 2, NbtData.Write(chunk, Edition.Java, NbtCompression.ZLib))));
        return root;
    }
    private static byte[] Region(params (int Index, byte Type, byte[] Payload)[] chunks)
    {
        var file = new List<byte>(new byte[8192]);
        foreach (var (index, type, payload) in chunks)
        {
            var sector = file.Count / 4096; var body = new byte[5 + payload.Length];
            BinaryPrimitives.WriteInt32BigEndian(body, payload.Length + 1); body[4] = type; payload.CopyTo(body, 5);
            var sectors = (body.Length + 4095) / 4096;
            file[index * 4] = (byte)(sector >> 16); file[index * 4 + 1] = (byte)(sector >> 8); file[index * 4 + 2] = (byte)sector; file[index * 4 + 3] = (byte)sectors;
            file.AddRange(body); file.AddRange(new byte[sectors * 4096 - body.Length]);
        }
        return file.ToArray();
    }
    private static string JavaWorld(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "region"));
        File.WriteAllBytes(Path.Combine(root, "level.dat"), NbtData.Write(Tag("{Data:{LevelName:\"地图测试\",DataVersion:3955,Version:{Name:\"1.21.1\"},Player:{Pos:[5.5d,71.0d,3.5d],Dimension:\"minecraft:overworld\",UUID:[I;1,2,3,4],Inventory:[]}}}"), Edition.Java, NbtCompression.GZip));
        // Every NBT tag type sits before Heightmaps so the skipping walk is exercised.
        NbtCompound Modern(int x, int z) => Tag("{DataVersion:3955,xPos:" + x + ",zPos:" + z + ",yPos:-4,Status:\"minecraft:full\",sections:[{Y:4b,block_states:{palette:[{Name:\"minecraft:stone\"},{Name:\"minecraft:air\"}],data:[L;1L,2L,3L]},biomes:{palette:[\"minecraft:plains\"]}}],"
            + "misc:{b:1b,s:2s,i:3,l:4L,f:5.0f,d:6.0d,ba:[B;1b,2b],str:\"区块\",li:[1,2],lc:[{a:1},{b:[I;1,2]}],ia:[I;1],la:[L;1L],ll:[[1],[2]],empty:[]},block_entities:[{id:\"minecraft:chest\",x:1,y:70,z:1,Items:[]}]}");
        // Chunk 0,0: land y = 70 + (z & 1) for x < 7, water from floor y = 50 to surface y = 62 for x >= 7 (minY -64).
        var a = Modern(0, 0);
        // (2,2) has grass on top: WORLD_SURFACE is one higher, but grass does not block motion, so it is not water.
        a.Add(Heightmaps((x, z) => x == 2 && z == 2 ? 136 : x < 7 ? 135 + (z & 1) : 127, (x, z) => x < 7 ? 135 + (z & 1) : 115, (x, z) => x < 7 ? 135 + (z & 1) : 127,
            motion: (x, z) => x < 7 ? 135 + (z & 1) : 127));
        var b = Modern(1, 0); b["Status"] = new NbtString("Status", "minecraft:noise"); // not generated far enough: no heightmaps
        // Chunk 2,0 in the 1.15 layout: Level wrapper, minY 0, long-spanning packing; leaves at y = 85 above ground at y = 80.
        var e = Tag("{DataVersion:2230,Level:{xPos:2,zPos:0,Status:\"full\",Sections:[{Y:0b,BlockStates:[L;1L]}]}}");
        ((NbtCompound)e["Level"]!).Add(Heightmaps((_, _) => 86, (_, _) => 86, (_, _) => 81, spanning: true));
        File.WriteAllBytes(Path.Combine(root, "region", "r.0.0.mca"), Region(
            (0, 2, NbtData.Write(a, Edition.Java, NbtCompression.ZLib)), (1, 2, NbtData.Write(b, Edition.Java, NbtCompression.ZLib)),
            (32, 2, [1, 2, 3, 4, 5]), (2, 1, NbtData.Write(e, Edition.Java, NbtCompression.GZip))));
        // Chunk -1,-1 stored in an external .mcc: land y = -10 everywhere except an empty column at local 0,0.
        var f = Modern(-1, -1); f.Add(Heightmaps((x, z) => x + z == 0 ? 0 : 55, (_, _) => 55, (_, _) => 55));
        File.WriteAllBytes(Path.Combine(root, "region", "r.-1.-1.mca"), Region((1023, 2 | 128, [])));
        File.WriteAllBytes(Path.Combine(root, "region", "c.-1.-1.mcc"), NbtData.Write(f, Edition.Java, NbtCompression.ZLib));
        return root;
    }
    private static string BedrockWorld(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "db")); var level = NbtData.Write(Tag("{LevelName:\"地图测试\",lastOpenedWithVersion:[1,21,120,0,0],StorageVersion:10}"), Edition.Bedrock);
        var header = new byte[8]; BinaryPrimitives.WriteInt32LittleEndian(header, 10); BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), level.Length);
        File.WriteAllBytes(Path.Combine(root, "level.dat"), header.Concat(level).ToArray());
        // Heights: 256 little-endian int16 (index = z * 16 + x) followed by biome bytes; value = top y + 1 - minY, 0 = empty column.
        byte[] Heights(Func<int, int, int> value)
        {
            var bytes = new byte[512 + 32];
            for (var k = 0; k < 256; k++) BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(k * 2), (short)value(k & 15, k >> 4));
            return bytes;
        }
        using var db = new BedrockDb(Path.Combine(root, "db"), true);
        db.Put("~local_player", NbtData.Write(Tag("{Pos:[3.5f,70.0f,2.5f],DimensionId:0,UniqueID:42L,Inventory:[]}"), Edition.Bedrock));
        db.Put(BedrockBlocks.Key(0, 0, 0, 43), Heights((x, z) => 60 + x - z + 65)); // Data3D, overworld heights from y = -64
        db.Put(BedrockBlocks.Key(0, 0, 0, 45), Heights((_, _) => 5));               // stale Data2D beside Data3D: Data3D wins
        db.Put(BedrockBlocks.Key(1, 0, 0, 45), Heights((x, z) => x == 15 && z == 15 ? 0 : 41)); // legacy Data2D, heights from y = 0
        db.Put(BedrockBlocks.Key(0, 0, 1, 43), Heights((_, _) => 101));             // nether Data3D, heights from y = 0
        return root;
    }
}
