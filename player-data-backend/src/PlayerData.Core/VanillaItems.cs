using fNbt;

namespace PlayerData.Core;

// Translate a detached stack first. Only the caller knows its slot and when to commit a withdrawal.
internal static class VanillaItems
{
    internal static bool SameFormat(WorldInfo a, WorldInfo b) => a.Edition == b.Edition &&
        (a.Edition == Edition.Java ? a.DataVersion != null && a.DataVersion == b.DataVersion :
            a.Version != "unknown" && a.Version == b.Version);

    private static WorldInfo Format(WorldInfo world)
    {
        if (world.Edition == Edition.Java)
        {
            if (JavaVersionCatalog.Options.FirstOrDefault(x => x.DataVersion == world.DataVersion) is { } option)
                return world with { Version = option.Version };
            throw new BackendException("unsupported_version", $"暂不支持转换 Java {world.Version} 的物品，请核对存档版本。");
        }
        if (!BedrockVersionCatalog.Supported(world.Version))
            throw new BackendException("unsupported_version", $"无法转换基岩版 {world.Version} 的物品，请核对存档的完整版本号。");
        return world;
    }

    internal static NbtCompound ConvertStack(WorldInfo from, WorldInfo to, NbtCompound stack, List<string>? notes = null)
    {
        from = Format(from);
        to = Format(to);
        var bedrock = from.Edition == Edition.Bedrock;
        var targetBedrock = to.Edition == Edition.Bedrock;
        return Translate(stack);

        NbtCompound Translate(NbtCompound input)
        {
            var id = NbtData.Text(input[bedrock ? "Name" : "id"]);
            if (string.IsNullOrEmpty(id) || id == "minecraft:air")
                throw new BackendException("invalid_item", "物品编号为空或无效。");
            if (!id.StartsWith("minecraft:", StringComparison.Ordinal))
                throw new BackendException("invalid_item", $"{id} 不是原版物品，请留在原版别和版本中使用。");
            if (id == "minecraft:filled_map")
                throw new BackendException("item_data_version", "已填写地图依赖原世界的地图数据，不能跨版本转换。可先将地图存入仓库。");

            foreach (var field in input)
            {
                var known = field.Name == "Slot" || (bedrock
                    ? field.Name is "Name" or "Count" or "WasPickedUp" or "Damage" or "tag" or "Block"
                    : field.Name == "id" || (from.DataVersion == 3955
                        ? field.Name is "count" or "components"
                        : field.Name is "Count" or "tag" || from.DataVersion == 1343 && field.Name == "Damage"));
                if (!known) throw new BackendException("item_format", $"{id} 含无法无损转换的字段 {field.Name}，请先暂存该物品。");
            }
            if (input["Block"] is { } block && !DefaultBlock(from, id, block))
                throw new BackendException("item_format", $"{id} 带有无法确认的方块状态，已保留原物品。");
            var countTag = input[from.DataVersion == 3955 ? "count" : "Count"];
            var quantity = countTag == null && from.DataVersion == 3955 ? 1 : NbtData.Number(countTag);
            if (quantity is not (>= 1 and <= 99))
                throw new BackendException("invalid_count", $"{id} 的物品数量无效。");
            var count = (int)quantity.Value;
            var damage = input["Damage"] switch
            {
                null => 0, NbtShort value => value.Value,
                _ => throw new BackendException("item_format", $"{id} 的数据值格式不正确。")
            };
            var potion = id is "minecraft:potion" or "minecraft:splash_potion" or "minecraft:lingering_potion";
            // A Bedrock tipped arrow uses the ordinary arrow ID and a potion index plus one.
            var tipped = bedrock ? id == "minecraft:arrow" && damage > 0 : id == "minecraft:tipped_arrow";
            var lookup = tipped && !bedrock && targetBedrock ? "minecraft:arrow" : id;
            var mapped = VanillaItemIds.Convert(from, to, lookup, bedrock && (potion || tipped) ? 0 : damage);
            if (tipped && bedrock && !targetBedrock) mapped.Id = "minecraft:tipped_arrow";
            if (count > mapped.MaxStack)
                throw new BackendException("invalid_count", $"{id} 共 {count} 件，超过转换时每格 {mapped.MaxStack} 件的上限，请先拆分。");
            var output = new NbtCompound((string?)null) { new NbtString(targetBedrock ? "Name" : "id", mapped.Id) };
            output.Add(to.DataVersion == 3955 ? new NbtInt("count", count) : new NbtByte("Count", (byte)count));
            if (targetBedrock || to.DataVersion == 1343)
                output.Add(new NbtShort("Damage", checked((short)mapped.Damage)));
            if (targetBedrock) output.Add(new NbtByte("WasPickedUp", (input["WasPickedUp"] as NbtByte)?.Value ?? 0));
            VanillaItemTags.Convert(from, to, input, output, Translate);
            if (mapped.Id != id) notes?.Add($"{id} → {mapped.Id}");
            return output;
        }
    }

    private static bool DefaultBlock(WorldInfo from, string id, NbtTag block)
    {
        if (block is not NbtCompound data || NbtData.Text(data["name"]) != id ||
            data.Any(x => x.Name is not ("name" or "states" or "version"))) return false;
        if (data["states"] is null or NbtCompound { Count: 0 }) return true;
        if (data["states"] is not NbtCompound states || states.Any(x => x is not (NbtString or NbtInt or NbtByte))) return false;
        var signature = string.Join(',', states.OrderBy(x => x.Name, StringComparer.Ordinal)
            .Select(x => $"{x.Name}={NbtData.Text(x) ?? NbtData.Number(x)!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        return BedrockVanillaRules.IsDefault(BedrockVanillaRules.VersionIndex(from.Version), id[10..], signature);
    }

    internal static void CheckBedrockSlot(WorldInfo world, string id, int count, string container, int slot)
    {
        if (container == "Armor")
        {
            var valid = slot switch
            {
                0 => id.EndsWith("_helmet", StringComparison.Ordinal) || id.EndsWith("_head", StringComparison.Ordinal) ||
                    id.EndsWith("_skull", StringComparison.Ordinal) || id is "minecraft:carved_pumpkin" or "minecraft:skull",
                1 => id.EndsWith("_chestplate", StringComparison.Ordinal) || id == "minecraft:elytra",
                2 => id.EndsWith("_leggings", StringComparison.Ordinal),
                3 => id.EndsWith("_boots", StringComparison.Ordinal),
                _ => false
            };
            if (!valid || count != 1)
                throw new BackendException("invalid_slot", $"{id} 无法放入目标护甲栏，请先移到背包。");
        }
        if (container == "Offhand" && !(world.Version.StartsWith("1.26.", StringComparison.Ordinal) &&
            int.TryParse(world.Version.Split('.')[2], out var patch) && patch >= 70) &&
            id is not ("minecraft:shield" or "minecraft:totem_of_undying" or "minecraft:arrow" or "minecraft:firework_rocket"
                or "minecraft:nautilus_shell" or "minecraft:empty_map"))
            throw new BackendException("invalid_slot", $"{id} 不能确认可用于目标基岩版副手，请先把它放入背包。");
    }

    // Present the existing migration code with just the requested groups in the target layout.
    // A Java slot number is used here as the common address, including 103..100 and 150.
    internal static PlayerPackage ForTarget(PlayerPackage source, WorldInfo target, string[] sections, List<string> notes, List<string> conflicts)
    {
        var from = Format(source.Manifest.Source);
        var to = Format(target);
        var java = from.Edition == Edition.Java;
        var targetJava = to.Edition == Edition.Java;
        var blank = targetJava ? JavaVersionCatalog.Blank(from.Name, to.Version) : BedrockVersionCatalog.Blank(from.Name, to.Version);
        var output = blank.Player;
        var bag = sections.Contains("inventory");
        var gear = sections.Contains("equipment");
        if (java && (bag || gear))
        {
            if (source.Player["Inventory"] is not NbtList list || !Migration.ValidJavaInventory(list))
                throw new BackendException("invalid_slot", "源角色背包含重复或无法识别的格子。");
            foreach (var item in list.OfType<NbtCompound>())
            {
                int slot = ((NbtByte)item["Slot"]!).Value;
                if (slot < 36 ? bag : gear) Put(item, slot);
            }
        }
        if (!java)
        {
            if (bag) ReadFixed("Inventory", 36);
            if (gear) { ReadFixed("Armor", 4); ReadFixed("Offhand", 1); }
        }
        if (bag)
        {
            var selected = NbtData.Number(source.Player[java ? "SelectedItemSlot" : "SelectedInventorySlot"]) ?? 0;
            if (selected is < 0 or > 8) throw new BackendException("invalid_slot", "源角色选中的快捷栏位置无效。");
            ((NbtInt)output[targetJava ? "SelectedItemSlot" : "SelectedInventorySlot"]!).Value = (int)selected;
            BedrockVersionCatalog.SyncMainhand(blank.Manifest, output);
        }
        if (sections.Contains("enderChest"))
        {
            if (!java) ReadFixed("EnderChestInventory", 27);
            else
            {
                if (source.Player["EnderItems"] is not NbtList list) throw new BackendException("missing_container", "源角色缺少末影箱。");
                var used = new HashSet<byte>();
                foreach (var entry in list)
                {
                    if (entry is not NbtCompound item || item["Slot"] is not NbtByte { Value: < 27 } slot || !used.Add(slot.Value))
                        throw new BackendException("invalid_slot", "末影箱中存在重复或未知槽位。");
                    Put(item, slot.Value, true);
                }
            }
        }
        notes.Insert(0, $"原版物品自动转换（{Label(from)} → {Label(to)}）。保留目标角色身份、位置和状态。");
        return blank;

        static string Label(WorldInfo w) => (w.Edition == Edition.Java ? "Java " : "基岩版 ") + w.Version;
        void ReadFixed(string name, int size)
        {
            if (source.Player[name] is not NbtList list || list.Count != size)
                throw new BackendException("invalid_slot", $"基岩版 {name} 需要 {size} 个固定格子。");
            for (int i = 0; i < size; i++)
            {
                if (list[i] is not NbtCompound item)
                    throw new BackendException("invalid_slot", $"无法识别 {name} 的第 {i+1} 格。");
                if (item.Count == 0 || (NbtData.Text(item["Name"]) is "" or "minecraft:air" && (NbtData.Number(item["Count"]) ?? 0) == 0)) continue;
                Put(item, name switch { "Armor" => 103 - i, "Offhand" => 150, _ => i }, name == "EnderChestInventory");
            }
        }
        void Put(NbtCompound item, int slot, bool ender = false)
        {
            var where = ender ? $"末影箱第 {slot+1} 格" : slot switch
            {
                150 => "副手", 103 => "头盔", 102 => "胸甲", 101 => "护腿", 100 => "靴子",
                < 9 => $"快捷栏第 {slot+1} 格", _ => $"背包第 {slot-8} 格"
            };
            try
            {
                var converted = ConvertStack(from, to, item, notes);
                var key = ender ? (targetJava ? "EnderItems" : "EnderChestInventory") :
                    targetJava || slot < 36 ? "Inventory" : slot == 150 ? "Offhand" : "Armor";
                var dest = (NbtList)output[key]!;
                if (targetJava || slot < 36) converted.Add(new NbtByte("Slot", (byte)slot));
                if (targetJava) dest.Add(converted);
                else
                {
                    var index = slot switch { 150 => 0, >= 100 => 103 - slot, _ => slot };
                    CheckBedrockSlot(to, converted["Name"]!.StringValue, converted["Count"]!.ByteValue, key, index);
                    dest[index] = converted;
                }
            }
            catch (BackendException ex) { conflicts.Add(where + "：" + ex.Message); }
        }
    }
}
