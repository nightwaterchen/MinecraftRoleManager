using System.Text.Json;
using fNbt;

namespace PlayerData.Core;

/// <summary>Translates the supported vanilla item attributes between the four on-disk layouts.</summary>
internal static class VanillaItemTags
{
    private enum Format { LegacyJava, JavaTag, JavaComponents, Bedrock }

    private static readonly string[] BedrockEnchantments = """
        protection fire_protection feather_falling blast_protection projectile_protection thorns respiration depth_strider
        aqua_affinity sharpness smite bane_of_arthropods knockback fire_aspect looting efficiency silk_touch unbreaking fortune
        power punch flame infinity luck_of_the_sea lure frost_walker mending binding_curse vanishing_curse impaling riptide
        loyalty channeling multishot piercing quick_charge soul_speed swift_sneak wind_burst density breach lunge
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static readonly Dictionary<int, string> LegacyEnchantments = new()
    {
        [0] = "protection", [1] = "fire_protection", [2] = "feather_falling", [3] = "blast_protection",
        [4] = "projectile_protection", [5] = "respiration", [6] = "aqua_affinity", [7] = "thorns",
        [8] = "depth_strider", [9] = "frost_walker", [10] = "binding_curse", [16] = "sharpness",
        [17] = "smite", [18] = "bane_of_arthropods", [19] = "knockback", [20] = "fire_aspect",
        [21] = "looting", [22] = "sweeping_edge", [32] = "efficiency", [33] = "silk_touch",
        [34] = "unbreaking", [35] = "fortune", [48] = "power", [49] = "punch", [50] = "flame",
        [51] = "infinity", [61] = "luck_of_the_sea", [62] = "lure", [70] = "mending", [71] = "vanishing_curse"
    };

    // Bedrock item auxiliary values documented by Microsoft Learn, "Creating Custom Potions".
    private static readonly string[] BedrockPotions = """
        water mundane long_mundane thick awkward night_vision long_night_vision invisibility long_invisibility
        leaping long_leaping strong_leaping fire_resistance long_fire_resistance swiftness long_swiftness strong_swiftness
        slowness long_slowness water_breathing long_water_breathing healing strong_healing harming strong_harming
        poison long_poison strong_poison regeneration long_regeneration strong_regeneration strength long_strength strong_strength
        weakness long_weakness decay turtle_master long_turtle_master strong_turtle_master slow_falling long_slow_falling
        strong_slowness wind_charged weaving oozing infested freezing long_freezing
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    internal static void Convert(WorldInfo from, WorldInfo to, NbtCompound source, NbtCompound target,
        Func<NbtCompound, NbtCompound> convertNested)
    {
        var inputFormat = GetFormat(from);
        var outputFormat = GetFormat(to);
        var inputId = LocalId(source, inputFormat);
        var outputId = LocalId(target, outputFormat);
        var inputKey = inputFormat == Format.JavaComponents ? "components" : "tag";
        var outputKey = outputFormat == Format.JavaComponents ? "components" : "tag";
        var output = new NbtCompound(outputKey);

        var data = ReadCompound(source[inputKey], inputKey);
        var unexpectedKey = inputKey == "tag" ? "components" : "tag";
        if (ReadCompound(source[unexpectedKey], unexpectedKey).Count != 0)
            throw Unsupported(unexpectedKey);

        var damageKey = inputFormat == Format.JavaComponents ? "minecraft:damage" : "Damage";
        var repairKey = inputFormat == Format.JavaComponents ? "minecraft:repair_cost" : "RepairCost";
        var nameKey = inputFormat == Format.JavaComponents ? "minecraft:custom_name" : "display";
        var potionKey = inputFormat == Format.JavaComponents ? "minecraft:potion_contents" : "Potion";
        var containerKey = inputFormat switch
        {
            Format.JavaComponents => "minecraft:container",
            Format.Bedrock => "Items",
            _ => "BlockEntityTag"
        };
        var enchantmentKey = inputFormat switch
        {
            Format.JavaComponents => "minecraft:enchantments",
            Format.LegacyJava or Format.Bedrock => "ench",
            _ => "Enchantments"
        };
        var storedKey = inputFormat == Format.JavaComponents ? "minecraft:stored_enchantments" : "StoredEnchantments";

        foreach (var field in data)
        {
            var key = field.Name!;
            if (key == damageKey && inputFormat != Format.LegacyJava) continue;
            if (key == repairKey || key == nameKey || key == containerKey || key == enchantmentKey) continue;
            if (key == potionKey && inputFormat != Format.Bedrock) continue;
            if (key == storedKey && inputFormat != Format.Bedrock) continue;
            throw Unsupported(key);
        }

        var damageTag = inputFormat == Format.LegacyJava
            ? IsLegacyDurable(inputId) ? source["Damage"] : null
            : data[damageKey];
        if (damageTag is not null)
        {
            var damage = Integer(damageTag, damageKey);
            if (outputFormat == Format.LegacyJava)
            {
                if (!IsLegacyDurable(outputId) || damage > short.MaxValue) throw Unsupported(damageKey);
                target.Remove("Damage");
                target.Add(new NbtShort("Damage", (short)damage));
            }
            else
                output.Add(new NbtInt(outputFormat == Format.JavaComponents ? "minecraft:damage" : "Damage", damage));
        }
        if (data[repairKey] is { } repair)
            output.Add(new NbtInt(outputFormat == Format.JavaComponents ? "minecraft:repair_cost" : "RepairCost",
                Integer(repair, repairKey)));

        CopyName(data[nameKey], inputFormat, outputFormat, output);
        var enchants = ReadEnchantments(data[enchantmentKey], inputFormat, from, enchantmentKey);
        var stored = ReadEnchantments(inputFormat == Format.Bedrock ? null : data[storedKey], inputFormat, from, storedKey);
        if (inputFormat == Format.Bedrock && inputId == "enchanted_book")
            (enchants, stored) = (stored, enchants);
        if (outputFormat == Format.Bedrock && ((stored.Count != 0 && outputId != "enchanted_book") ||
                                              (enchants.Count != 0 && outputId == "enchanted_book")))
            throw Unsupported("附魔书的附魔类型");
        WriteEnchantments(output, outputFormat, to, enchants, false);
        WriteEnchantments(output, outputFormat, to, stored, true);

        CopyPotion(from, to, inputFormat, outputFormat, inputId, outputId, source, target, data[potionKey], output);
        CopyContents(inputFormat, outputFormat, inputId, outputId, data[containerKey], output, convertNested);
        if (output.Count != 0) target.Add(output);
    }

    private static void CopyName(NbtTag? raw, Format from, Format to, NbtCompound output)
    {
        if (raw is null) return;
        if (from != Format.JavaComponents)
        {
            var display = ReadCompound(raw, "display");
            Only(display, "Name");
            raw = display["Name"];
            if (raw is null) return;
        }

        var name = ReadText(raw, "物品名称");
        var fromJson = from is Format.JavaTag or Format.JavaComponents;
        var toJson = to is Format.JavaTag or Format.JavaComponents;
        if (fromJson != toJson)
        {
            if (fromJson)
            {
                try
                {
                    using var document = JsonDocument.Parse(name);
                    var value = document.RootElement;
                    if (value.ValueKind == JsonValueKind.Object &&
                        value.EnumerateObject().Count() == 1 && value.TryGetProperty("text", out var text))
                        value = text;
                    if (value.ValueKind != JsonValueKind.String) throw Unsupported("带有样式或动态内容的物品名称");
                    name = value.GetString()!;
                }
                catch (JsonException)
                {
                    throw Unsupported("物品名称的 JSON 格式");
                }
            }

            if (name.Contains('§')) throw Unsupported("带有颜色或格式代码的物品名称");
            if (toJson) name = JsonSerializer.Serialize(new { text = name });
        }
        else if (from != to && !fromJson && name.Contains('§'))
            throw Unsupported("带有颜色或格式代码的物品名称");

        if (to == Format.JavaComponents) output.Add(new NbtString("minecraft:custom_name", name));
        else output.Add(new NbtCompound("display") { new NbtString("Name", name) });
    }

    private static Dictionary<string, int> ReadEnchantments(NbtTag? raw, Format format, WorldInfo world, string key)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (raw is null) return result;
        if (format == Format.JavaComponents)
        {
            var wrapper = ReadCompound(raw, key);
            Only(wrapper, "levels", "show_in_tooltip");
            if (wrapper["show_in_tooltip"] is { } tooltip && Integer(tooltip, "show_in_tooltip") != 1)
                throw Unsupported("隐藏附魔提示");
            if (wrapper["levels"] is null) throw Unsupported($"{key}.levels");
            foreach (var entry in ReadCompound(wrapper["levels"], $"{key}.levels"))
                Add(EnchantId(entry.Name!), entry);
        }
        else
        {
            foreach (var entry in ReadList(raw, key))
            {
                var enchantment = ReadCompound(entry, key);
                Only(enchantment, "id", "lvl");
                var id = format switch
                {
                    Format.Bedrock => At(BedrockEnchantments, Integer(enchantment["id"], key), "附魔"),
                    Format.LegacyJava => LegacyEnchantments.GetValueOrDefault(Integer(enchantment["id"], key))
                                         ?? throw Unsupported("旧版附魔编号"),
                    _ => EnchantId(ReadText(enchantment["id"], "附魔编号"))
                };
                Add(id, enchantment["lvl"]);
            }
        }
        return result;

        void Add(string id, NbtTag? tag)
        {
            ValidateEnchant(id, world, format);
            var level = Integer(tag, "附魔等级");
            if (level > 255 || !result.TryAdd(id, level)) throw Unsupported($"附魔 {id} 的等级或重复项");
        }
    }

    private static void WriteEnchantments(NbtCompound output, Format format, WorldInfo world,
        Dictionary<string, int> values, bool stored)
    {
        if (values.Count == 0) return;
        foreach (var id in values.Keys) ValidateEnchant(id, world, format);

        if (format == Format.JavaComponents)
        {
            var levels = new NbtCompound("levels");
            foreach (var (id, level) in values) levels.Add(new NbtInt($"minecraft:{id}", level));
            output.Add(new NbtCompound(stored ? "minecraft:stored_enchantments" : "minecraft:enchantments") { levels });
            return;
        }

        var key = format == Format.Bedrock ? "ench" : stored ? "StoredEnchantments"
            : format == Format.LegacyJava ? "ench" : "Enchantments";
        var list = new NbtList(key, NbtTagType.Compound);
        foreach (var (id, level) in values)
        {
            NbtTag field = format switch
            {
                Format.Bedrock => new NbtShort("id", (short)Array.IndexOf(BedrockEnchantments, id)),
                Format.LegacyJava => new NbtShort("id", (short)LegacyEnchantments.Single(x => x.Value == id).Key),
                _ => new NbtString("id", $"minecraft:{(id == "sweeping_edge" ? "sweeping" : id)}")
            };
            list.Add(new NbtCompound { field, new NbtShort("lvl", (short)level) });
        }
        output.Add(list);
    }

    private static string EnchantId(string raw)
    {
        var id = CanonicalId(raw);
        return id == "sweeping" ? "sweeping_edge" : id;
    }

    private static void ValidateEnchant(string id, WorldInfo world, Format format)
    {
        var number = Array.IndexOf(BedrockEnchantments, id);
        var known = format switch
        {
            Format.LegacyJava => LegacyEnchantments.ContainsValue(id),
            Format.Bedrock => number >= 0 && (number < 38 || (number < 41 && !Bedrock120(world)) ||
                                               (number == 41 && BedrockHasLunge(world))),
            _ => id == "sweeping_edge" || number is >= 0 and <= 40 && (number < 38 || format == Format.JavaComponents) &&
                 (number != 37 || world.Version != "1.16.5" && world.Version != "1.18.2")
        };
        if (!known) throw Unsupported($"{world.Edition} {world.Version} 的附魔 {id}");
    }

    private static void CopyPotion(WorldInfo from, WorldInfo to, Format inputFormat, Format outputFormat,
        string inputId, string outputId, NbtCompound source, NbtCompound target, NbtTag? raw, NbtCompound output)
    {
        var arrow = inputFormat == Format.Bedrock ? inputId == "arrow" && NbtData.Number(source["Damage"]) > 0 : inputId == "tipped_arrow";
        var sourcePotion = IsPotion(inputId) || arrow;
        if (!sourcePotion)
        {
            if (raw is not null) throw Unsupported("非药水物品的药水数据");
            return;
        }
        if (arrow ? outputId != (outputFormat == Format.Bedrock ? "arrow" : "tipped_arrow") :
            !IsPotion(outputId) || inputId != outputId) throw Unsupported("药水的投放类型");

        string? potion;
        if (inputFormat == Format.Bedrock)
            potion = At(BedrockPotions, source["Damage"] is { } damage ? Integer(damage, "药水数据值") - (arrow ? 1 : 0) : 0, "药水");
        else if (inputFormat == Format.JavaComponents)
        {
            var contents = ReadCompound(raw, "药水效果");
            Only(contents, "potion");
            potion = contents["potion"] is { } field ? CanonicalId(ReadText(field, "药水效果")) : null;
        }
        else
            potion = raw is null ? null : CanonicalId(ReadText(raw, "药水效果"));

        if (potion == "empty") potion = null;
        if (potion is not null) ValidatePotion(potion, from, inputFormat);
        if (outputFormat == Format.Bedrock)
        {
            if (potion is null) throw Unsupported("无基础效果的 Java 药水");
            ValidatePotion(potion, to, outputFormat);
            target.Remove("Damage");
            target.Add(new NbtShort("Damage", (short)(Array.IndexOf(BedrockPotions, potion) + (arrow ? 1 : 0))));
        }
        else if (potion is not null)
        {
            ValidatePotion(potion, to, outputFormat);
            if (outputFormat == Format.JavaComponents)
                output.Add(new NbtCompound("minecraft:potion_contents") { new NbtString("potion", $"minecraft:{potion}") });
            else output.Add(new NbtString("Potion", $"minecraft:{potion}"));
        }
    }

    private static void ValidatePotion(string potion, WorldInfo world, Format format)
    {
        var number = Array.IndexOf(BedrockPotions, potion);
        var known = format == Format.Bedrock
            ? number >= 0 && (number < 43 || !Bedrock120(world)) && (number < 47 || BedrockHasFreezing(world))
            : potion == "luck" || number >= 0 && number != 2 && number != 36 &&
              (number < 37 || format != Format.LegacyJava) &&
              (number < 43 || number < 47 && format == Format.JavaComponents);
        if (!known) throw Unsupported($"{world.Edition} {world.Version} 的药水效果 {potion}");
    }

    private static void CopyContents(Format from, Format to, string inputId, string outputId,
        NbtTag? raw, NbtCompound output, Func<NbtCompound, NbtCompound> convertNested)
    {
        if (raw is null) return;
        if (!IsShulker(inputId) || !IsShulker(outputId)) throw Unsupported("非潜影盒物品的容器数据");
        if (from is Format.LegacyJava or Format.JavaTag)
        {
            var block = ReadCompound(raw, "BlockEntityTag");
            Only(block, "id", "Items");
            if (block["id"] is { } id && CanonicalId(ReadText(id, "容器方块实体编号")) != "shulker_box")
                throw Unsupported("潜影盒的方块实体编号");
            raw = block["Items"];
            if (raw is null) return;
        }

        var list = new NbtList(to == Format.JavaComponents ? "minecraft:container" : "Items", NbtTagType.Compound);
        var usedSlots = new HashSet<int>();
        foreach (var entry in ReadList(raw, "潜影盒物品"))
        {
            var record = ReadCompound(entry, "潜影盒物品");
            var slot = Integer(record[from == Format.JavaComponents ? "slot" : "Slot"], "潜影盒槽位");
            if (slot > 26 || !usedSlots.Add(slot)) throw Unsupported("潜影盒槽位超出范围或重复");

            var item = record;
            if (from == Format.JavaComponents)
            {
                Only(record, "slot", "item");
                if (record["item"] is not NbtCompound stack) throw Unsupported("潜影盒内层物品");
                item = stack;
            }
            var converted = convertNested(item);
            if (to == Format.JavaComponents)
            {
                converted.Name = "item";
                list.Add(new NbtCompound { new NbtInt("slot", slot), converted });
            }
            else
            {
                converted.Name = null;
                converted.Add(new NbtByte("Slot", (byte)slot));
                list.Add(converted);
            }
        }
        if (list.Count == 0) return;
        if (to is Format.JavaComponents or Format.Bedrock) output.Add(list);
        else output.Add(new NbtCompound("BlockEntityTag") { list });
    }

    private static Format GetFormat(WorldInfo world) => world.Edition == Edition.Bedrock
        ? Format.Bedrock
        : world.Version switch { "1.12.2" => Format.LegacyJava, "1.21.1" => Format.JavaComponents, _ => Format.JavaTag };

    private static bool Bedrock120(WorldInfo world) =>
        world.Version == "1.20" || world.Version.StartsWith("1.20.", StringComparison.Ordinal);

    private static bool BedrockHasFreezing(WorldInfo world) =>
        Version.TryParse(string.Join(".", world.Version.Split('.').Take(3)), out var version) &&
        (version.Major == 26 && version.Minor >= 70 || version.Major == 1 && version.Minor == 26 && version.Build >= 70);

    private static bool BedrockHasLunge(WorldInfo world) =>
        Version.TryParse(string.Join(".", world.Version.Split('.').Take(3)), out var version) &&
        (version.Major == 26 || version.Major == 1 && (version.Minor >= 26 || version.Minor == 21 && version.Build >= 130));

    private static bool IsLegacyDurable(string id) => JavaVanillaRules.LegacyItems.Any(x => x.Durable && x.Id == $"minecraft:{id}");
    private static bool IsPotion(string id) => id is "potion" or "splash_potion" or "lingering_potion";
    private static bool IsShulker(string id) => id == "shulker_box" || id.EndsWith("_shulker_box", StringComparison.Ordinal);
    private static string LocalId(NbtCompound item, Format format) => CanonicalId(ReadText(item[format == Format.Bedrock ? "Name" : "id"], "物品编号"));
    private static string CanonicalId(string id) => id.StartsWith("minecraft:", StringComparison.Ordinal) ? id["minecraft:".Length..] : id;

    private static NbtCompound ReadCompound(NbtTag? raw, string key) =>
        raw is null ? new NbtCompound() : raw as NbtCompound ?? throw Unsupported(key);

    private static NbtList ReadList(NbtTag raw, string key) =>
        raw is NbtList list && (list.Count == 0 || list.ListType == NbtTagType.Compound) ? list : throw Unsupported(key);

    private static int Integer(NbtTag? raw, string key) =>
        NbtData.Number(raw) is >= 0 and <= int.MaxValue and var value ? (int)value : throw Unsupported(key);

    private static string ReadText(NbtTag? raw, string key) =>
        raw is NbtString text && !BedrockNbt.IsBinaryString(text) ? text.Value : throw Unsupported(key);

    private static string At(string[] values, int index, string key) =>
        index >= 0 && index < values.Length ? values[index] : throw Unsupported($"{key}编号 {index}");

    private static void Only(NbtCompound compound, params string[] keys)
    {
        foreach (var field in compound)
            if (!keys.Contains(field.Name)) throw Unsupported(field.Name!);
    }

    private static BackendException Unsupported(string attribute) =>
        new("item_format", $"物品属性「{attribute}」无法无损转换。请将该物品留在原版本后再试。");
}
