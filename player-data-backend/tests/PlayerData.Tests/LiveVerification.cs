using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using fNbt;
using PlayerData.Core;

internal static class LiveVerification
{
    public static int Run(string source, string output)
    {
        Directory.CreateDirectory(output);
        var beforeFiles = Fingerprints(source);
        var service = new BackendService();
        object Call(object command) => service.Execute(JsonSerializer.SerializeToElement(command, Json.Options));
        var packagePath = Path.Combine(output, "original.mcplayer");
        var editedPath = Path.Combine(output, "edited.mcplayer");
        var destination = Path.Combine(output, "imported.mcworld");
        Call(new { command = "export", world = source, player = "~local_player", output = packagePath });
        var original = PackageStore.Load(packagePath);
        var inventory = (NbtList)original.Player["Inventory"]!;
        var index = Enumerable.Range(0, inventory.Count).First(i => inventory[i] is NbtCompound item && NbtData.Number(item["Count"]) > 1);
        var count = ((NbtCompound)inventory[index])["Count"]!.ByteValue;
        Call(new { command = "edit", package = packagePath, output = editedPath, edits = new[] { new EditOperation("set", ["Inventory", index.ToString(), "Count"], (count - 1) + "b") } });
        Call(new { command = "import", package = editedPath, target = source, player = "~local_player", output = destination, options = new ImportOptions("replace", ["inventory", "equipment"]) });
        using (var result = WorldSnapshot.Open(destination))
        {
            var actual = result.ReadPlayer("~local_player");
            if (!NbtData.Equal(actual, PackageStore.Load(editedPath).Player)) throw new Exception("Live player readback differs from edited package.");
        }
        var extracted = Path.Combine(output, "extracted");
        ZipFile.ExtractToDirectory(destination, extracted);
        var beforeDatabase = Path.Combine(output, "source-db-snapshot"); Directory.CreateDirectory(beforeDatabase);
        foreach (var file in Directory.GetFiles(Path.Combine(source, "db"))) if (Path.GetFileName(file) != "LOCK") File.Copy(file, Path.Combine(beforeDatabase, Path.GetFileName(file)));
        var changedRecords = new List<string>();
        using (var before = new BedrockDb(beforeDatabase))
        using (var after = new BedrockDb(Path.Combine(extracted, "db")))
        {
            var remaining = after.Records().ToDictionary(x => Convert.ToHexString(x.Key), x => x.Value);
            foreach (var record in before.Records())
            {
                if (!remaining.Remove(Convert.ToHexString(record.Key), out var value)) throw new Exception("Database record removed.");
                if (!record.Value.SequenceEqual(value)) changedRecords.Add(System.Text.Encoding.UTF8.GetString(record.Key));
            }
            if (remaining.Count != 0 || !changedRecords.SequenceEqual(new[] { "~local_player" })) throw new Exception("Unexpected database changes.");
        }
        var afterFiles = Fingerprints(source);
        if (beforeFiles.Count != afterFiles.Count || beforeFiles.Any(x => !afterFiles.TryGetValue(x.Key, out var value) || x.Value != value))
            throw new Exception("Source world changed during live verification.");
        foreach (var originalFile in beforeFiles.Where(x => !x.Key.StartsWith("db/")))
        {
            var path = Path.Combine(extracted, originalFile.Key);
            if (!File.Exists(path) || Fingerprint(path) != originalFile.Value) throw new Exception("Non-database file changed in output: " + originalFile.Key);
        }
        var report = new
        {
            sourceWorldVersion = original.Manifest.Source.Version, editedSlot = index,
            quantityBefore = count, quantityAfter = count - 1, changedRecords,
            originalFilesUnchanged = true, otherPlayerFieldsUnchanged = true, nonDatabaseFilesUnchanged = true,
            outputReadbackPassed = true, gameRuntimeTested = false
        };
        File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(report, Json.Options));
        Console.WriteLine(JsonSerializer.Serialize(report, Json.Options));
        return 0;
    }
    private static string Fingerprint(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
    private static Dictionary<string, string> Fingerprints(string root) => Directory.GetFiles(root, "*", SearchOption.AllDirectories)
        .ToDictionary(x => Path.GetRelativePath(root, x).Replace('\\', '/'), Fingerprint);
}
