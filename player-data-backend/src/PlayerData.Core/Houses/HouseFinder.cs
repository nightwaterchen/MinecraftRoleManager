namespace PlayerData.Core;

// Follow the actual structure beyond the visible tiles. Natural material never starts
// a flood into a mountain. The same seed is evaluated again against the source on export.
internal sealed record HouseFinder(BlockBox Bounds, HashSet<BlockPos> Structure, string? Notice)
{
    private static readonly BlockPos Up = new(0, 1, 0);
    private static readonly BlockPos[] Sides = [new(1,0,0), new(-1,0,0), new(0,0,1), new(0,0,-1)];
    private static readonly BlockPos[] Steps = [.. Sides, Up, new(0,-1,0)];
    private const byte Stop = 0, Built = 1, Edge = 2, Roof = 3, Timber = 4, Ground = 5, Foliage = 6, Masonry = 7, Empty = 8;

    public static HouseFinder Find(IBlockReader reader, BlockPos seed, Edition edition)
    {
        new BlockBox(seed, seed).Validate();
        var initial = reader.Get(seed);
        if (initial.IsAir) throw new BackendException("not_building", "请点击屋顶、墙体或地板上的实体方块。");
        var classes = new Dictionary<string, byte>();
        var kinds = new Dictionary<BlockPos, byte>();
        var missing = new HashSet<(int,int)>();
        byte Read(BlockPos p)
        {
            if (kinds.TryGetValue(p, out var value)) return value;
            if (p.Y is < -2048 or > 2047 || Math.Abs(p.X) > 30000000 || Math.Abs(p.Z) > 30000000) return Stop;
            var chunk = (p.X >> 4, p.Z >> 4);
            if (missing.Contains(chunk)) return Stop;
            BlockCell cell;
            try { cell = reader.Get(p); }
            catch (BackendException e) when (e.Code == "missing_chunk") { missing.Add(chunk); return Stop; }
            if (cell.Entity is not null) value = Built;
            else if (cell.IsAir) value = Empty;
            else if (!classes.TryGetValue(cell.Name, out value))
            {
                var name = cell.Name[(cell.Name.IndexOf(':') + 1)..];
                value = HouseCut.Material(cell.Name) switch
                {
                    HouseCut.Log => Timber,
                    HouseCut.Leaves => Foliage,
                    HouseCut.Door => Built,
                    HouseCut.Keep when name.EndsWith("_fence") || name.EndsWith("_wall") || name.EndsWith("rail") ||
                        name is "redstone_wire" or "chain" or "iron_bars" => Edge,
                    HouseCut.Keep when name.EndsWith("_stairs") || name.EndsWith("_slab") || name.Contains("roof") => Roof,
                    HouseCut.Keep => Built,
                    HouseCut.Stone => Masonry,
                    HouseCut.Omit when name == "mud" => Masonry,
                    HouseCut.Omit => Ground,
                    _ => Stop
                };
                classes.Add(cell.Name, value);
            }
            kinds[p] = value;
            return value;
        }
        static bool Support(byte k) => k is Built or Roof or Timber;
        bool IsTrunk(BlockPos p)
        {
            var top = p;
            while (Read(top + Up) == Timber) top += Up;
            // A vertical trunk ending in foliage is usually a tree. Keep timber in a framed wall.
            if (Sides.Count(d => Support(Read(p+d))) >= 2) return false;
            return Steps.Any(d => Read(top+d) == Foliage);
        }
        // A one-block pavement extending away from a wall on natural ground is not a wall.
        bool Road(BlockPos p, BlockPos step)
        {
            if (step.Y != 0 || Read(p-Up) is not (Ground or Masonry) || Read(p+Up) != Empty || !Support(Read(p+step))) return false;
            var side = new BlockPos(step.Z, 0, step.X);
            return !Support(Read(p+side)) && !Support(Read(p-side)) &&
                !Support(Read(p+step+side)) && !Support(Read(p+step-side));
        }

        // A plain stone cellar can have just a door and a chest as construction
        // evidence. Cast six rays through its air, then verify that the candidate
        // has continuous planar faces and at least one constructed block. Never
        // follow the stone outwards, even if a whole mountain meets the wall.
        List<BlockPos>? StoneRoom(BlockPos p)
        {
            var limit = BlockBox.Limit(edition);
            var probes = Steps.Select(step => p+step).Where(q => Read(q)==Empty).ToList();
            int direct = probes.Count;
            var checkedRooms = new HashSet<BlockBox>();
            for (var i=0; i<probes.Count; i++)
            {
                var inside = probes[i];
                BlockPos Ray(BlockPos step, int span)
                {
                    var q = inside+step;
                    for (var n=1; n<span && Read(q)==Empty; n++) q+=step;
                    return q;
                }
                var lo = new BlockPos(Ray(Sides[1],limit.X).X, Ray(Steps[5],limit.Y).Y, Ray(Sides[3],limit.Z).Z);
                var hi = new BlockPos(Ray(Sides[0],limit.X).X, Ray(Up,limit.Y).Y, Ray(Sides[2],limit.Z).Z);
                var box = new BlockBox(lo,hi);
                var size = box.Size;
                if (size.X>limit.X || size.Y>limit.Y || size.Z>limit.Z ||
                    (long)size.X*size.Y*size.Z > BlockBox.JavaVolume) continue;
                // A chest or a table can stop a ray before it reaches the wall.
                // Retry one cell to the side through open space, never through a wall.
                if (i < direct)
                    foreach (var d in Steps)
                        if (Read(inside+d)==Empty && !probes.Contains(inside+d)) probes.Add(inside+d);
                if (size.Y<4 || !box.Contains(p) || !checkedRooms.Add(box)) continue;
                var skin = new List<BlockPos>();
                bool valid = true, evidence = false;
                for (var x=lo.X; valid && x<=hi.X; x++)
                for (var y=lo.Y; valid && y<=hi.Y; y++)
                {
                    int sides = (x==lo.X || x==hi.X ? 1:0) + (y==lo.Y || y==hi.Y ? 1:0);
                    for (var z=lo.Z; z<=hi.Z; z+=sides==0 ? hi.Z-lo.Z : 1)
                    {
                        var q = new BlockPos(x,y,z);
                        var material = Read(q);
                        if (material is not (Masonry or Built or Timber or Roof or Edge))
                        {
                            if (sides+(z==lo.Z || z==hi.Z ? 1:0) == 1) { valid=false; break; }
                            continue; // outside corner, not a hole through the wall
                        }
                        if (material is Built or Roof) evidence=true;
                        skin.Add(q);
                    }
                }
                if (!valid) continue;
                // In an unlined room the only evidence may be furniture inside.
                if (!evidence)
                {
                    for (var x=lo.X+1; !evidence && x<hi.X; x++)
                    for (var y=lo.Y+1; !evidence && y<hi.Y; y++)
                    for (var z=lo.Z+1; !evidence && z<hi.Z; z++)
                        evidence = Read(new(x,y,z)) is Built or Roof;
                }
                if (evidence) return skin;
            }
            return null;
        }

        var start = seed;
        var room = Read(seed)==Masonry || initial.Entity != null || HouseCut.Material(initial.Name)==HouseCut.Door
            ? StoneRoom(seed) : null;
        if (room==null && (!Support(Read(seed)) || Read(seed) == Timber && IsTrunk(seed)))
        {
            // A stone infill, lantern or fence can be the only visible part under the pointer.
            BlockPos? near = null;
            for (var d = 1; d <= 3 && near == null; d++)
                foreach (var step in Steps)
                {
                    var candidate = seed + new BlockPos(step.X*d,step.Y*d,step.Z*d);
                    if (Read(candidate) is Built or Roof) { near = candidate; break; }
                }
            if (!near.HasValue)
                return new(new(seed,seed), [seed], "这里没有连续的建筑结构。已保留点击的方块，可拖动六面补选。");
            start = near.Value;
        }
        var kept = new HashSet<BlockPos> { start };
        var queue = new Queue<BlockPos>();
        if (Support(Read(start))) queue.Enqueue(start);
        var min = start; var max = start;
        void Include(BlockPos p, bool expand)
        {
            if (!kept.Add(p)) return;
            if (p.X < min.X || p.Y < min.Y || p.Z < min.Z || p.X > max.X || p.Y > max.Y || p.Z > max.Z)
            {
                min = new(Math.Min(min.X,p.X), Math.Min(min.Y,p.Y), Math.Min(min.Z,p.Z));
                max = new(Math.Max(max.X,p.X), Math.Max(max.Y,p.Y), Math.Max(max.Z,p.Z));
                new BlockBox(min,max).Validate(edition);
            }
            if (expand) queue.Enqueue(p);
        }
        if (Read(seed) == Edge) Include(seed,false);
        if (room != null)
            foreach (var q in room) Include(q, Support(Read(q)));
        while (queue.TryDequeue(out var p))
        {
            foreach (var step in Steps)
            {
                var q = p + step;
                var kind = Read(q);
                if (kind == Edge)
                {
                    // Short trim, connected railings and vertical chains are part of the
                    // facade. Never traverse a fence or railway to the next building.
                    var trim = q;
                    for (var i=0; i < (step.Y == 0 ? 3 : 12) && Read(trim) == Edge; i++, trim += step) Include(trim,false);
                }
                else if (Support(kind) && !kept.Contains(q) && (kind != Timber || !IsTrunk(q)) && !Road(q,step)) Include(q,true);
                else if (kind == Masonry)
                {
                    // Builders mix stone and basalt into dressed walls and roofs. Only
                    // cross a short run bracketed on this axis by two structural blocks.
                    var end = q+step;
                    if (Read(end) == Masonry) end += step;
                    if (Support(Read(end)) && Read(end) != Timber)
                    {
                        Include(q,false);
                        if (q+step != end) Include(q+step,false);
                        Include(end,true);
                    }
                }
                // Stair and slab roofs often meet only along an edge.
                if (step.Y == 0 && Read(p) == Roof)
                {
                    if (Read(q+Up) == Roof) Include(q+Up,true);
                    if (Read(q-Up) == Roof) Include(q-Up,true);
                }
            }
        }
        bool AtMissingChunk(BlockPos p) => Sides.Any(d=>missing.Contains(((p.X+d.X)>>4,(p.Z+d.Z)>>4)));
        var notice = missing.Count != 0 && kept.Any(AtMissingChunk) ? "附近有未保存的区块，无法确认边界外是否还有建筑。" :
            kept.Count < 4 ? "只找到少量相连方块，可拖动截面边缘扩大范围。" : null;
        return new(new(min,max), kept, notice);
    }
}

// Indices use the current BlockBox.Index order. The editor keeps world positions
// between resizes, so a change of origin can never move an edit to another cell.
internal sealed record HouseEdits(int[]? Add, int[]? Remove);
