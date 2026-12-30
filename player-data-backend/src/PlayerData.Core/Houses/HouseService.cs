using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using fNbt;

namespace PlayerData.Core;

public static class HouseService
{
    public static readonly string[] Commands = ["house-preview", "house-blocks", "house-suggest", "house-export", "house-show", "house-native", "house-selections", "house-export-selection", "house-plan-import", "house-import", "house-install-selector", "world-map", "world-tiles"];
    public static object Execute(JsonElement request) => Execute(request, null);
    internal static object Execute(JsonElement request, WorldSnapshot? mapCopy)
    {
        string Required(string key) => request.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString()! : throw new BackendException("missing_argument", "缺少参数：" + key);
        var command = Required("command");
        if (command is "house-show" or "house-native")
        {
            var house = HouseStore.Load(Required("package"));
            if (command == "house-show") return Describe(house);
            if (house.Manifest.Houses is { Length: > 0 })
                throw new BackendException("nested_house", "单个原生结构文件不能保存内层房屋，请直接导入房屋包。");
            var output = Required("output"); WorldSnapshot.EnsureNewOutput(output);
            var bytes = NbtData.Write(house.Structure, house.Manifest.Source.Edition, house.Manifest.Source.Edition == Edition.Java ? NbtCompression.GZip : NbtCompression.None);
            using (var stream = new FileStream(output, FileMode.CreateNew)) stream.Write(bytes);
            return new { output = Path.GetFullPath(output), format = house.Manifest.Source.Edition == Edition.Java ? "java-structure-nbt" : "mcstructure",
                warnings = house.ItemData is { Count: > 0 } ? new[] { "原生结构文件不含背包内容表和地图文件，请用房屋包导入以保留物品数据。" } : Array.Empty<string>() };
        }
        if (command is "house-plan-import" or "house-import" or "house-install-selector")
        {
            var house = command == "house-install-selector" ? null : HouseStore.Load(Required("package"));
            var target = Required("target"); var player = Required("player");
            var output = command == "house-plan-import" ? null : Required("output");
            if (output is not null) { Outside(target, output); WorldSnapshot.EnsureNewOutput(output); }
            using var world = WorldSnapshot.Open(target, true, readOnly: output is null, stagingFor: output);
            if (output is null) return HouseInstaller.Plan(world, player, house);
            var plan = HouseInstaller.Install(world, player, house); world.Publish(output);
            var forge = world.Info.DataVersion == HouseInstaller.ForgeDataVersion;
            var coordinates = house?.Manifest.StandingOffset is int depth ? $"~ ~{-depth} ~" : "X Y Z";
            var placement = house is null ? "" : $"/place template housebridge:h{house.Manifest.Id} {coordinates}";
            return new { output = Path.GetFullPath(output), plan, deployment = world.Info.Edition == Edition.Bedrock ? "放置背包中的部署方块，检查范围后确认。"
                : house is null ? "整合包装有 HouseBridge Forge 1.20.1 模组时，用背包中的「房屋选区工具」在游戏内框选房屋并保存；保存退出世界后即可在本程序导出选区。"
                : forge ? $"目标世界已加入原生结构文件。安装 HouseBridge 0.3.1（Forge 1.20.1）后手持「房屋部署」胶囊右键展开。也可用 {placement}。"
                : house.Manifest.StandingOffset.HasValue ? $"目标世界已加入原生结构文件。站在预定地基的西北角，使用 {placement} 部署。此版本需要命令权限。"
                : $"目标世界已加入原生结构文件。将 {placement} 中的 X Y Z 换为房屋底部西北角的坐标。此版本需要命令权限。" };
        }
        if (!Commands.Contains(command)) throw new BackendException("unknown_command", "未知房屋命令。");
        var source = Required("world");
        using var owned = mapCopy == null ? WorldSnapshot.Open(source, true, readOnly: true) : null;
        var snapshot = mapCopy ?? owned!;
        if (command == "world-map") return WorldMap.Build(snapshot, request);
        if (command == "world-tiles") return WorldTiles.Read(snapshot, Required("dimension"), request);
        if (command is "house-selections" or "house-export-selection")
        {
            HousePackage house;
            if (snapshot.Info.Edition == Edition.Java)
            {
                var folder = JavaSelectionFolder(snapshot);
                // A file that fails validation is still listed, with the reason, so a bad save is visible rather than silently missing.
                if (command == "house-selections")
                    return new
                    {
                        selections = (Directory.Exists(folder) ? Directory.GetFiles(folder, "selection_*.nbt") : []).Where(f => Path.GetExtension(f) == ".nbt").Select(f => "housebridge:" + Path.GetFileNameWithoutExtension(f))
                            .Where(id => JavaSelectionId.IsMatch(id)).Order(StringComparer.Ordinal).Select(id =>
                            {
                                var bytes = new FileInfo(Path.Combine(folder, id["housebridge:".Length..] + ".nbt")).Length;
                                try { var (_, dimension, area) = JavaSelection(snapshot, id); return (object)new { id, dimension, origin = area.Min, size = area.Size, bytes }; }
                                catch (Exception ex) when (ex is BackendException or IOException or InvalidDataException or NbtFormatException or OverflowException) { return (object)new { id, error = ex.Message, bytes }; }
                            }).ToArray()
                    };
                var (structure, selected, box) = JavaSelection(snapshot, Required("selection"));
                var modded = ((NbtList)structure["entities"]!).OfType<NbtCompound>().Count(e => NbtData.Text(NbtData.At(e, ["nbt", "id"])) is { } kind && !kind.StartsWith("minecraft:", StringComparison.Ordinal));
                house = new(Manifest(snapshot.Info, selected, box, Required("name"), "visual", true, EntityNotes(0, 0, modded)), structure);
            }
            else
            {
                var records = snapshot.Database.Records().Where(r => Encoding.UTF8.GetString(r.Key).StartsWith("structuretemplate_housebridge:selection_", StringComparison.Ordinal)).ToArray();
                if (command == "house-selections") return new { selections = records.Select(r => new { id = Encoding.UTF8.GetString(r.Key)["structuretemplate_".Length..], bytes = r.Value.Length }).ToArray() };
                var id = Required("selection");
                var found = records.SingleOrDefault(r => Encoding.UTF8.GetString(r.Key) == "structuretemplate_" + id);
                if (found.Value is null) throw new BackendException("selection_not_found", "未找到游戏内保存的房屋选区，请保存退出世界后重试。");
                var structure = NbtData.Read(found.Value, Edition.Bedrock, NbtCompression.None); BedrockStructures.Validate(structure);
                var origin = BlockPos.FromNbt(structure["structure_world_origin"]); var size = BlockPos.FromNbt(structure["size"]);
                var dimensionPart = id.Split('_').ElementAtOrDefault(1);
                var dimension = dimensionPart switch { "0" => "minecraft:overworld", "1" => "minecraft:nether", "2" => "minecraft:the_end", _ => throw new BackendException("invalid_selection", "选区名称缺少有效维度。") };
                house = new HousePackage(Manifest(snapshot.Info, dimension, new(origin, origin + size - new BlockPos(1, 1, 1)), Required("name"), "visual", true), structure);
            }
            house = HouseStore.CaptureItems(snapshot, house);
            var output = Required("output"); Outside(source, output); HouseStore.Save(house, output); return new { output = Path.GetFullPath(output), house = Describe(house) };
        }
        var position = snapshot.ReadPlayer(Required("player"));
        var center = BlockPos.FromNbt(position["Pos"]);
        var dim = request.TryGetProperty("dimension", out var d) ? d.GetString()! : Dimension(snapshot.Info.Edition, position);
        var reader = Reader(snapshot, dim);
        var selection = request.GetProperty("selection");
        var mode = selection.GetProperty("mode").GetString(); BlockBox bounds;
        HouseFinder? building = null;
        if (mode == "building")
        {
            var seed = selection.GetProperty("seed").Deserialize<BlockPos>(Json.Options);
            building = HouseFinder.Find(reader, seed, snapshot.Info.Edition);
            bounds = selection.TryGetProperty("bounds", out var area) ?
                area.Deserialize<BlockBox>(Json.Options) ?? throw new BackendException("invalid_bounds","缺少截面边界。") : building.Bounds;
        }
        else if (mode == "box") bounds = selection.GetProperty("bounds").Deserialize<BlockBox>(Json.Options) ?? throw new BackendException("invalid_bounds", "缺少选区边界。");
        else if (mode == "around-player")
        {
            var radius = selection.GetProperty("radius").GetInt32(); var up = selection.GetProperty("up").GetInt32(); var down = selection.GetProperty("down").GetInt32();
            var limit = BlockBox.Limit(snapshot.Info.Edition);
            if (radius < 0 || radius * 2L + 1 > limit.X || up < 0 || down < 0 || up + (long)down >= limit.Y)
                throw new BackendException("invalid_bounds", $"范围应为非负数，水平半径最多 {(limit.X-1)/2}，上下高度合计最多 {limit.Y-1}。");
            bounds = new(center - new BlockPos(radius, down, radius), center + new BlockPos(radius, up, radius));
        }
        else throw new BackendException("invalid_selection", "选区模式为 building、box 或 around-player。");
        bounds.Validate(snapshot.Info.Edition);
        var edits = selection.TryGetProperty("edits", out var changes) ? changes.Deserialize<HouseEdits>(Json.Options) : null;
        // A box picked on the overview map is not around the player, so report the box's own middle as the view centre.
        if (command == "house-blocks")
        {
            var refine = building != null || edits != null || request.TryGetProperty("refine", out var flag) && flag.GetBoolean();
            return Blocks(snapshot, reader, dim, bounds, mode != "around-player" ? bounds.Min + new BlockPos(bounds.Size.X / 2, bounds.Size.Y / 2, bounds.Size.Z / 2) : center,
                refine, center, snapshot.Respawn(position), building, edits);
        }
        if (command == "house-suggest")
        {
            var options = request.TryGetProperty("heuristic", out var h) ? h.Deserialize<HouseHeuristicOptions>(Json.Options)! : new HouseHeuristicOptions();
            return HouseHeuristic.Suggest(reader, bounds, center, options);
        }
        var air = request.TryGetProperty("includeAir", out var a) ? a.GetBoolean() : true;
        int? offset = null;
        Func<int,bool>? writes = null;
        if ((building != null || edits != null) && !request.TryGetProperty("standingY", out _))
            throw new BackendException("invalid_foundation", "请先确认自动选房的地基高度。");
        if (request.TryGetProperty("standingY", out var floor))
        {
            if (!floor.TryGetInt32(out var feet) || feet < bounds.Min.Y || feet > bounds.Max.Y + 1)
                throw new BackendException("invalid_foundation", "站立高度应在选区底部至顶面之间。");
            offset = feet - bounds.Min.Y;
            var keep = request.TryGetProperty("keepTerrain", out var restore) && restore.GetBoolean();
            var cut = HouseCut.Analyze(reader, bounds, building, edits);
            if (cut.Kept == 0 && (!keep || cut.Removed == 0))
                throw new BackendException("empty_house", "没有可打包的建筑方块。请调整范围，或选择保留全部地形。");
            air = true; // Only explicitly identified rooms contain air records. Omitted positions never write.
            writes = i => cut.Writes(i, keep);
        }
        var nbt = snapshot.Info.Edition == Edition.Bedrock ? BedrockStructures.Capture(reader, bounds, air, writes) :
            JavaStructures.Capture(reader, bounds, air, snapshot.Info.DataVersion ?? throw new BackendException("unknown_version", "世界缺少 DataVersion。"), writes);
        string[] notes = [];
        if (snapshot.Info.Edition == Edition.Java)
        {
            var (entities, missing, skipped, modded) = JavaStructures.CaptureEntities((JavaBlocks)reader, bounds,
                request.TryGetProperty("includeHostile", out var hostile) && hostile.GetBoolean(), building == null && edits == null ? null : writes);
            nbt.Remove("entities"); nbt.Add(entities); notes = EntityNotes(missing, skipped, modded);
        }
        var result = new HousePackage(Manifest(snapshot.Info, dim, bounds, request.TryGetProperty("name", out var n) ? n.GetString()! : "房屋", mode!, air, notes, offset), nbt);
        result = HouseStore.CaptureItems(snapshot, result);
        if (command == "house-preview") return Describe(result);
        if (command != "house-export") throw new BackendException("invalid_command", "此命令不接受离线选区。");
        var destination = Required("output"); Outside(source, destination); HouseStore.Save(result, destination);
        return new { output = Path.GetFullPath(destination), house = Describe(result) };
    }
    // Viewer data: block names plus one little-endian uint16 per cell in BlockBox.Index order; a chunk that was never saved reads as 65535.
    const ushort Unsaved = ushort.MaxValue;
    static object Blocks(WorldSnapshot world, IBlockReader reader, string dimension, BlockBox bounds, BlockPos center, bool refine,
        BlockPos player, object? respawn, HouseFinder? building, HouseEdits? edits)
    {
        var palette = new List<string> { "minecraft:air" }; var lookup = new Dictionary<string, int> { ["minecraft:air"] = 0 };
        var cells = new byte[bounds.Volume * 2]; var entities = new List<object>(); var unsaved = new HashSet<(int, int)>();
        for (var i = 0; i < bounds.Volume; i++)
        {
            var p = bounds.Position(i); int id;
            if (unsaved.Contains((p.X >> 4, p.Z >> 4))) id = Unsaved;
            else
            {
                BlockCell cell;
                try { cell = reader.Get(p); }
                catch (BackendException ex) when (ex.Code == "missing_chunk") { unsaved.Add((p.X >> 4, p.Z >> 4)); BinaryPrimitives.WriteUInt16LittleEndian(cells.AsSpan(i * 2), Unsaved); continue; }
                var name = cell.IsAir ? "minecraft:air" : cell.Name;
                if (!lookup.TryGetValue(name, out id))
                {
                    if (palette.Count == Unsaved) throw new BackendException("too_many_blocks", "选区内方块种类过多。");
                    id = palette.Count; palette.Add(name); lookup.Add(name, id);
                }
                if (cell.Entity is { } entity)
                {
                    var r = p - bounds.Min;
                    entities.Add(new { x = r.X, y = r.Y, z = r.Z, id = NbtData.Text(entity["id"]) ?? "", items = (entity["Items"] as NbtList)?.Count ?? 0 });
                }
            }
            BinaryPrimitives.WriteUInt16LittleEndian(cells.AsSpan(i * 2), (ushort)id);
        }
        var biomes = (reader as JavaBlocks)?.Biomes(bounds);
        if (refine && unsaved.Count > 0) throw new BackendException("missing_chunk", "选区包含未保存区块，请缩小范围后再打包。");
        var cut = refine ? HouseCut.Analyze(reader, bounds, building, edits) : null;
        return new { world = world.Info, dimension, origin = bounds.Min, size = bounds.Size, center, palette, cells = Convert.ToBase64String(cells),
            limit = BlockBox.Limit(world.Info.Edition), maxVolume = BlockBox.JavaVolume, notice = building?.Notice,
            blockEntities = entities, unsavedChunks = unsaved.Count, biomes, cut, player, respawn };
    }
    public static IBlockReader Reader(WorldSnapshot world, string dimension) => world.Info.Edition == Edition.Java ? new JavaBlocks(world, dimension) : new BedrockBlocks(world, dimension switch
    {
        "minecraft:overworld" => 0, "minecraft:nether" or "minecraft:the_nether" => 1, "minecraft:the_end" => 2,
        _ => throw new BackendException("unsupported_dimension", "基岩版当前支持主世界、下界和末地。")
    });
    public static string Dimension(Edition edition, NbtCompound player) => edition == Edition.Java
        ? NbtData.Text(player["Dimension"]) ?? throw new BackendException("missing_dimension", "玩家数据缺少维度，请明确指定 dimension。")
        : NbtData.Number(player["DimensionId"]) switch { 0 => "minecraft:overworld", 1 => "minecraft:nether", 2 => "minecraft:the_end", _ => throw new BackendException("missing_dimension", "玩家数据缺少有效维度，请明确指定 dimension。") };
    // HouseBridge Forge 1.20.1 saves a vanilla template plus HouseBridge:{Dimension, Origin:[I;x,y,z] (min corner), Player, SavedAt}; backup_* files are its private undo copies.
    static readonly Regex JavaSelectionId = new(@"^housebridge:selection_[a-z0-9_.-]+\z", RegexOptions.CultureInvariant);
    static string JavaSelectionFolder(WorldSnapshot world) => Path.Combine(world.Root, "generated", "housebridge", "structures");
    static (NbtCompound Structure, string Dimension, BlockBox Bounds) JavaSelection(WorldSnapshot world, string id)
    {
        if (!JavaSelectionId.IsMatch(id)) throw new BackendException("invalid_selection", "选区名称无效，应为 housebridge:selection_ 开头的游戏内选区。");
        var path = Path.Combine(JavaSelectionFolder(world), id["housebridge:".Length..] + ".nbt");
        if (!File.Exists(path)) throw new BackendException("selection_not_found", "未找到游戏内保存的房屋选区，请保存退出世界后重试。");
        var structure = NbtData.Read(File.ReadAllBytes(path), Edition.Java);
        if (structure["HouseBridge"] is not NbtCompound tag || tag["Origin"] is not NbtIntArray { Value.Length: 3 } origin || NbtData.Text(tag["Dimension"]) is not { Length: > 0 } dimension)
            throw new BackendException("invalid_selection", "选区文件缺少 HouseBridge 维度或原点信息，不是 HouseBridge 模组保存的选区。");
        if (NbtData.Number(structure["DataVersion"]) != world.Info.DataVersion) throw new BackendException("version_mismatch", "选区文件的 DataVersion 与存档不一致，请在当前版本的游戏中重新保存选区。");
        structure.Remove("HouseBridge");
        var min = new BlockPos(origin.Value[0], origin.Value[1], origin.Value[2]); var bounds = new BlockBox(min, min + BlockPos.FromNbt(structure["size"]) - new BlockPos(1, 1, 1));
        bounds.Validate(); JavaStructures.Validate(structure); return (structure, dimension, bounds);
    }
    private static HouseManifest Manifest(WorldInfo source, string dimension, BlockBox bounds, string name, string mode, bool air, string[]? notes = null, int? offset = null) => new(1, Guid.NewGuid().ToString("N"), name, source, dimension, bounds, mode, air, DateTimeOffset.UtcNow,
        [source.Edition == Edition.Java ? "复制选区内已保存的实体（生物、画、盔甲架、物品展示框、矿车、掉落物等）及其携带的物品；部署时实体换用新的 UUID，拴绳等指向别处的关联可能断开。不复制原区块的计划刻；原存档保持不变。" : "不复制生物、画、盔甲架、掉落物和原区块的计划刻；原存档保持不变。",
            "目标需要相同版本及相同模组/附加包。未知方块实体字段原样保留，外部机器网络等世界级引用需另行检查。",
            offset is null ? "选区包含的空气会清空对应位置（includeAir=false 时跳过空气）。门、床及设备的另一部分应完整纳入选区。" :
                $"地基在底部上方 {offset} 格，仅清空识别出的室内空间。请检查地形筛选、房屋边界和地下室。", .. notes ?? []], StandingOffset:offset);
    private static string[] EntityNotes(int missing, int skipped, int modded) =>
    [
        .. missing > 0 ? new[] { $"选区内有 {missing} 个区块没有实体存档（游戏会删除没有实体的区块记录，也可能是这里的实体尚未保存），这些区块不带出实体。" } : [],
        .. skipped > 0 ? new[] { $"已跳过 {skipped} 个未命名的原版敌对生物；需要一起搬走时请选择保留敌对生物（includeHostile）后重新导出。" } : [],
        .. modded > 0 ? new[] { $"保留了 {modded} 个模组实体：离线无法判断模组实体是否敌对，目标需要安装相同模组。" } : []
    ];
    public static object Describe(HousePackage house)
    {
        var bedrock = house.Manifest.Source.Edition == Edition.Bedrock;
        var palette = (NbtList)(bedrock ? NbtData.At(house.Structure, ["structure", "palette", "default", "block_palette"])! : house.Structure["palette"]!);
        var counts = new Dictionary<string, int>();
        void Count(int i)
        {
            if (i < 0) return; var p = (NbtCompound)palette[i]; var name = NbtData.Text(p[bedrock ? "name" : "Name"])!; counts[name] = counts.GetValueOrDefault(name) + 1;
        }
        if (bedrock) foreach (var layer in (NbtList)NbtData.At(house.Structure, ["structure", "block_indices"])!) foreach (var index in BedrockStructures.LayerIndices(layer)) Count(index);
        else foreach (var b in ((NbtList)house.Structure["blocks"]!).OfType<NbtCompound>()) Count((int)NbtData.Number(b["state"])!);
        var blockEntities = bedrock ? ((NbtCompound)NbtData.At(house.Structure, ["structure", "palette", "default", "block_position_data"])!).Count : ((NbtList)house.Structure["blocks"]!).OfType<NbtCompound>().Count(b => b["nbt"] is not null);
        // Riders count through their mount's Passengers; vanilla's separate empty-nbt rider records have no id and are skipped.
        var entityCounts = new Dictionary<string, int>();
        void CountEntity(NbtCompound nbt)
        {
            if (NbtData.Text(nbt["id"]) is { } id) entityCounts[id] = entityCounts.GetValueOrDefault(id) + 1;
            foreach (var rider in (nbt["Passengers"] as NbtList)?.OfType<NbtCompound>() ?? []) CountEntity(rider);
        }
        if (!bedrock) foreach (var e in ((NbtList)house.Structure["entities"]!).OfType<NbtCompound>()) if (e["nbt"] is NbtCompound nbt) CountEntity(nbt);
        return new { house.Manifest, size = house.Manifest.Bounds.Size, volume = house.Manifest.Bounds.Volume, blockEntities, blockCounts = counts.OrderByDescending(p => p.Value).ToDictionary(p => p.Key, p => p.Value),
            entities = entityCounts.Values.Sum(), entityCounts = entityCounts.OrderByDescending(p => p.Value).ToDictionary(p => p.Key, p => p.Value), dependencies = counts.Keys.Concat(entityCounts.Keys).Select(n => n.Split(':')[0]).Where(n => n != "minecraft").Distinct().ToArray() };
    }
    internal static void Outside(string source, string output)
    {
        if (WorldSnapshot.Overlaps(source, output)) throw new BackendException("invalid_output", "输出必须位于原存档之外。");
    }
}
