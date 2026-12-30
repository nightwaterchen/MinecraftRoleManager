namespace PlayerData.Core;

public record HouseHeuristicOptions(double MinimumTileScore = 8, int MinimumBlocks = 4, int EmptyShells = 2, int Padding = 1, Dictionary<string, double>? Weights = null);

public static class HouseHeuristic
{
    private static readonly BlockPos[] Neighbours = [new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1)];
    private sealed class Tile { public double Score; public List<BlockPos> Blocks = []; }
    public static object Suggest(IBlockReader reader, BlockBox maximum, BlockPos player, HouseHeuristicOptions options)
    {
        maximum.Validate();
        if (!double.IsFinite(options.MinimumTileScore) || options.MinimumTileScore <= 0 || options.MinimumBlocks < 1 || options.MinimumBlocks > 64 || options.EmptyShells < 1 || options.EmptyShells > 4 || options.Padding < 0 || options.Padding > 4 || options.Weights?.Values.Any(w => !double.IsFinite(w) || w < 0 || w > 100) == true)
            throw new BackendException("invalid_heuristic", "房屋建议参数超出范围。");
        var tiles = new Dictionary<BlockPos, Tile>();
        for (var i = 0; i < maximum.Volume; i++)
        {
            var p = maximum.Position(i); var block = reader.Get(p); var weight = Weight(block, options);
            if (weight <= 0) continue;
            var key = new BlockPos(p.X >> 2, p.Y >> 2, p.Z >> 2);
            if (!tiles.TryGetValue(key, out var tile)) { tile = new(); tiles.Add(key, tile); }
            tile.Score += weight; tile.Blocks.Add(p);
        }
        var candidates = tiles.Where(t => t.Value.Score >= options.MinimumTileScore && t.Value.Blocks.Count >= options.MinimumBlocks).ToDictionary();
        if (candidates.Count == 0) return new { found = false, reason = "没有足够建筑证据，请调低阈值、设置材质权重或手动指定范围。", ownershipVerified = false };
        double Distance(BlockPos t) => Math.Sqrt(Math.Pow(t.X * 4 + 2 - player.X, 2) + Math.Pow(t.Y * 4 + 2 - player.Y, 2) + Math.Pow(t.Z * 4 + 2 - player.Z, 2));
        var seed = candidates.OrderBy(t => Distance(t.Key) / Math.Sqrt(t.Value.Score)).First().Key;
        var selected = new HashSet<BlockPos> { seed }; var visited = new HashSet<BlockPos> { seed }; var frontier = new HashSet<BlockPos> { seed }; var quiet = 0; var rounds = new List<object>();
        while (frontier.Count > 0 && quiet < options.EmptyShells)
        {
            var next = new HashSet<BlockPos>(); var found = 0;
            foreach (var tile in frontier)
            foreach (var step in Neighbours)
            {
                var n = tile + step;
                if (n.X < (maximum.Min.X >> 2) || n.X > (maximum.Max.X >> 2) || n.Y < (maximum.Min.Y >> 2) || n.Y > (maximum.Max.Y >> 2) || n.Z < (maximum.Min.Z >> 2) || n.Z > (maximum.Max.Z >> 2) || !visited.Add(n)) continue;
                next.Add(n);
                if (candidates.ContainsKey(n)) { selected.Add(n); found++; }
            }
            rounds.Add(new { round = rounds.Count + 1, scannedTiles = next.Count, candidateTiles = found });
            quiet = found == 0 ? quiet + 1 : 0;
            // Continue through supported tiles; empty tiles only bridge a bounded gap.
            frontier = found > 0 ? next.Where(candidates.ContainsKey).ToHashSet() : next;
        }
        var points = selected.SelectMany(t => candidates[t].Blocks).ToArray(); var pad = options.Padding;
        var box = new BlockBox(new(Math.Max(maximum.Min.X, points.Min(p => p.X) - pad), Math.Max(maximum.Min.Y, points.Min(p => p.Y) - pad), Math.Max(maximum.Min.Z, points.Min(p => p.Z) - pad)),
            new(Math.Min(maximum.Max.X, points.Max(p => p.X) + pad), Math.Min(maximum.Max.Y, points.Max(p => p.Y) + pad), Math.Min(maximum.Max.Z, points.Max(p => p.Z) + pad)));
        return new { found = true, bounds = box, ownershipVerified = false, selectedTiles = selected.Count, excludedCandidateTiles = candidates.Count - selected.Count, rounds, weights = options,
            warnings = new[] { "实验性建筑范围建议，不代表玩家放置记录；村庄、土屋、地下室和大型路网可能误判。", "仅建议包围盒，盒内零散方块仍会复制；确认或调整 bounds 后使用 house-export。" } };
    }
    private static double Weight(BlockCell block, HouseHeuristicOptions options)
    {
        if (block.IsAir) return 0;
        if (options.Weights?.TryGetValue(block.Name, out var weight) == true) return weight;
        if (block.Entity is not null) return 6;
        var name = block.Name.Split(':').Last();
        if (name.Contains("torch") || name.Contains("rail") || name.Contains("flower") || name.Contains("sapling")) return 0.1;
        if (name.Contains("planks") || name.Contains("bricks") || name.Contains("glass") || name.Contains("stairs") || name.Contains("door") || name.Contains("slab") || name.Contains("bed")) return 2;
        if (name is "cobblestone" or "polished_andesite" or "polished_diorite") return 1;
        return 0;
    }
}
