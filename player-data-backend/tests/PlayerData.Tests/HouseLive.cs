using System.Security.Cryptography;
using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class HouseLive
{
    public static int Run(string input, string output)
    {
        Directory.CreateDirectory(output);
        Dictionary<string, string> Hashes() => Directory.GetFiles(input, "*", SearchOption.AllDirectories).ToDictionary(p => Path.GetRelativePath(input, p), p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
        var before = Hashes();
        using var world = WorldSnapshot.Open(input, true);
        var player = world.ReadPlayer("~local_player"); var playerPos = BlockPos.FromNbt(player["Pos"]);
        var candidates = new List<(BlockPos Position, NbtCompound Nbt)>();
        foreach (var (key, value) in world.Database.Records())
        {
            if (key.Length != 9 || key[8] != 49) continue;
            using var stream = new MemoryStream(value);
            while (stream.Position < stream.Length)
            {
                var tag = BedrockNbt.Read(stream);
                if (tag["Items"] is NbtList { Count: > 0 } && tag["pairx"] is null)
                    candidates.Add((new((int)NbtData.Number(tag["x"])!, (int)NbtData.Number(tag["y"])!, (int)NbtData.Number(tag["z"])!), tag));
            }
        }
        if (candidates.Count == 0) throw new Exception("No occupied single container found in supplied test world.");
        var chosen = candidates.OrderBy(c => Math.Abs(c.Position.X - playerPos.X) + Math.Abs(c.Position.Z - playerPos.Z)).First();
        var bounds = new BlockBox(chosen.Position, chosen.Position);
        var native = BedrockStructures.Capture(new BedrockBlocks(world, 0), bounds, true);
        var manifest = new HouseManifest(1, Guid.NewGuid().ToString("N"), "真实存档容器验证", world.Info, "minecraft:overworld", bounds, "box", true, DateTimeOffset.UtcNow, []);
        var packagePath = Path.Combine(output, "real-container.mchouse"); HouseStore.Save(new(manifest, native), packagePath);
        var read = HouseStore.Load(packagePath); var actual = NbtData.At(read.Structure, ["structure", "palette", "default", "block_position_data", "0", "block_entity_data"]);
        if (!NbtData.Equal(actual, chosen.Nbt)) throw new Exception("Real container NBT differs after export and readback.");
        var target = Path.Combine(output, "ready-to-import.mcworld");
        new BackendService().Execute(JsonSerializer.SerializeToElement(new { command = "house-import", package = packagePath, target = input, player = "~local_player", output = target }, Json.Options));
        using var imported = WorldSnapshot.Open(target, true);
        var modifiedRecords = new List<string>();
        foreach (var record in world.Database.Records()) if (!record.Value.SequenceEqual(imported.Database.Get(record.Key)!)) modifiedRecords.Add(System.Text.Encoding.UTF8.GetString(record.Key));
        if (modifiedRecords.Count != 1 || modifiedRecords[0] != "~local_player") throw new Exception("Unexpected changes in world database.");
        var after = Hashes(); if (before.Count != after.Count || before.Any(p => after[p.Key] != p.Value)) throw new Exception("Source save modified.");
        var report = new { source = input, world.Info, chosen.Position, containerType = NbtData.Text(chosen.Nbt["id"]), itemStacks = ((NbtList)chosen.Nbt["Items"]!).Count, nbtRoundTripIdentical = true, sourceUnchanged = true, modifiedRecords, clientInteractionTested = false, output = target };
        File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(report, Json.Options)); Console.WriteLine(JsonSerializer.Serialize(report, Json.Options)); return 0;
    }
}
