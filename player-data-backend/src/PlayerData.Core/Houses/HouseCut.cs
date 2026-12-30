namespace PlayerData.Core;

// One byte per BlockBox.Index. Only Keep and Room are written to a new structure.
// The distinction between open air and an omitted solid survives even in a buried house.
internal sealed record HouseCut(byte[] Mask, int Removed, int Kept, int Rooms, int StandingY)
{
    internal const byte Outside = 0, Keep = 1, Omit = 2, Room = 3;
    internal const byte Air = 4, Stone = 5, Log = 6, Leaves = 7, Water = 8, Door = 9;
    internal bool Writes(int index, bool keepTerrain) => Mask[index] is Keep or Room || keepTerrain && Mask[index] == Omit;

    internal static byte Material(string id)
    {
        var name = id[(id.IndexOf(':') + 1)..];
        if (name.EndsWith("_ore", StringComparison.Ordinal) || name.StartsWith("ore_", StringComparison.Ordinal)) return Omit;
        if (name.EndsWith("_leaves", StringComparison.Ordinal) || name is "leaves" or "leaves2") return Leaves;
        if ((name.EndsWith("_log", StringComparison.Ordinal) || name is "log" or "log2") &&
            !name.StartsWith("stripped_", StringComparison.Ordinal)) return Log;
        if (name.EndsWith("_door", StringComparison.Ordinal)) return Door;
        if (name.EndsWith("_grass") || name.EndsWith("_sapling") || name.EndsWith("_flower") || name.EndsWith("_petal_block") ||
            name.EndsWith("_dirt") || name.EndsWith("_sand") || name.EndsWith("_bush") || name.EndsWith("_mushroom") ||
            name.EndsWith("_ore_block") || name.EndsWith("_vine") || name.EndsWith("_vines")) return Omit;
        return name switch
        {
            "stone" or "deepslate" or "diorite" or "granite" or "andesite" or "tuff" or "calcite" or
            "basalt" or "blackstone" or "sandstone" or "red_sandstone" or "scoria" or "limestone" => Stone,
            "water" or "flowing_water" or "lava" or "flowing_lava" => Water,
            "dirt" or "coarse_dirt" or "rooted_dirt" or "grass_block" or "grass" or "mycelium" or
            "podzol" or "gravel" or "sand" or "red_sand" or "clay" or "bedrock" or "netherrack" or
            "end_stone" or "crimson_nylium" or "warped_nylium" or "dripstone_block" or "magma_block" or
            "snow" or "snow_layer" or "powder_snow" or "mud" or "soul_sand" or "soul_soil" or
            "short_grass" or "tall_grass" or "tallgrass" or "fern" or "large_fern" or "dead_bush" or
            "seagrass" or "tall_seagrass" or "kelp" or "kelp_plant" or "glow_lichen" or "vine" or
            "dirt_path" or "grass_path" or "farmland" or "bamboo" or "cactus" or "sugar_cane" or "pink_petals" or
            "poppy" or "dandelion" or "azure_bluet" or "lilac" or "peony" or "sunflower" or "cornflower" or
            "moss_block" or "moss_carpet" or "pointed_dripstone" or "ice" or "packed_ice" or "snow_block" => Omit,
            _ => Keep // Includes mod machines and constructed variants such as stone bricks.
        };
    }

    public static HouseCut Analyze(IBlockReader reader, BlockBox bounds, HouseFinder? building = null, HouseEdits? edits = null)
    {
        var size = bounds.Size;
        var sy = size.Y;
        var dy = size.Z;
        var dx = dy * sy;
        var kind = new byte[bounds.Volume];
        var names = new Dictionary<string, byte>();
        for (var i = 0; i < kind.Length; i++)
        {
            var cell = reader.Get(bounds.Position(i));
            if (cell.Entity is not null) { kind[i] = Keep; continue; }
            if (cell.IsAir) { kind[i] = Air; continue; }
            var name = cell.Name;
            if (!names.TryGetValue(name, out var material)) names.Add(name, material = Material(name));
            kind[i] = material;
        }

        // Do not let a single vein, tree trunk or stone footing grow into a whole connected hillside.
        var mask = new byte[kind.Length];
        var scores = new int[sy + 1];
        var doors = new int[sy + 1];
        for (var i = 0; i < kind.Length; i++)
        {
            var x = i / dx; var y = i / dy % sy; var z = i % dy;
            bool Built(int j) => kind[j] is Keep or Door;
            bool bridge = x > 0 && x+1 < size.X && Built(i-dx) && Built(i+dx) ||
                          z > 0 && z+1 < dy && Built(i-1) && Built(i+1);
            if (kind[i] == Log && (y == 0 || kind[i-dy] != Log))
            {
                var top = i;
                while (top+dy < (x+1)*dx && kind[top+dy] == Log) top += dy;
                bool foliage = top+dy < (x+1)*dx && kind[top+dy] == Leaves ||
                    x > 0 && kind[top-dx] == Leaves || x+1 < size.X && kind[top+dx] == Leaves ||
                    z > 0 && kind[top-1] == Leaves || z+1 < dy && kind[top+1] == Leaves;
                if (foliage && !bridge)
                    for (var j = i; j <= top; j += dy) kind[j] = Omit;
            }
            mask[i] = kind[i] switch
            {
                Air => Outside,
                Keep or Door or Log => Keep,
                Stone when bridge => Keep,
                _ => Omit
            };
            if (building != null && kind[i] != Air)
            {
                var p = bounds.Position(i);
                // A deliberately extended face admits new building parts beyond the
                // automatic bounds. Do not pull in detached buildings inside the original box.
                if (building.Structure.Contains(p)) mask[i] = Keep;
                else if (mask[i] == Keep && building.Bounds.Contains(p) && kind[i] != Stone) mask[i] = Omit;
            }
        }

        // Manual edits are authoritative, even after changing a face or restoring terrain.
        // Preserve the original air connectivity: removing a wall must not dig a hole in the target.
        void Paint(int[]? indices, bool add)
        {
            if (indices is null) return;
            foreach (var i in indices)
            {
                if ((uint)i >= mask.Length) throw new BackendException("invalid_edit", "编辑的方块超出当前截面。");
                if (kind[i] != Air) mask[i] = add ? Keep : Outside;
            }
        }
        Paint(edits?.Add,true);
        Paint(edits?.Remove,false);

        // Six-way components on the *original* air volume. Open doors are still door blocks.
        // Exterior air reaches a box face. A closed natural cave alone is insufficient evidence of a room.
        var queue = new int[kind.Length];
        var visited = new bool[kind.Length];
        for (var seed = 0; seed < kind.Length; seed++)
        {
            if (visited[seed] || kind[seed] is not (Air or Water)) continue;
            var head = 0; var tail = 1; var evidence = 0; bool open = false;
            queue[0] = seed; visited[seed] = true;
            void Visit(int j)
            {
                if (mask[j] == Keep) { evidence++; return; }
                if (visited[j] || kind[j] is not (Air or Water)) return;
                visited[j] = true; queue[tail++] = j;
            }
            while (head < tail)
            {
                var i = queue[head++];
                var x = i / dx; var y = i / dy % sy; var z = i % dy;
                if (x > 0) Visit(i-dx); else open = true;
                if (x+1 < size.X) Visit(i+dx); else open = true;
                if (y > 0) Visit(i-dy); else open = true;
                if (y+1 < sy) Visit(i+dy); else open = true;
                if (z > 0) Visit(i-1); else open = true;
                if (z+1 < dy) Visit(i+1); else open = true;
            }
            if (open || evidence == 0 || evidence * 16 < tail) continue;
            // A room carved in plain stone keeps its single wall/floor layer, not the adjoining terrain.
            for (var j = 0; j < tail; j++)
            {
                var i = queue[j];
                mask[i] = kind[i] == Water ? Keep : Room;
                void Preserve(int n)
                {
                    if (mask[n] == Omit && kind[n] is Stone or Keep or Door or Log) mask[n] = Keep;
                }
                Preserve(i-dx); Preserve(i+dx); Preserve(i-dy); Preserve(i+dy); Preserve(i-1); Preserve(i+1);
            }
        }

        // A stairwell or open entrance can connect several floors to the exterior. Recover cells which
        // still have a roof, a floor and four walls. Never extend this test sideways under open eaves.
        bool Wall(int i, int step, int limit)
        {
            for (var j = 0; j < limit; j++)
            {
                i += step;
                if (kind[i] != Air) return mask[i] == Keep;
            }
            return false;
        }
        for (var x = 1; x < size.X - 1; x++)
        for (var z = 1; z < size.Z - 1; z++)
        {
            var top = x*dx + (sy-1)*dy + z;
            for (var i = top; i >= x*dx+dy; i -= dy)
            {
                // The full vertical run shares one air component. A sealed room
                // is already classified and needs no further wall search.
                if (mask[i] != Keep || kind[i-dy] != Air || mask[i-dy] == Room) continue;
                var floor = i-dy;
                var enclosed = 0;
                while (floor >= x*dx && kind[floor] == Air)
                {
                    if (Wall(floor,-dx,x) && Wall(floor,dx,size.X-1-x) &&
                        Wall(floor,-1,z) && Wall(floor,1,size.Z-1-z)) enclosed++;
                    floor -= dy;
                }
                // Vote over the whole clear height to bridge windows without carving outside the roof.
                if (floor < x*dx || enclosed*2 < (i-floor)/dy - 1) continue;
                for (var j = floor+dy; j < i; j += dy) mask[j] = Room;
            }
        }

        int kept = 0, removed = 0, rooms = 0;
        Paint(edits?.Remove,false);
        for (var i = 0; i < mask.Length; i++)
        {
            // Restoring terrain must not reattach a disconnected neighbour.
            if (building != null && mask[i]==Omit && kind[i] is Keep or Door or Log) mask[i]=Outside;
            if (mask[i] == Room) rooms++;
            if (mask[i] == Omit) removed++;
            if (mask[i] != Keep) continue;
            if (kind[i] == Door && (i / dy % sy == 0 || kind[i-dy] != Door)) doors[i / dy % sy]++;
            kept++;
            var level = i / dy % sy + 1;
            if (level + 1 < sy && kind[i+dy] == Air && kind[i+2*dy] == Air)
                scores[level] += mask[i+dy] == Room ? 4 : 1;
        }
        var candidates = doors.Max() > 0 ? doors : scores;
        return new(mask, removed, kept, rooms, bounds.Min.Y + Array.IndexOf(candidates, candidates.Max()));
    }
}
