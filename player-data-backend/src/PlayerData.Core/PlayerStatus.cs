using fNbt;

namespace PlayerData.Core;

internal static class PlayerStatus
{
    // These vanilla IDs are shared by the supported legacy Java and Bedrock records.
    private static readonly Dictionary<string, byte> Codes = new()
    {
        ["slowness"] = 2, ["mining_fatigue"] = 4, ["nausea"] = 9, ["blindness"] = 15,
        ["hunger"] = 17, ["weakness"] = 18, ["poison"] = 19, ["wither"] = 20
    };

    public static bool SupportsEffects(WorldInfo world) => world.Edition == Edition.Bedrock || world.DataVersion is 3465 or 3955;
    private static string EffectKey(WorldInfo world) => world.DataVersion == 3955 ? "active_effects" : "ActiveEffects";

    private static string? Name(NbtCompound effect)
    {
        if (NbtData.Text(effect["id"] ?? effect["forge:id"]) is string id)
            return id.StartsWith("minecraft:") && Codes.ContainsKey(id[10..]) ? id[10..] : null;
        var number = NbtData.Number(effect["Id"]);
        return Codes.FirstOrDefault(p => p.Value == number).Key;
    }

    private static NbtCompound? Attribute(NbtCompound player, string name) =>
        (player["Attributes"] as NbtList)?.OfType<NbtCompound>().FirstOrDefault(x => NbtData.Text(x["Name"]) == name);

    private static readonly string[] BedrockVitals = ["minecraft:health", "minecraft:player.hunger", "minecraft:player.saturation", "minecraft:player.exhaustion"];

    internal static NbtList NewBedrockAttributes()
    {
        // A preset supplies Current values only. Migration keeps the target's limits and modifiers.
        float[] values = [20, 20, 5, 0];
        var attributes = new NbtList("Attributes", NbtTagType.Compound);
        for (var i = 0; i < BedrockVitals.Length; i++)
            attributes.Add(new NbtCompound((string?)null) { new NbtString("Name", BedrockVitals[i]), new NbtFloat("Current", values[i]) });
        return attributes;
    }

    public static object Describe(NbtCompound player, WorldInfo world)
    {
        var bedrock = world.Edition == Edition.Bedrock;
        var effects = (player[EffectKey(world)] as NbtList)?.OfType<NbtCompound>() ?? [];
        var health = bedrock ? Attribute(player, BedrockVitals[0])?["Current"] : player["Health"];
        var food = bedrock ? Attribute(player, BedrockVitals[1])?["Current"] : player["foodLevel"];
        return new
        {
            health = (health as NbtFloat)?.Value,
            food = food is NbtFloat value ? value.Value : (float?)NbtData.Number(food),
            supportsEffects = SupportsEffects(world),
            effects = effects.Where(e => Name(e) is not null).Select(e => new
            {
                id = Name(e), level = 1 + (NbtData.Number(e["amplifier"] ?? e["Amplifier"]) ?? 0),
                ticks = NbtData.Number(e["duration"] ?? e["Duration"])
            }).ToArray()
        };
    }

    public static void SetVitals(NbtCompound player, WorldInfo world, int? health, int? food)
    {
        if (health is < 1 or > 20 || food is < 0 or > 20 || health is null && food is null)
            throw new BackendException("invalid_status", "开局生命范围为 1 到 20，饥饿值为 0 到 20。");
        if (world.Edition == Edition.Java)
        {
            if (health.HasValue) NbtData.Set(player, ["Health"], new NbtFloat(health.Value), false);
            if (food.HasValue)
            {
                NbtData.Set(player, ["foodLevel"], new NbtInt(food.Value), false);
                if (player["foodSaturationLevel"] is NbtFloat saturation) saturation.Value = Math.Min(saturation.Value, food.Value);
            }
            return;
        }
        if (health.HasValue) SetValue(0, health.Value);
        if (food.HasValue)
        {
            SetValue(1, food.Value);
            if (Attribute(player, BedrockVitals[2])?["Current"] is NbtFloat saturation) saturation.Value = Math.Min(saturation.Value, food.Value);
        }
        void SetValue(int index, int value)
        {
            var attr = Attribute(player, BedrockVitals[index]);
            if (attr?["Current"] is not NbtFloat current)
                throw new BackendException("missing_attribute", "基岩角色缺少属性：" + BedrockVitals[index]);
            current.Value = value;
        }
    }

    public static void CopyBedrockVitals(NbtCompound from, NbtCompound into, List<string> conflicts)
    {
        foreach (var key in BedrockVitals)
        {
            var a = Attribute(from, key);
            var b = Attribute(into, key);
            if (a?["Current"] is NbtFloat source && b?["Current"] is NbtFloat dest)
                dest.Value = b["Max"] is NbtFloat upper ? Math.Min(source.Value, upper.Value) : source.Value;
            else if (key == BedrockVitals[0] || key == BedrockVitals[1])
                conflicts.Add("源或目标缺少基岩角色属性：" + key);
        }
    }

    public static void SetEffect(NbtCompound player, WorldInfo world, string id, int level, int seconds)
    {
        if (!Codes.TryGetValue(id, out var code) || !SupportsEffects(world) || level is < 0 or > 128 ||
            level != 0 && seconds is < 1 or > 1000000)
            throw new BackendException("invalid_effect", "请指定受支持的负面效果、1 到 128 级及 1 到 1000000 秒。等级 0 表示移除。");
        var modern = world.DataVersion == 3955;
        var bedrock = world.Edition == Edition.Bedrock;
        var ticks = seconds * 20;
        NbtCompound? next = null;
        if (level > 0)
        {
            next = new NbtCompound((string?)null);
            if (modern) next.Add(new NbtString("id", "minecraft:" + id));
            else if (bedrock) next.Add(new NbtByte("Id", code));
            else next.Add(new NbtInt("Id", code));
            next.Add(new NbtByte(modern ? "amplifier" : "Amplifier", (byte)(level - 1)));
            next.Add(new NbtInt(modern ? "duration" : "Duration", ticks));
            next.Add(new NbtByte(modern ? "ambient" : "Ambient", 0));
            next.Add(new NbtByte(modern ? "show_particles" : "ShowParticles", 1));
            if (!bedrock) next.Add(new NbtByte(modern ? "show_icon" : "ShowIcon", 1));
            else foreach (var difficulty in new[] { "Easy", "Normal", "Hard" }) next.Add(new NbtInt("Duration" + difficulty, ticks));
        }
        Replace(player, world, id, next);
    }

    public static void CopyEffects(NbtCompound source, NbtCompound result, WorldInfo world, string[]? selected, List<string> conflicts)
    {
        if (!SupportsEffects(world) || selected?.Any(x => x is null || !Codes.ContainsKey(x)) == true)
        { conflicts.Add("当前效果仅支持基岩版、Java 1.20.1 和 1.21.1 的已适配负面效果。"); return; }
        var list = source[EffectKey(world)] as NbtList;
        foreach (var id in selected ?? Codes.Keys.Where(k => list?.OfType<NbtCompound>().Any(e => Name(e) == k) == true).ToArray())
        {
            var effect = list?.OfType<NbtCompound>().FirstOrDefault(e => Name(e) == id);
            Replace(result, world, id, effect);
        }
    }

    private static void Replace(NbtCompound player, WorldInfo world, string id, NbtCompound? value)
    {
        var key = EffectKey(world);
        if (player[key] is null)
        {
            if (value is null) return;
            player.Add(new NbtList(key, NbtTagType.Compound));
        }
        if (player[key] is not NbtList list || list.Count > 0 && list.ListType != NbtTagType.Compound)
            throw new BackendException("invalid_status", "无法识别此角色的效果列表。");
        for (var i = list.Count - 1; i >= 0; i--)
            if (Name((NbtCompound)list[i]) == id) list.RemoveAt(i);
        if (value is not null)
        {
            if (list.Count == 0) list.ListType = NbtTagType.Compound;
            list.Add((NbtCompound)value.Clone());
        }
        if (list.Count == 0) player.Remove(key);
    }
}
