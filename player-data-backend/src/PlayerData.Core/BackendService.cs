using System.Reflection;
using System.Text.Json;
using fNbt;

namespace PlayerData.Core;

public sealed class BackendService(string? libraryRoot = null) : IDisposable
{
    public static string ManagerVersion { get; } = typeof(BackendService).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    private readonly RoleWorkspace roles = new(libraryRoot);
    private readonly ItemImages images = new();
    // Bedrock opens a disposable copy of LevelDB. Keep one such copy (or one
    // unpacked archive) for the lifetime of the map, never for an export.
    private readonly Lock mapLock = new();
    private WorldSnapshot? mapCopy;
    private string? mapSource;
    private void CloseMap()
    {
        lock (mapLock)
        {
            mapCopy?.Dispose();
            mapCopy = null;
            mapSource = null;
        }
    }
    public void Dispose()
    {
        CloseMap();
        roles.Withdrawals.Restore();
    }

    public string PackagesFolder => roles.PackagesFolder;
    public object Execute(JsonElement request)
    {
        string Required(string name) => request.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw new BackendException("missing_argument", "缺少参数：" + name);
        var command = Required("command");
        if (command == "world-map-close") { CloseMap(); return new { closed = true }; }
        if (command is "house-blocks" or "world-tiles" or "world-map" &&
            request.TryGetProperty("cacheMap", out var cache) && cache.ValueKind == JsonValueKind.True)
        {
            var path = Path.GetFullPath(Required("world"));
            if (File.Exists(path) || Directory.Exists(Path.Combine(path, "db")))
            {
                lock (mapLock)
                {
                    if (mapSource != path)
                    {
                        CloseMap();
                        mapCopy = WorldSnapshot.Open(path, readOnly: true);
                        mapSource = path;
                    }
                    return HouseService.Execute(request, mapCopy);
                }
            }
        }
        if (command.StartsWith("house-", StringComparison.Ordinal) || command is "world-map" or "world-tiles") return HouseService.Execute(request);
        if (RoleWorkspace.Commands.Contains(command)) return roles.Execute(command, request, Required);
        switch (command)
        {
            case "item-images":
                return images.Read(roles.Current.Manifest, roles.SourcePath, request.GetProperty("ids").Deserialize<string[]>() ?? []);
            case "block-images":
                var source = request.GetProperty("source").Deserialize<WorldInfo>(Json.Options);
                if (source is null || string.IsNullOrEmpty(source.Version)) throw new BackendException("missing_argument", "缺少地图版本。");
                return images.BlockImages(source, Required("world"), request.GetProperty("ids").Deserialize<string[]>() ?? []);
            case "role-appearance":
                return images.Appearance(roles.Current, roles.SourcePath);
            case "package-appearance":
                return images.Appearance(PackageStore.ReadAppearance(Required("package")), null, portraitOnly: true);
            case "capabilities": return new
            {
                version = ManagerVersion, protocolVersion = 1,
                commands = new[] { "discover", "inspect", "export", "show", "edit", "plan-import", "import", "role-plan", "role-import", "item-images", "block-images", "role-appearance", "package-appearance", "world-map-close" }.Concat(HouseService.Commands).Concat(RoleWorkspace.Commands),
                editions = new[] { "java", "bedrock-unencrypted" },
                accessoryAdapters = new[] { "curios-1.20.1", "curios-1.21.1", "trinkets-1.20.1" },
                itemWorldData = new { java = new[] { "1.20.1", "1.21.1" }, types = new[] { "sophisticatedbackpacks", "minecraft:filled_map" },
                    java1201Only = new[] { "twilightforest:filled_magic_map", "twilightforest:filled_maze_map", "twilightforest:filled_ore_map" } },
                importModes = new[] { "replace", "merge" },
                sections = new[] { "inventory", "equipment", "enderChest", "experience", "vitals", "effects", "curios", "trinkets" },
                javaPresetVersions = new[] { "1.12.2", "1.16.5", "1.18.2", "1.20.1", "1.21.1" },
                bedrockPresetVersions = BedrockVersionCatalog.Versions,
                crossVersionConversion = "vanilla-items-only", crossEditionItems = true, crossVersionVault = true,
                crossVersionSections = new[] { "inventory", "equipment", "enderChest" }, itemRegistryValidation = "saved-forge-registry",
                vanillaItemValidation = "version-stack-equipment", writesOriginalWorld = false,
                presets = "local", backupTarget = true, houseDeployment = new { bedrock = "addon", java = "native-structure-command", javaVisualMod = "forge-1.20.1", portable = true, maximumSize = "64x256x64", ownershipDetection = "heuristic-only", standingPlane = true, indoorAir = true, terrainRestore = true }
            };
            case "discover":
                return Discover(request.TryGetProperty("roots", out var roots) ? roots.Deserialize<string[]>(Json.Options) : null);
            case "inspect":
                using (var world = WorldSnapshot.Open(Required("world"), readOnly: true))
                {
                    var players = WithLocalNames(world);
                    if (request.TryGetProperty("player", out var selected))
                    {
                        var player = world.ReadPlayer(selected.GetString()!);
                        return new { world = world.Info, players, player = Describe(player, world.Info) };
                    }
                    return new { world = world.Info, players };
                }
            case "export":
                using (var world = WorldSnapshot.Open(Required("world"), readOnly: true))
                {
                    var id = Required("player");
                    var output = Required("output");
                    EnsureOutside(Required("world"), output);
                    var warnings = new List<string>();
                    var package = PortableHouses.Capture(world, id, warnings);
                    warnings.AddRange(package.ItemWarnings);
                    ValidateVersion(package);
                    PackageStore.Save(package, output);
                    return new { output = Path.GetFullPath(output), package.Manifest, warnings };
                }
            case "show":
                var shown = PackageStore.Load(Required("package"));
                return new { shown.Manifest, player = Describe(shown.Player, shown.Manifest.Source, shown), warnings = shown.ItemWarnings };
            case "edit":
                var input = PackageStore.Load(Required("package"));
                var edits = request.GetProperty("edits").Deserialize<EditOperation[]>(Json.Options) ?? throw new BackendException("missing_edits", "缺少编辑操作。");
                var edited = PortableHouses.Filter(input, NbtData.ApplyEdits(input.Player, edits));
                ValidateVersion(edited);
                var editedOutput = Required("output");
                PackageStore.Save(edited, editedOutput);
                return new { output = Path.GetFullPath(editedOutput), player = Describe(edited.Player, edited.Manifest.Source, edited), warnings = edited.ItemWarnings };
            case "plan-import":
            case "import":
            case "role-plan":
            case "role-import":
                var draft = command.StartsWith("role-", StringComparison.Ordinal);
                var packageToImport = draft ? roles.Current : PackageStore.Load(Required("package"));
                ValidateVersion(packageToImport);
                var targetPath = Required("target");
                var targetId = Required("player");
                var settings = request.GetProperty("options").Deserialize<ImportOptions>(Json.Options)
                    ?? throw new BackendException("missing_options", "必须明确给出导入模式和分组。");
                if (settings.Sections is null || settings.CustomPaths?.Any(x => x is null) == true) throw new BackendException("invalid_options", "分组和自定义路径必须为数组。");
                var destination = command is "import" or "role-import" ? Required("output") : null;
                if (draft && destination is not null) roles.CheckDestination(destination);
                if (destination is not null) { EnsureOutside(targetPath, destination); WorldSnapshot.EnsureNewOutput(destination); }
                var protect = settings.BackupTarget && settings.Mode == "replace";
                using (var targetWorld = WorldSnapshot.Open(targetPath, destination is not null, readOnly: destination is null,
                    stagingFor: destination, deferJavaCopy: protect && destination is not null))
                {
                    // Capture from the same snapshot as the import, before any storage remapping or writes.
                    (PlayerPackage Package, string Path)? backup = null;
                    string? backupIssue = null;
                    if (protect)
                    {
                        try { backup = roles.PrepareBackup(targetWorld, targetPath, targetId, destination); }
                        catch (Exception e) when (e is BackendException or IOException or UnauthorizedAccessException or InvalidDataException or NbtFormatException or JsonException)
                        { backupIssue = "无法完整备份目标玩家。" + e.Message; }
                    }
                    var targetPlayer = backup?.Package.Player ?? targetWorld.ReadPlayer(targetId);
                    var prepared = Migration.Prepare(packageToImport, targetWorld.Info, targetPlayer, settings, targetWorld, destination is not null && !protect);
                    if (backupIssue is not null)
                    {
                        if (destination is not null) throw new BackendException("backup_failed", backupIssue);
                        return prepared.Plan with { CanApply = false, Conflicts = [backupIssue, .. prepared.Plan.Conflicts] };
                    }
                    if (destination is null) return prepared.Plan;
                    if (!prepared.Plan.CanApply) throw new BackendException("import_conflict", string.Join("；", prepared.Plan.Conflicts));
                    if (backup is { } saved)
                    {
                        try { PackageStore.Save(saved.Package, saved.Path); }
                        catch (Exception e) when (e is BackendException or IOException or UnauthorizedAccessException or InvalidDataException)
                        { throw new BackendException("backup_failed", "目标玩家备份失败，未生成副本。" + e.Message); }
                        if (targetWorld.ReadOnly) targetWorld.StageAfterBackup();
                        // Build the storage writers against the writable root, never the preview's paths.
                        prepared = Migration.Prepare(packageToImport, targetWorld.Info, targetPlayer, settings, targetWorld, apply: true);
                        if (!prepared.Plan.CanApply) throw new BackendException("import_conflict", string.Join("；", prepared.Plan.Conflicts));
                    }
                    targetWorld.WritePlayer(targetId, prepared.Player);
                    targetWorld.Publish(destination);
                    if (draft) roles.Withdrawals.Commit(packageToImport, settings.Sections);
                    return new ImportResult(Path.GetFullPath(destination), prepared.Plan, backup?.Path);
                }
            default: throw new BackendException("unknown_command", "未知命令：" + command);
        }
    }

    // Local nickname caches are hints for the picker only. UUID remains the sole Java server player key.
    private static PlayerInfo[] WithLocalNames(WorldSnapshot world)
    {
        var players = world.Players();
        if (world.Info.Edition != Edition.Java || players.All(p => p.Id == "local")) return players;
        var parent = Directory.GetParent(world.Root);
        if (parent?.Name.Equals("saves", StringComparison.OrdinalIgnoreCase) == true) parent = parent.Parent;
        if (parent is null) return players;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in new[] { "usercache.json", "usernamecache.json" })
        {
            var path = Path.Combine(parent.FullName, file);
            if (!File.Exists(path)) continue;
            try
            {
                using var cache = JsonDocument.Parse(File.ReadAllBytes(path));
                if (cache.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var row in cache.RootElement.EnumerateArray())
                        if (row.ValueKind == JsonValueKind.Object && row.TryGetProperty("uuid", out var uuid) && row.TryGetProperty("name", out var name)
                            && uuid.ValueKind == JsonValueKind.String && name.ValueKind == JsonValueKind.String)
                            names.TryAdd(uuid.GetString()!, name.GetString()!);
                if (cache.RootElement.ValueKind == JsonValueKind.Object)
                    foreach (var entry in cache.RootElement.EnumerateObject())
                        if (entry.Value.ValueKind == JsonValueKind.String) names.TryAdd(entry.Name, entry.Value.GetString()!);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return players.Select(p => p with { Name = names.GetValueOrDefault(p.Id) }).ToArray();
    }

    public static object Describe(NbtCompound player, WorldInfo world, PlayerPackage? package = null) => new
    {
        containers = Containers.Describe(player, world, package),
        data = NbtData.View(player)
    };

    internal static void ValidateVersion(PlayerPackage package)
    {
        if (package.Manifest.Source.Edition == Edition.Java && package.Player["DataVersion"] is NbtInt version && version.Value != package.Manifest.Source.DataVersion)
            throw new BackendException("version_mismatch", "角色数据的 DataVersion 与角色包版本不一致。");
    }
    internal static void EnsureOutside(string source, string destination)
    {
        if (WorldSnapshot.Overlaps(source, destination)) throw new BackendException("invalid_output", "输出必须是目标存档之外的新文件或目录。");
    }

    public static object[] Discover(string[]? additionalRoots)
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roots = new List<string>
        {
            Path.Combine(roaming, ".minecraft", "saves"),
            Path.Combine(roaming, ".minecraft", "versions"),
            Path.Combine(roaming, "PrismLauncher", "instances"),
            Path.Combine(roaming, "MultiMC", "instances"),
            Path.Combine(roaming, "Minecraft Bedrock", "Users"),
            Path.Combine(local, "Packages", "Microsoft.MinecraftUWP_8wekyb3d8bbwe", "LocalState", "games", "com.mojang", "minecraftWorlds")
        };
        roots.AddRange(LauncherFolders());
        if (additionalRoots is not null) roots.AddRange(additionalRoots);
        return DiscoverRoots(roots);
    }

    internal static object[] DiscoverRoots(IEnumerable<string> roots)
    {
        var worlds = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots.Where(Directory.Exists).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)) Walk(root, 0);
        return worlds.Values.ToArray();
        void Walk(string path, int depth)
        {
            if (depth > 7 || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return;
            // An interrupted import leaves <output>.partial-<guid>; it is not a finished world.
            if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path), @"\.partial-[0-9a-f]{32}$")) return;
            if (File.Exists(Path.Combine(path, "level.dat")))
            {
                var name = Path.GetFileName(path);
                var bedrock = Directory.Exists(Path.Combine(path, "db"));
                string? version = null;
                try
                {
                    if (bedrock)
                    {
                        var names = Path.Combine(path, "levelname.txt");
                        if (File.Exists(names)) name = File.ReadAllText(names).Trim();
                        // Populate the preset selector without opening or copying the world's database.
                        var info = WorldSnapshot.ReadBedrockLevel(File.ReadAllBytes(Path.Combine(path, "level.dat"))).Info;
                        version = info.Version;
                        if (name == Path.GetFileName(path)) name = info.Name;
                    }
                    else
                    {
                        var metadata = NbtData.Read(File.ReadAllBytes(Path.Combine(path, "level.dat")), Edition.Java);
                        name = NbtData.Text(NbtData.At(metadata, ["Data", "LevelName"])) ?? name;
                    }
                }
                // A damaged or locked level.dat still marks a candidate world; one bad save must not fail the whole listing.
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or fNbt.NbtFormatException or BackendException) { }
                worlds[path] = new { path, edition = bedrock ? "bedrock" : "java", name, version };
                return;
            }
            try { foreach (var child in Directory.EnumerateDirectories(path)) Walk(child, depth + 1); }
            catch (UnauthorizedAccessException) { /* Other OS users' directories are not candidates. */ }
            catch (IOException) { /* Removed or disconnected path. */ }
        }
    }

    // Game folders registered in PCL (registry) and HMCL (.hmcl/hmcl.json beside the exe); either may isolate saves under versions/<name>/saves.
    internal static IEnumerable<string> LauncherFolders()
    {
        var folders = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var pcl = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\PCL");
                if (pcl?.GetValue("LaunchFolders") is string value) folders.AddRange(PclFolders(value));
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { /* Unreadable launcher settings only lose those extra roots. */ }
        }
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        foreach (var dir in new[] { desktop, downloads }.Where(d => d.Length > 0))
            foreach (var config in new[] { Path.Combine(dir, ".hmcl", "hmcl.json"), Path.Combine(dir, "hmcl.json") })
                folders.AddRange(HmclFolders(config, dir));
        return folders;
    }

    internal static IEnumerable<string> PclFolders(string launchFolders) =>
        launchFolders.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry[(entry.IndexOf('>') + 1)..]).Where(Path.IsPathFullyQualified);

    internal static IEnumerable<string> HmclFolders(string config, string launcherDirectory)
    {
        try
        {
            if (!File.Exists(config)) return [];
            using var document = JsonDocument.Parse(File.ReadAllText(config));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("configurations", out var profiles) || profiles.ValueKind != JsonValueKind.Object) return [];
            return profiles.EnumerateObject()
                .Select(profile => profile.Value.ValueKind == JsonValueKind.Object && profile.Value.TryGetProperty("gameDir", out var dir) && dir.ValueKind == JsonValueKind.String ? dir.GetString() : null)
                .Where(dir => !string.IsNullOrWhiteSpace(dir)).Select(dir => Path.GetFullPath(dir!, launcherDirectory)).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return []; }
    }
}
