using fNbt;

namespace PlayerData.Core;

public static class BedrockStructures
{
    public static NbtCompound Capture(IBlockReader reader, BlockBox box, bool air, Func<int, bool>? writes = null)
    {
        box.Validate(Edition.Bedrock);
        var palette = new NbtList("block_palette", NbtTagType.Compound); var lookup = new Dictionary<string, int>();
        var layers = new[] { new NbtList((string?)null, NbtTagType.Int), new NbtList((string?)null, NbtTagType.Int) };
        var data = new NbtCompound("block_position_data");
        int Register(NbtCompound state)
        {
            var copy = (NbtCompound)state.Clone(); copy.Name = null; var key = copy.ToSnbt();
            if (lookup.TryGetValue(key, out var found)) return found;
            var id = palette.Count; palette.Add(copy); lookup.Add(key, id); return id;
        }
        for (var i = 0; i < box.Volume; i++)
        {
            if (writes is not null && !writes(i))
            {
                layers[0].Add(new NbtInt(-1)); layers[1].Add(new NbtInt(-1));
                continue;
            }
            var cell = reader.Get(box.Position(i));
            layers[0].Add(new NbtInt(!air && cell.IsAir ? -1 : Register(cell.State)));
            layers[1].Add(new NbtInt(cell.Extra is null ? -1 : Register(cell.Extra)));
            if (cell.Entity is not null)
            {
                var copy = (NbtCompound)cell.Entity.Clone(); copy.Name = "block_entity_data";
                if (NbtData.Number(copy["pairx"]) is long px && NbtData.Number(copy["pairz"]) is long pz)
                {
                    var pair = new BlockPos((int)px, box.Position(i).Y, (int)pz);
                    if (!box.Contains(pair) || writes is not null && !writes(box.Index(pair)))
                        throw new BackendException("split_container", "选区切断了双箱，请包含另一半箱子。");
                }
                data.Add(new NbtCompound(i.ToString(System.Globalization.CultureInfo.InvariantCulture)) { copy });
            }
        }
        return new NbtCompound("")
        {
            new NbtInt("format_version", 1), box.Size.ToNbt("size"), box.Min.ToNbt("structure_world_origin"),
            new NbtCompound("structure") { new NbtList("block_indices", layers), new NbtList("entities", NbtTagType.Compound),
                new NbtCompound("palette") { new NbtCompound("default") { palette, data } } }
        };
    }
    public static void Validate(NbtCompound root)
    {
        var size = BlockPos.FromNbt(root["size"]); var box = new BlockBox(new(), size - new BlockPos(1, 1, 1)); box.Validate(Edition.Bedrock);
        var palette = NbtData.At(root, ["structure", "palette", "default", "block_palette"]) as NbtList;
        var indices = NbtData.At(root, ["structure", "block_indices"]) as NbtList;
        var version = NbtData.Number(root["format_version"]);
        if (version is not (1 or 2) || palette is null || palette.ListType != NbtTagType.Compound || indices is not { Count: 2 }) throw Invalid();
        foreach (var layer in indices)
        {
            var values = LayerIndices(layer);
            if (version == 1 && layer is not NbtList || version == 2 && layer is not NbtIntArray || values.Length != box.Volume || values.Any(i => i < -1 || i >= palette.Count)) throw Invalid();
        }
        var data = NbtData.At(root, ["structure", "palette", "default", "block_position_data"]) as NbtCompound ?? throw Invalid();
        foreach (var child in data) if (!int.TryParse(child.Name, out var i) || i < 0 || i >= box.Volume || child is not NbtCompound) throw Invalid();
        if (root["structure"] is not NbtCompound || NbtData.At(root, ["structure", "entities"]) is not NbtList { Count: 0 })
            throw new BackendException("entities_not_supported", "本版房屋包只复制方块和方块实体，不包含生物、画、盔甲架等实体。");
    }
    public static int[] LayerIndices(NbtTag tag) => tag switch
    {
        NbtIntArray a => a.Value,
        NbtList { ListType: NbtTagType.Int } list => list.Select(t => ((NbtInt)t).Value).ToArray(),
        _ => throw Invalid()
    };
    private static BackendException Invalid() => new("invalid_structure", "基岩结构文件的尺寸、索引或调色板无效。");
}

public static class JavaStructures
{
    public static NbtCompound Capture(IBlockReader reader, BlockBox box, bool air, int dataVersion, Func<int, bool>? writes = null)
    {
        box.Validate(); var palette = new NbtList("palette", NbtTagType.Compound); var blocks = new NbtList("blocks", NbtTagType.Compound); var lookup = new Dictionary<string, int>();
        NbtCompound? previous = null;
        int id = 0;
        for (var i = 0; i < box.Volume; i++)
        {
            if (writes is not null && !writes(i)) continue;
            var p = box.Position(i); var cell = reader.Get(p); if (!air && cell.IsAir) continue;
            // Java sections share palette objects. Reuse the id for a run of
            // identical cells, especially the air occupying a large room.
            if (!ReferenceEquals(previous, cell.State))
            {
                previous = cell.State;
                var key = previous.ToSnbt();
                if (!lookup.TryGetValue(key, out id))
                {
                    id = palette.Count;
                    var copy = (NbtCompound)previous.Clone(); copy.Name = null;
                    palette.Add(copy); lookup.Add(key, id);
                }
            }
            var block = new NbtCompound((string?)null) { new NbtInt("state", id), (p - box.Min).ToNbt("pos") };
            if (cell.Entity is not null)
            {
                var nbt = (NbtCompound)cell.Entity.Clone(); nbt.Name = "nbt";
                foreach (var axis in new[] { "x", "y", "z" }) nbt.Remove(axis);
                block.Add(nbt);
            }
            blocks.Add(block);
        }
        return new NbtCompound("") { new NbtInt("DataVersion", dataVersion), box.Size.ToNbt("size"), palette, blocks, new NbtList("entities", NbtTagType.Compound) };
    }
    // Vanilla monsters for 1.20–1.21 (bosses and unused illusioner/giant included); neutral piglins and zombified piglins are kept, as are all mod entities.
    public static readonly HashSet<string> Hostile = new[] { "zombie", "husk", "drowned", "zombie_villager", "skeleton", "stray", "wither_skeleton", "creeper", "spider", "cave_spider", "enderman", "endermite", "silverfish", "witch",
        "slime", "magma_cube", "blaze", "ghast", "phantom", "guardian", "elder_guardian", "shulker", "vex", "vindicator", "evoker", "pillager", "ravager", "illusioner", "hoglin", "zoglin", "piglin_brute", "warden", "breeze", "bogged",
        "creaking", "giant", "wither", "ender_dragon" }.Select(n => "minecraft:" + n).ToHashSet();
    // Saved entities whose Pos lies in the box, in vanilla template form: pos relative to the box minimum, blockPos the block it falls in
    // (a painting's hanging block, as vanilla records it), nbt as stored. Riders travel inside their mount's Passengers.
    public static (NbtList Entities, int MissingChunks, int SkippedHostile, int Modded) CaptureEntities(JavaBlocks reader, BlockBox box, bool hostile, Func<int,bool>? writes = null)
    {
        var list = new NbtList("entities", NbtTagType.Compound); int missing = 0, skipped = 0, modded = 0; var size = box.Size;
        for (var cx = box.Min.X >> 4; cx <= box.Max.X >> 4; cx++) for (var cz = box.Min.Z >> 4; cz <= box.Max.Z >> 4; cz++)
        {
            if (reader.Entities(cx, cz) is not { } entities) { missing++; continue; }
            foreach (var entity in entities)
            {
                if (entity["Pos"] is not NbtList { Count: 3 } pos || pos.Any(t => t is not NbtDouble d || !double.IsFinite(d.Value))) throw new BackendException("invalid_entity", "Java 实体缺少有效坐标。");
                var at = pos.Select(t => ((NbtDouble)t).Value).ToArray(); var relative = new[] { at[0] - box.Min.X, at[1] - box.Min.Y, at[2] - box.Min.Z };
                if (relative[0] < 0 || relative[0] >= size.X || relative[1] < 0 || relative[1] >= size.Y || relative[2] < 0 || relative[2] >= size.Z) continue;
                if (writes != null)
                {
                    var feet = new BlockPos((int)Math.Floor(at[0]), (int)Math.Floor(at[1]), (int)Math.Floor(at[2]));
                    var floor = feet - new BlockPos(0,1,0);
                    if (!writes(box.Index(feet)) && !(box.Contains(floor) && writes(box.Index(floor)))) continue;
                }
                var id = NbtData.Text(entity["id"]) ?? "";
                if (!hostile && Hostile.Contains(id) && entity["CustomName"] is null) { skipped++; continue; }
                if (!id.StartsWith("minecraft:", StringComparison.Ordinal)) modded++;
                var block = id == "minecraft:painting" && NbtData.Number(entity["TileX"]) is long tx && NbtData.Number(entity["TileY"]) is long ty && NbtData.Number(entity["TileZ"]) is long tz
                    ? new BlockPos((int)tx, (int)ty, (int)tz) - box.Min : new BlockPos((int)Math.Floor(relative[0]), (int)Math.Floor(relative[1]), (int)Math.Floor(relative[2]));
                var nbt = (NbtCompound)entity.Clone(); nbt.Name = "nbt";
                list.Add(new NbtCompound((string?)null) { new NbtList("pos", relative.Select(v => (NbtTag)new NbtDouble(v))), block.ToNbt("blockPos"), nbt });
            }
        }
        return (list, missing, skipped, modded);
    }
    public static void Validate(NbtCompound root)
    {
        var size = BlockPos.FromNbt(root["size"]); var box = new BlockBox(new(), size - new BlockPos(1, 1, 1)); box.Validate();
        if (root["palette"] is not NbtList palette || root["blocks"] is not NbtList blocks || blocks.Count > box.Volume || root["entities"] is not NbtList entities) throw Invalid();
        // Vanilla also lists each rider on its own with empty nbt, so nbt may lack an id.
        if (entities.Any(e => e is not NbtCompound c || c["pos"] is not NbtList { Count: 3 } p || p.Any(t => t is not NbtDouble) || c["blockPos"] is not NbtList { Count: 3 } b || b.Any(t => t is not NbtInt) || c["nbt"] is not NbtCompound)) throw Invalid();
        var seen = new System.Collections.BitArray(box.Volume);
        foreach (var block in blocks.OfType<NbtCompound>())
        {
            var p = BlockPos.FromNbt(block["pos"]); var state = NbtData.Number(block["state"]);
            if (!box.Contains(p) || state is null || state < 0 || state >= palette.Count) throw Invalid();
            var index = box.Index(p);
            if (seen[index]) throw Invalid();
            seen[index] = true;
        }
    }
    private static BackendException Invalid() => new("invalid_structure", "Java 结构文件无效。");
}
