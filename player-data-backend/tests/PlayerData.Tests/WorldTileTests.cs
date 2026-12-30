using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using PlayerData.Core;

internal static partial class HouseTests
{
    private static void WorldTileTests(Action<string, Action> test, string root, string bedrock)
    {
        const string dimension = "minecraft:overworld";
        var java = JavaWorld(Path.Combine(root, "java-tiles"));
        var original = Hashes(java);
        var tiles = new[] { new { x = -64, z = -64 }, new { x = 0, z = 0 }, new { x = 128, z = 0 } };
        JsonElement Read(string world) => JsonSerializer.SerializeToElement(Call(new
        {
            command = "world-tiles",
            world,
            dimension,
            tiles,
            minY = -64,
            maxY = 319
        }), Json.Options);

        static byte[] Inflate(JsonElement tile)
        {
            using var input = new MemoryStream(tile.GetProperty("cells").GetBytesFromBase64());
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            var count = tile.GetProperty("height").GetInt32() * 72 * 72;
            Check(output.Length == 2 * (count + count / 64), "tile and 4x biome buffers have inconsistent lengths");
            return output.ToArray();
        }
        static string? At(JsonElement map, byte[] data, int x, int y, int z)
        {
            // Coordinates relative to the 64x64 tile, excluding its four-block rim.
            var index = (y * 72 + z + 4) * 72 + x + 4;
            return map.GetProperty("palette")[BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2 * index))].GetString();
        }

        test("world-tiles Java: negative coordinates, true air, biome grid and unsaved tiles", () =>
        {
            var map = Read(java);
            var batch = map.GetProperty("tiles");
            Check(batch.GetArrayLength() == 3 && map.GetProperty("skipped").GetInt32() == 0, "unexplored counted as unreadable");
            Check(batch[0].GetProperty("x").GetInt32() == -64 && batch[0].GetProperty("low").GetInt32() == 64, "tile origin lost");
            var data = Inflate(batch[0]);
            Check(At(map, data, 49, 1, 49) == "minecraft:chest" && At(map, data, 49, 0, 49) == "minecraft:air", "floating chest became a height column");
            var first = 72 * 72 * 16 + 13 * 18 + 13;
            string? Biome(int ix) => map.GetProperty("biomes")[BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2 * ix))].GetString();
            Check(Biome(first) == "minecraft:forest" && Biome(first + 1) == "minecraft:desert", "biome packed order changed");
            Check(batch[1].GetProperty("height").GetInt32() == 0 && batch[2].GetProperty("height").GetInt32() == 0, "fabricated terrain in missing chunks");
            Check(Hashes(java).OrderBy(e => e.Key).SequenceEqual(original.OrderBy(e => e.Key)), "map modified source files");
        });
        test("world-tiles Bedrock: adjacent rims agree, axes and empty space preserved", () =>
        {
            var map = Read(bedrock);
            var a = Inflate(map.GetProperty("tiles")[0]);
            var b = Inflate(map.GetProperty("tiles")[1]);
            Check(At(map, b, 1, 2, 2) == "minecraft:oak_planks" && At(map, b, 1, 1, 2) == "minecraft:air", "Bedrock xzy transposition");
            Check(At(map, a, 63, 1, 63) == "minecraft:chest" && At(map, b, -1, 1, -1) == "minecraft:chest", "negative rim lost");
            Check(At(map, a, 65, 2, 66) == At(map, b, 1, 2, 2), "positive rim differs from neighbour");
        });
        test("world-tiles rejects unaligned origins, bad dimensions and inverted or excessive heights", () =>
        {
            const string command = "world-tiles";
            Reject("invalid_bounds", () => Call(new { command, world = java, dimension, tiles = new[] { new { x = -1, z = 0 } } }));
            Reject("invalid_bounds", () => Call(new { command, world = java, dimension, tiles, minY = 65, maxY = 64 }));
            Reject("invalid_bounds", () => Call(new { command, world = java, dimension, tiles, minY = -64, maxY = 448 }));
            Reject("invalid_dimension", () => Call(new { command, world = java, dimension = "invalid", tiles }));
        });
        test("world-tiles reuses one Bedrock or archive copy and releases it when leaving the map", () =>
        {
            var archive = Path.Combine(root, "tiles.zip");
            ZipFile.CreateFromDirectory(java, archive);
            var temp = Path.Combine(Path.GetTempPath(), "PlayerDataBackend");
            using var backend = new BackendService();
            foreach (var world in new[] { bedrock, archive })
            {
                var before = Directory.GetDirectories(temp);
                var read = JsonSerializer.SerializeToElement(new { command = "world-tiles", world, dimension, cacheMap = true, tiles });
                backend.Execute(read);
                var copy = Directory.GetDirectories(temp).Except(before).Single();
                backend.Execute(read);
                Check(Directory.Exists(copy), "reading a second batch recreated the database");
                backend.Execute(JsonSerializer.SerializeToElement(new { command = "world-map-close" }));
                Check(!Directory.Exists(copy), "map still has a temporary world on disk");
            }
        });
        test("world-map subpixel cuts read the first block at or below the selected height in both editions", () =>
        {
            foreach (var (world, x, z) in new[] { (java, -15, -15), (bedrock, -1, -1) })
            {
                short Column(int sliceY)
                {
                    var r = JsonSerializer.SerializeToElement(Call(new
                    {
                        command = "world-map",
                        world,
                        dimension,
                        center = new { x, z },
                        radius = 1,
                        sliceY,
                        surface = true
                    }), Json.Options);
                    return BinaryPrimitives.ReadInt16LittleEndian(r.GetProperty("land").GetBytesFromBase64().AsSpan(6));
                }
                Check(Column(67) == 65 && Column(65) == 65 && Column(64) == WorldMap.Unexplored, "slice showed the roof or filled an empty column");
            }
        });
    }
}
