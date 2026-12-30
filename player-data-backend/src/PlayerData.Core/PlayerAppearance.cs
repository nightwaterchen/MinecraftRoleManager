using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using fNbt;

namespace PlayerData.Core;

// Display only. None of the skin, HUD, or armor assets enter the draft or the exported package.
internal sealed partial class ItemImages
{
    private static readonly string[] Slots = ["helmet", "chestplate", "leggings", "boots", "shield"];

    public object Appearance(PlayerPackage role, string? path, bool portraitOnly = false)
    {
        SelectResources(role.Manifest, path);
        using var archives = new OpenArchives();
        var textures = new Dictionary<string, string>();
        var geometry = new Dictionary<string, JsonElement>();
        var armor = new string?[4];

        ItemImage? Texture(string javaPath, string bedrockPath)
        {
            try
            {
                return java is not null ? java.ReadTexture(javaPath, "", archives) :
                    Image("", bedrock!.Read("textures/" + bedrockPath + ".png"), bedrockPath);
            }
            catch (Exception e) when (ResourceError(e)) { return null; }
        }

        void Add(string name, string javaPath, string bedrockPath)
        {
            if (Texture(javaPath, bedrockPath)?.Png is string png) textures[name] = png;
        }

        var uuid = role.Manifest.PlayerId == "local" ? WorldSnapshot.Uuid(role.Player) : role.Manifest.PlayerId;
        var skin = java is not null && Guid.TryParse(uuid, out var id)
            ? FindSkin(java.Instance, java.SkinFolders, id) : null;
        if (skin is not null) textures["skin"] = skin.Value.Png;
        else
        {
            Add("skin", "entity/player/wide/steve", "entity/steve");
            if (java is not null && !textures.ContainsKey("skin")) Add("skin", "entity/steve", "entity/steve");
        }
        if (!portraitOnly)
        {
            foreach (var slot in Slots) Add(slot, "item/empty_armor_slot_" + slot, "items/empty_armor_slot_" + slot);
            if (java is not null) Add("icons", "gui/icons", "");
        }
        if (!portraitOnly && !textures.ContainsKey("icons"))
        {
            Add("heartEmpty", "gui/sprites/hud/heart/container", "ui/heart_background");
            Add("heartFull", "gui/sprites/hud/heart/full", "ui/heart");
            Add("heartHalf", "gui/sprites/hud/heart/half", "ui/heart_half");
            Add("foodEmpty", "gui/sprites/hud/food_empty", "ui/hunger_background");
            Add("foodFull", "gui/sprites/hud/food_full", "ui/hunger_full");
            Add("foodHalf", "gui/sprites/hud/food_half", "ui/hunger_half");
        }

        // Java stores boots to helmet in Inventory[100..103]; Bedrock stores helmet to boots in Armor.
        if (role.Player[java is null ? "Armor" : "Inventory"] is NbtList list)
        {
            var worn = new string?[4];
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] is not NbtCompound item) continue;
                var slot = java is null ? i : 103 - (NbtData.Number(item["Slot"]) ?? -1);
                if (slot is < 0 or > 3 || NbtData.Number(item["Count"] ?? item["count"]) == 0) continue;
                var name = NbtData.Text(item["Name"] ?? item["id"]);
                if (name is not null && name != "minecraft:air" && Regex.IsMatch(name, @"\A[a-z0-9_.-]+:[a-z0-9_]+\z"))
                    worn[slot] = name;
            }
            java?.LocateMods(worn.OfType<string>());
            for (var i = 0; i < worn.Length; i++)
            {
                if (worn[i] is not string item) continue;
                var parts = item.Split(':');
                if (java is null && parts[0] != "minecraft") continue;
                var layer = i == 2 ? 2 : 1;
                var suffix = "_" + Slots[i];
                ItemImage? image = null;
                if (parts[1].EndsWith(suffix, StringComparison.Ordinal))
                {
                    var material = parts[1][..^suffix.Length];
                    if (material == "golden") material = "gold";
                    image = Texture($"{parts[0]}:models/armor/{material}_layer_{layer}", $"models/armor/{material}_{layer}");
                }
                // Some packs provide a named static armor mesh and a matching texture in the same mod.
                if (image is null && java is not null && parts[0] != "minecraft")
                {
                    try { image = java.ArmorModel(parts[0], parts[1], archives, geometry); }
                    catch (Exception e) when (ResourceError(e)) { continue; }
                }
                if (image is not { Png: string pixels, Resource: string key }) continue;
                textures[key] = pixels;
                armor[i] = key;
            }
        }
        return new { textures, armor, geometry, custom = skin is not null, slim = skin?.Slim ?? false };
    }

    internal static (string Png, bool Slim)? FindSkin(string? instance, IEnumerable<string> otherInstances, Guid player)
    {
        if (instance is not null && CachedSkin(instance, player) is { } own) return own;
        (string Png, bool Slim)? shared = null;
        foreach (var dir in otherInstances)
        {
            if (CachedSkin(dir, player) is not { } candidate) continue;
            if (shared is not null && shared.Value != candidate) return null;
            shared = candidate;
        }
        return shared;
    }

    // CustomSkinLoader caches the public profile by SHA-1 of its URL. Construct only a cache key.
    // Never use network requests, launcher credentials, or an arbitrary other player's skin.
    private static (string Png, bool Slim)? CachedSkin(string directory, Guid player)
    {
        var uuid = player.ToString("N");
        var key = SHA1.HashData(Encoding.UTF8.GetBytes("https://sessionserver.mojang.com/session/minecraft/profile/" + uuid));
        var file = Path.Combine(directory, "CustomSkinLoader", "caches", Convert.ToHexStringLower(key));
        try
        {
            if (new FileInfo(file) is not { Exists: true, Length: > 0 and <= 1048576 }) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            var profile = doc.RootElement;
            if (profile.GetProperty("id").GetString() != uuid) return null;
            foreach (var property in profile.GetProperty("properties").EnumerateArray())
            {
                if (property.GetProperty("name").GetString() != "textures" || property.GetProperty("value").GetString() is not string data) continue;
                using var value = JsonDocument.Parse(Convert.FromBase64String(data));
                if (value.RootElement.GetProperty("profileId").GetString() != uuid) continue;
                var skin = value.RootElement.GetProperty("textures").GetProperty("SKIN");
                var url = skin.GetProperty("url").GetString() ?? "";
                var match = Regex.Match(url, @"\Ahttps?://textures\.minecraft\.net/texture/([0-9a-f]{32,64})\z");
                if (!match.Success) continue;
                var hash = match.Groups[1].Value;
                var slim = skin.TryGetProperty("metadata", out var metadata) && metadata.TryGetProperty("model", out var model) && model.GetString() == "slim";
                var parent = Directory.GetParent(directory);
                foreach (var root in new[] { directory, parent?.FullName, parent?.Parent?.FullName }.OfType<string>())
                {
                    var path = Path.Combine(root, "assets", "skins", hash[..2], hash);
                    if (new FileInfo(path) is not { Exists: true, Length: > 0 and <= 1048576 }) continue;
                    var bytes = File.ReadAllBytes(path);
                    if (bytes.AsSpan().StartsWith(Png) && Convert.ToHexStringLower(SHA256.HashData(bytes)).TrimStart('0') == hash.TrimStart('0'))
                        return (Convert.ToBase64String(bytes), slim);
                }
            }
        }
        catch (Exception e) when (ResourceError(e) || e is KeyNotFoundException or FormatException) { }
        return null;
    }

    private sealed partial class JavaResources
    {
        public ItemImage? ArmorModel(string ns, string item, OpenArchives archives, Dictionary<string, JsonElement> geometry)
        {
            // Match the longest complete equipment set name, e.g. cursed_wraithguard_spectral_wrapping.
            for (var split = item.LastIndexOf('_'); split > 0; split = item.LastIndexOf('_', split - 1))
            {
                var model = item[..split] + "_armor";
                var reference = $"{ns}:models/armor/{model}";
                var path = Resource(reference, "textures", "png");
                if (!modelFiles.TryGetValue(path, out var jar)) continue;
                if (!geometry.ContainsKey(path))
                {
                    using var doc = Json(archives.Get(jar), $"assets/{ns}/geo/{model}.geo.json");
                    if (doc is null || !doc.RootElement.TryGetProperty("minecraft:geometry", out var models) ||
                        models.ValueKind != JsonValueKind.Array || models.GetArrayLength() == 0) continue;
                    geometry[path] = models[0].Clone();
                }
                return ReadTexture(reference, "", archives);
            }
            return null;
        }
    }
}
