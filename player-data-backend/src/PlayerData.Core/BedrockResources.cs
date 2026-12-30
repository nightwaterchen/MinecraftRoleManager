using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace PlayerData.Core;

internal sealed class BedrockResources
{
    private readonly Dictionary<string, (string File, long Offset, int Length)> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> names = [];
    private readonly Dictionary<string, string> atlas = [];

    public BedrockResources()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var packages = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
        if (packages is null) return;
        foreach (var name in packages.GetSubKeyNames().Where(n => n.StartsWith("Microsoft.MinecraftUWP_")).OrderDescending())
        {
            using var key = packages.OpenSubKey(name);
            if (key?.GetValue("PackageRootFolder") is not string location) continue;
            var root = Path.Combine(location, "data", "resource_packs");
            if (!Directory.Exists(root)) continue;
            foreach (var folder in Directory.GetDirectories(root, "vanilla*").OrderBy(f =>
                Version.TryParse(Path.GetFileName(f).Replace("vanilla_", ""), out var v) ? v : new Version(0, 0)))
            {
                try
                {
                    foreach (var dir in new[] { "textures/items", "textures/blocks", "textures/entity", "textures/models/armor", "textures/ui", "textures" })
                    {
                        var path = Path.Combine(folder, dir);
                        if (Directory.Exists(path))
                            foreach (var file in Directory.EnumerateFiles(path, "*.png"))
                                files[dir + "/" + Path.GetFileName(file)] = (file, 0, (int)new FileInfo(file).Length);
                        Index(Path.Combine(folder, "__brarchive", dir + ".brarchive"), dir);
                    }
                    var lang = Path.Combine(folder, "texts", "zh_CN.lang");
                    if (File.Exists(lang))
                        foreach (var line in File.ReadLines(lang))
                        {
                            var split = line.IndexOf('=');
                            if (split > 0 && (line.StartsWith("item.") || line.StartsWith("tile.")))
                                names[line[..split]] = line[(split + 1)..].Split('#')[0].Trim();
                        }
                    foreach (var catalog in new[] { "item_texture.json", "terrain_texture.json" })
                    {
                        var file = Path.Combine(folder, "textures", catalog);
                        var path = "textures/" + catalog;
                        var bytes = File.Exists(file) ? File.ReadAllBytes(file) : Read(path);
                        files.Remove(path);
                        if (bytes is null) continue;
                        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                        using var data = JsonDocument.ParseValue(ref reader);
                        if (!data.RootElement.TryGetProperty("texture_data", out var entries)) continue;
                        foreach (var entry in entries.EnumerateObject())
                        {
                            if (!entry.Value.TryGetProperty("textures", out var texture)) continue;
                            if (texture.ValueKind == JsonValueKind.Array && texture.GetArrayLength() > 0) texture = texture[0];
                            if (texture.ValueKind == JsonValueKind.String) atlas[entry.Name] = texture.GetString()! + ".png";
                        }
                    }
                }
                catch (Exception e) when (ItemImages.ResourceError(e)) { /* Retain any available images from the other packs. */ }
            }
            break;
        }
    }

    // Bedrock archive v1. See https://github.com/bedrock-crustaceans/brarchive/blob/main/FORMAT.md
    private void Index(string path, string directory)
    {
        if (!File.Exists(path)) return;
        using var file = File.OpenRead(path);
        using var reader = new BinaryReader(file);
        if (file.Length < 16 || reader.ReadUInt64() != 0x267052A0B125277DUL) return;
        var count = reader.ReadUInt32();
        var start = 16L + count * 256L;
        if (reader.ReadUInt32() != 1 || start > file.Length) return;
        for (var i = 0; i < count; i++)
        {
            file.Position = 16L + i * 256L;
            var length = reader.ReadByte();
            if (length > 247) continue;
            var name = Encoding.UTF8.GetString(reader.ReadBytes(length));
            file.Position = 16L + i * 256L + 248;
            var offset = start + reader.ReadUInt32();
            var size = reader.ReadInt32();
            if (size > 0 && offset + size <= file.Length) files[directory + "/" + name] = (path, offset, size);
        }
    }

    internal byte[]? Read(string key)
    {
        if (!files.TryGetValue(key, out var entry) || entry.Length > 4194304) return null;
        using var stream = File.OpenRead(entry.File);
        stream.Position = entry.Offset;
        var bytes = new byte[entry.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public ItemImage Get(string id)
    {
        var house = id == "housebridge:deployer" || id.StartsWith("housebridge:h");
        if (!house && !id.StartsWith("minecraft:")) return new(id, null, null);
        var key = house ? "gold_block" : id[10..];
        var texture = key switch
        {
            "golden_apple" => "apple_golden", "enchanted_golden_apple" => "apple_golden",
            "clock" => "clock_item", "bow" => "bow_standby", "crossbow" => "crossbow_standby",
            "crafting_table" => "crafting_table_top", "lodestone" => "lodestone_side",
            "beef" or "porkchop" or "chicken" or "mutton" or "rabbit" => key + "_raw",
            _ when key.StartsWith("cooked_") => key[7..] + "_cooked",
            _ when key.StartsWith("wooden_") => "wood_" + key[7..],
            _ when key.StartsWith("golden_") => "gold_" + key[7..],
            _ when key.EndsWith("_log") => "log_" + key[..^4],
            _ when key.EndsWith("_seeds") => "seeds_" + key[..^6],
            _ => key
        };
        var name = house ? "房屋部署" : names.GetValueOrDefault($"item.{key}.name") ?? names.GetValueOrDefault($"tile.{key}.name")
            ?? names.GetValueOrDefault($"tile.{key}.{key}.name") ?? names.GetValueOrDefault($"item.{texture}.name")
            ?? BedrockVersionCatalog.ItemName(key) ?? id;
        foreach (var path in new[] { $"textures/items/{key}.png", atlas.GetValueOrDefault(key), $"textures/blocks/{key}.png",
            $"textures/items/{texture}.png", $"textures/blocks/{texture}.png", atlas.GetValueOrDefault(texture) })
            if (path is not null && Read(path) is byte[] png) return ItemImages.Image(name, png, path);
        return new(name, null, null);
    }
}
