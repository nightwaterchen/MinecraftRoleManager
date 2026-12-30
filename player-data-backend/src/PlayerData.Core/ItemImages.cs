using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PlayerData.Core;

// Read original PNGs on demand. Nothing from the client or mod jars is bundled, copied to disk or executed.
internal sealed record ItemImage(string Name, string? Png, string? Resource);

internal sealed partial class ItemImages
{
    private string? lastKey;
    private JavaResources? java;
    private BedrockResources? bedrock;
    private readonly Dictionary<string, ItemImage> cache = [];
    private static readonly byte[] Png = [137, 80, 78, 71, 13, 10, 26, 10];

    internal static ItemImage Image(string name, byte[]? bytes, string? path) =>
        bytes is { Length: <= 1048576 } && bytes.AsSpan().StartsWith(Png)
        ? new(name, Convert.ToBase64String(bytes), path) : new(name, null, null);

    private void SelectResources(PackageManifest manifest, string? path) =>
        SelectResources(manifest.Source, path, manifest.ResourcePackFolder);

    private void SelectResources(WorldInfo world, string? path, string? packFolder)
    {
        var directory = path is null ? null : GameFolder(path);
        if (directory is null && packFolder is { Length: > 0 } hint &&
            hint is not ("." or "..") && hint.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
        {
            directory = BackendService.LauncherFolders().Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft"))
                .SelectMany(d => new[] { Path.Combine(d, hint), Path.Combine(d, "versions", hint) })
                .FirstOrDefault(d => Directory.Exists(Path.Combine(d, "mods")));
        }
        var key = $"{world.Edition}|{world.DataVersion}|{directory}";
        if (key != lastKey)
        {
            cache.Clear();
            java = null;
            if (world.Edition == Edition.Java) java = new JavaResources(directory, world);
            else bedrock ??= new BedrockResources();
            lastKey = key;
        }
    }

    private static string[] ResourceIds(string[] ids) => ids.Where(id => id is not null && id != "minecraft:air" &&
        Regex.IsMatch(id, @"\A[a-z0-9_.-]+:[a-z0-9_./-]+\z") && !id.Contains("..")).Distinct().Take(256).ToArray();

    // A map can be opened before there is any role draft. Only use block textures
    // from this world's game files, never the currently selected character's icons.
    public Dictionary<string, string> BlockImages(WorldInfo world, string path, string[] ids)
    {
        SelectResources(world, path, null);
        var requested = ResourceIds(ids);
        Dictionary<string, string> result = [];
        using var archives = new OpenArchives();
        java?.LocateMods(requested);
        foreach (var id in requested)
        {
            var parts = id.Split(':', 2);
            try
            {
                var png = java is not null ? java.ReadTexture($"{parts[0]}:block/{parts[1]}", "", archives)?.Png :
                    parts[0] == "minecraft" ? Image("", bedrock!.Read($"textures/blocks/{parts[1]}.png"), null)?.Png : null;
                if (png is not null) result[id] = png;
            }
            catch (Exception ex) when (ResourceError(ex)) { /* Fall back to the map palette for this block. */ }
        }
        return result;
    }

    public Dictionary<string, ItemImage> Read(PackageManifest manifest, string? path, string[] ids)
    {
        SelectResources(manifest, path);
        var requested = ResourceIds(ids);
        Dictionary<string, ItemImage> result = [];
        using var archives = new OpenArchives();
        java?.LocateMods(requested.Where(id => !cache.ContainsKey(id)));
        foreach (var id in requested)
        {
            if (!cache.TryGetValue(id, out var art))
            {
                try { art = java is not null ? java.Get(id, archives) : bedrock!.Get(id); }
                catch (Exception ex) when (ResourceError(ex)) { art = new(id, null, null); }
                cache[id] = art;
            }
            result[id] = art;
        }
        return result;
    }

    internal static string? GameFolder(string path)
    {
        var folder = Directory.GetParent(Path.GetFullPath(path));
        if (folder?.Name.Equals("saves", StringComparison.OrdinalIgnoreCase) == true) folder = folder.Parent;
        return folder is not null && (Directory.Exists(Path.Combine(folder.FullName, "mods")) ||
             File.Exists(Path.Combine(folder.FullName, folder.Name + ".jar")) || folder.Name == ".minecraft") ? folder.FullName : null;
    }

    internal static bool ResourceError(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or InvalidOperationException;

    private readonly record struct ArchiveSource(string File, string? Nested = null);

    private sealed class OpenArchives : IDisposable
    {
        private readonly Dictionary<ArchiveSource, ZipArchive> files = [];
        public ZipArchive Get(ArchiveSource file)
        {
            if (files.TryGetValue(file, out var zip)) return zip;
            if (file.Nested is null) return files[file] = ZipFile.OpenRead(file.File);
            var entry = Get(new(file.File)).GetEntry(file.Nested) ?? throw new InvalidDataException();
            return files[file] = new ZipArchive(entry.Open(), ZipArchiveMode.Read);
        }
        public void Dispose() { foreach (var zip in files.Values.Reverse()) zip.Dispose(); }
    }

    private sealed partial class JavaResources
    {
        private readonly Dictionary<string, ArchiveSource> modelFiles = new(StringComparer.Ordinal);
        private readonly Dictionary<ArchiveSource, string> bundled = [];
        public string? Instance { get; }
        public string[] SkinFolders { get; }
        private readonly Dictionary<string, string> names = [];
        private readonly HashSet<string> langs = [];
        private readonly HashSet<string> known = ["minecraft"];
        private readonly Dictionary<string, string> remaining = [];
        private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        public JavaResources(string? folder, WorldInfo world)
        {
            Instance = folder;
            var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
            var launchers = BackendService.LauncherFolders().Append(home).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var dirs = new List<string>();
            if (folder is not null) dirs.Add(folder);
            if (Regex.IsMatch(world.Version, @"\A[a-zA-Z0-9_.-]+\z") && !world.Version.Contains(".."))
                foreach (var root in launchers.Prepend(folder).OfType<string>())
                {
                    dirs.Add(Path.Combine(root, "versions", world.Version));
                    dirs.Add(Path.Combine(root, world.Version));
                }
            // A launcher may use a pack's name rather than the game version for its client jar.
            foreach (var root in launchers)
                foreach (var baseDir in new[] { root, Path.Combine(root, "versions") }.Where(Directory.Exists))
                {
                    try { dirs.AddRange(Directory.GetDirectories(baseDir)); }
                    catch (Exception e) when (ResourceError(e)) { }
                }
            var candidates = dirs.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            SkinFolders = candidates.Concat(launchers).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(d => !string.Equals(d, folder, StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(Path.Combine(d, "CustomSkinLoader", "caches"))).ToArray();
            foreach (var dir in candidates)
            {
                var file = Path.Combine(dir, new DirectoryInfo(dir).Name + ".jar");
                if (!File.Exists(file)) continue;
                try
                {
                    using var zip = ZipFile.OpenRead(file);
                    using var version = Json(zip, "version.json");
                    if (version?.RootElement.TryGetProperty("world_version", out var dv) != true || dv.GetInt32() != world.DataVersion ||
                        zip.GetEntry("assets/minecraft/lang/en_us.json") is null) continue;
                    Index(zip, new(file));
                    var indexName = world.DataVersion switch { 3465 => "5", 3955 => "17", _ => null };
                    var config = Path.ChangeExtension(file, ".json");
                    if (File.Exists(config))
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllBytes(config), Lenient);
                        if (doc.RootElement.TryGetProperty("assetIndex", out var ai) && ai.TryGetProperty("id", out var value)) indexName = value.GetString();
                    }
                    if (indexName is not null && Regex.IsMatch(indexName, @"\A[a-zA-Z0-9_.-]+\z"))
                    {
                        var roots = launchers.Prepend(Directory.GetParent(dir)?.FullName).Prepend(Directory.GetParent(dir)?.Parent?.FullName).OfType<string>();
                        foreach (var root in roots)
                        {
                            var index = Path.Combine(root, "assets", "indexes", indexName + ".json");
                            if (!File.Exists(index)) continue;
                            using var json = JsonDocument.Parse(File.ReadAllBytes(index));
                            if (!json.RootElement.GetProperty("objects").TryGetProperty("minecraft/lang/zh_cn.json", out var lang)) continue;
                            var hash = lang.GetProperty("hash").GetString();
                            if (hash is null || !Regex.IsMatch(hash, @"\A[0-9a-f]{40}\z")) continue;
                            var langFile = Path.Combine(root, "assets", "objects", hash[..2], hash);
                            if (!File.Exists(langFile)) continue;
                            using var data = JsonDocument.Parse(File.ReadAllBytes(langFile));
                            LoadNames(data);
                            break;
                        }
                    }
                    break;
                }
                catch (Exception e) when (ResourceError(e) || e is KeyNotFoundException or FormatException) { }
            }
            if (folder is null) return;
            var mods = Path.Combine(folder, "mods");
            if (!Directory.Exists(mods)) return;
            foreach (var file in Directory.EnumerateFiles(mods, "*.jar"))
                remaining[file] = Compact(Path.GetFileNameWithoutExtension(file));
        }

        private static string Compact(string s) => Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]", "");

        public void LocateMods(IEnumerable<string> ids)
        {
            var needed = ids.Select(id => id.Split(':')[0]).Distinct().Except(known).ToArray();
            if (needed.Length == 0) return;
            var hints = needed.Select(Compact).ToArray();
            // Names only order the search. The archive paths determine which namespace a jar really provides.
            var candidates = remaining.OrderByDescending(x => hints.Any(s => x.Value.Contains(s, StringComparison.Ordinal))).ToArray();
            foreach (var (file, _) in candidates)
            {
                remaining.Remove(file);
                try { using var zip = ZipFile.OpenRead(file); Index(zip, new(file)); }
                catch (Exception e) when (ResourceError(e)) { /* A damaged mod should not hide other icons. */ }
                if (needed.All(known.Contains)) break;
            }
            // Forge Jar-in-Jar packs can hold the only copy of an item's model and texture.
            foreach (var (file, hint) in bundled.ToArray())
            {
                if (!needed.Any(ns => !known.Contains(ns) && hint.Contains(Compact(ns), StringComparison.Ordinal))) continue;
                bundled.Remove(file);
                try { using var archives = new OpenArchives(); Index(archives.Get(file), file); }
                catch (Exception e) when (ResourceError(e)) { /* Skip just this bundled resource. */ }
            }
        }

        private void Index(ZipArchive zip, ArchiveSource file)
        {
            foreach (var entry in zip.Entries)
            {
                var path = entry.FullName;
                if (file.Nested is null && entry.Length is > 0 and <= 67108864 &&
                    (path.StartsWith("META-INF/jarjar/") || path.StartsWith("META-INF/jars/")) && path.EndsWith(".jar"))
                    bundled.TryAdd(new(file.File, path), Compact(Path.GetFileNameWithoutExtension(path)));
                if (path.StartsWith("assets/", StringComparison.Ordinal) && (path.Contains("/textures/") && path.EndsWith(".png", StringComparison.Ordinal)
                    || path.Contains("/models/") && path.EndsWith(".json", StringComparison.Ordinal) || path.EndsWith("/lang/zh_cn.json", StringComparison.Ordinal)))
                {
                    modelFiles.TryAdd(path, file);
                    var end = path.IndexOf('/', 7);
                    if (end > 7 && path.Contains("/models/item/")) known.Add(path[7..end]);
                }
            }
        }

        private static JsonDocument? Json(ZipArchive zip, string path)
        {
            if (zip.GetEntry(path) is not { Length: > 0 and <= 4194304 } entry) return null;
            using var stream = entry.Open();
            return JsonDocument.Parse(stream, Lenient);
        }

        private void LoadNames(JsonDocument? doc)
        {
            if (doc?.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String) continue;
                try
                {
                    if (p.Name.StartsWith("item.") || p.Name.StartsWith("block.")) names.TryAdd(p.Name, p.Value.GetString()!);
                }
                catch (InvalidOperationException) { /* One invalid UTF-16 escape in a mod tooltip. */ }
            }
        }

        private static string Resource(string reference, string category, string extension)
        {
            var parts = reference.Split(':', 2);
            return $"assets/{(parts.Length == 2 ? parts[0] : "minecraft")}/{category}/{parts[^1]}.{extension}";
        }

        public ItemImage Get(string id, OpenArchives archives)
        {
            var parts = id.Split(':', 2);
            var lang = $"assets/{parts[0]}/lang/zh_cn.json";
            if (langs.Add(lang) && modelFiles.TryGetValue(lang, out var language))
            {
                try { using var doc = Json(archives.Get(language), lang); LoadNames(doc); }
                catch (Exception e) when (ResourceError(e)) { /* A broken translation must not hide the PNG. */ }
            }
            var key = id.Replace(':', '.').Replace('/', '.');
            var title = names.GetValueOrDefault("item." + key) ?? names.GetValueOrDefault("block." + key) ?? id;
            var model = Resource($"{parts[0]}:item/{parts[1]}", "models", "json");
            var maps = new Dictionary<string, string>();
            for (var depth = 0; depth < 8 && modelFiles.TryGetValue(model, out var jar); depth++)
            {
                using var doc = Json(archives.Get(jar), model);
                if (doc is null) break;
                if (doc.RootElement.TryGetProperty("textures", out var slots))
                    foreach (var slot in slots.EnumerateObject())
                        if (slot.Value.ValueKind == JsonValueKind.String) maps.TryAdd(slot.Name, slot.Value.GetString()!);
                if (maps.ContainsKey("layer0") || !doc.RootElement.TryGetProperty("parent", out var parent) || parent.ValueKind != JsonValueKind.String) break;
                model = Resource(parent.GetString()!, "models", "json");
            }
            foreach (var refName in new[] { "layer0", "all", "side", "front", "particle", "texture", "top", "0" })
            {
                if (!maps.TryGetValue(refName, out var reference)) continue;
                for (var i = 0; reference.StartsWith('#') && i < 10; i++) reference = maps.GetValueOrDefault(reference[1..]) ?? "";
                var image = ReadTexture(reference, title, archives);
                if (image is not null) return image;
            }
            // Match the two bundled HouseBridge item models even when the world has no mods folder.
            if (id == "housebridge:deployer") return ReadTexture("minecraft:block/gold_block", "房屋胶囊", archives) ?? new("房屋胶囊",null,null);
            if (id == "housebridge:selector") return ReadTexture("minecraft:item/stick", "房屋选区工具", archives) ?? new("房屋选区工具",null,null);
            return ReadTexture($"{parts[0]}:item/{parts[1]}", title, archives) ?? ReadTexture($"{parts[0]}:block/{parts[1]}", title, archives) ?? new(title, null, null);
        }

        public ItemImage? ReadTexture(string reference, string title, OpenArchives archives)
        {
            var path = Resource(reference, "textures", "png");
            if (!modelFiles.TryGetValue(path, out var jar)) return null;
            var zip = archives.Get(jar);
            if (zip.GetEntry(path) is not { Length: > 0 and <= 1048576 } entry) return null;
            using var data = entry.Open();
            using var buffer = new MemoryStream();
            data.CopyTo(buffer);
            return Image(title, buffer.ToArray(), path);
        }
    }
}
