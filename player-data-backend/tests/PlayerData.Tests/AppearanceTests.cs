using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PlayerData.Core;

internal static class AppearanceTests
{
    public static void Run(Action<string, Action> test, string run, string source, string bedrock)
    {
        var root = Path.Combine(run, "appearance");
        var folder = Path.Combine(root, "versions", "Sample");
        var world = Path.Combine(folder, "saves", "world");
        Directory.CreateDirectory(Path.Combine(folder, "mods"));
        WorldSnapshot.CopyDirectory(source, world, _ => true);
        var service = new BackendService(Path.Combine(root, "library"));
        JsonElement Call(object request) => JsonSerializer.SerializeToElement(service.Execute(JsonSerializer.SerializeToElement(request, Json.Options)), Json.Options);
        static void Check(bool ok, string problem) { if (!ok) throw new Exception(problem); }
        static void Entry(ZipArchive zip, string path, byte[] bytes)
        {
            using var stream = zip.CreateEntry(path).Open();
            stream.Write(bytes);
        }
        // Unique byte markers in the fixture archive, not assets shipped with the application.
        byte[] icon = [137, 80, 78, 71, 13, 10, 26, 10, 1];
        byte[] skin = [..icon, 2];
        byte[] model = [..icon, 3];
        using (var zip = ZipFile.Open(Path.Combine(folder, "Sample.jar"), ZipArchiveMode.Create))
        {
            Entry(zip, "version.json", """{"world_version":3465}"""u8.ToArray());
            Entry(zip, "assets/minecraft/lang/en_us.json", "{}"u8.ToArray());
            Entry(zip, "assets/minecraft/textures/entity/player/wide/steve.png", icon);
            Entry(zip, "assets/minecraft/textures/models/armor/iron_layer_1.png", model);
            Entry(zip, "assets/minecraft/textures/models/armor/iron_layer_2.png", icon);
            Entry(zip, "assets/minecraft/textures/item/empty_armor_slot_helmet.png", icon);
            Entry(zip, "assets/minecraft/textures/gui/icons.png", icon);
            Entry(zip, "assets/minecraft/textures/block/stone.png", model);
            Entry(zip, "assets/minecraft/textures/item/stone.png", icon);
        }
        using (var pack = ZipFile.Open(Path.Combine(folder, "mods", "outer.jar"), ZipArchiveMode.Create))
        {
            using var inner = new MemoryStream();
            using (var zip = new ZipArchive(inner, ZipArchiveMode.Create, true))
            {
                Entry(zip, "assets/testmod/lang/zh_cn.json",
                    """{"item.testmod.tooltip":"\ud800","item.testmod.tiara":"头饰"}"""u8.ToArray());
                Entry(zip, "assets/testmod/models/item/tiara.json", """{"textures":{"layer0":"testmod:item/armor/tiara"}}"""u8.ToArray());
                Entry(zip, "assets/testmod/textures/item/armor/tiara.png", icon);
                Entry(zip, "assets/testmod/textures/block/silver_ore.png", skin);
                Entry(zip, "assets/testmod/textures/models/armor/sun_armor.png", model);
                Entry(zip, "assets/testmod/geo/sun_armor.geo.json",
                    """{"minecraft:geometry":[{"description":{"texture_width":64},"bones":[{"name":"armorHead"}]}]}"""u8.ToArray());
            }
            Entry(pack, "META-INF/jarjar/testmod-1.0.jar",inner.ToArray());
        }
        string uuid;
        using (var snapshot = WorldSnapshot.Open(world, readOnly:true))
            uuid = WorldSnapshot.Uuid(snapshot.ReadPlayer("local"))!.Replace("-", "");
        var key = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes("https://sessionserver.mojang.com/session/minecraft/profile/" + uuid)));
        var hash = Convert.ToHexStringLower(SHA256.HashData(skin));
        var cache = Directory.CreateDirectory(Path.Combine(folder, "CustomSkinLoader", "caches")).FullName;
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "assets", "skins", hash[..2])).FullName, hash);
        File.WriteAllBytes(path, skin);
        var texture = new { profileId = uuid, textures = new { SKIN = new { url = "http://textures.minecraft.net/texture/" + hash, metadata = new { model = "slim" } } } };
        var property = new { name = "textures", value = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(texture)) };
        File.WriteAllText(Path.Combine(cache,key),JsonSerializer.Serialize(new { id = uuid, properties = new[] { property } }));
        var inspect = new { command = "role-appearance" };
        test("Map cuts load original block textures before a draft, ignoring item icons and missing blocks", () =>
        {
            var textures = Call(new { command = "block-images", world,
                source = new WorldInfo("Sample",Edition.Java,"1.20.1",3465),
                ids = new[] { "minecraft:stone", "testmod:silver_ore", "testmod:tiara", "minecraft:missing" } });
            Check(textures.EnumerateObject().Count() == 2, "non-block texture used for a cut");
            Check(textures.GetProperty("minecraft:stone").GetString() == Convert.ToBase64String(model), "stone used item sprite");
            Check(textures.GetProperty("testmod:silver_ore").GetString() == Convert.ToBase64String(skin), "ore texture lost");
        });
        test("Character preview uses the selected UUID only, changes armor in draft order, and exports no textures", () =>
        {
            Call(new { command = "role-open", world, player = "local" });
            var look = Call(inspect);
            Check(look.GetProperty("custom").GetBoolean() && look.GetProperty("slim").GetBoolean(), "matched custom profile was lost");
            var images = look.GetProperty("textures");
            Check(images.GetProperty("skin").GetString() == Convert.ToBase64String(skin) && images.TryGetProperty("icons",out _) &&
                images.TryGetProperty("helmet",out _), "wrong skin, HUD or empty equipment sprite");
            Check(look.GetProperty("armor")[3].GetString()!.EndsWith("/iron_layer_1.png") &&
                look.GetProperty("armor")[0].ValueKind == JsonValueKind.Null, "wrong boot or helmet");
            Call(new { command = "role-edit", op = "add", slot = 101, resourceId = "minecraft:iron_leggings", count = 1 });
            Call(new { command = "role-edit", op = "add", slot = 103, resourceId = "testmod:sun_crown", count = 1 });
            var dressed = Call(inspect);
            Check(dressed.GetProperty("armor")[2].GetString()!.EndsWith("/iron_layer_2.png"), "wrong leggings layer");
            var crown = dressed.GetProperty("armor")[0].GetString()!;
            Check(dressed.GetProperty("textures").GetProperty(crown).GetString() == Convert.ToBase64String(model) &&
                dressed.GetProperty("geometry").GetProperty(crown).GetProperty("bones")[0].GetProperty("name").GetString() == "armorHead", "mod mesh missing");
            var output = Path.Combine(root, "player.mcplayer");
            Call(new { command = "role-save", output });
            using var package = ZipFile.OpenRead(output);
            Check(package.Entries.All(e => !e.FullName.EndsWith(".png")) && !JsonSerializer.Serialize(PackageStore.Load(output).Manifest).Contains(hash), "skin leaked");
            Call(new { command = "role-open", world, player = "ffffffff-ffff-ffff-ffff-ffffffffffff" });
            var other = Call(inspect);
            Check(!other.GetProperty("custom").GetBoolean() && other.GetProperty("textures").GetProperty("skin").GetString() == Convert.ToBase64String(icon), "another player inherited skin");
            Check(other.GetProperty("armor")[0].ValueKind == JsonValueKind.Null, "another player inherited gear");
        });
        test("A broken translation does not hide a nested mod's first icon or localized name", () =>
        {
            var client = new BackendService();
            client.Execute(JsonSerializer.SerializeToElement(new { command = "role-open", world, player = "local" }));
            var pictures = (Dictionary<string,ItemImage>)client.Execute(JsonSerializer.SerializeToElement(
                new { command = "item-images", ids = new[] { "testmod:tiara", "testmod:unknown" } }));
            Check(pictures["testmod:tiara"].Png == Convert.ToBase64String(icon) && pictures["testmod:tiara"].Name == "头饰", "nested icon/name lost");
            Check(pictures["testmod:unknown"].Png is null, "invented missing texture");
        });
        test("An absent profile can share a matching skin across packs, but conflicting caches never pick an arbitrary skin", () =>
        {
            var id = Guid.Parse(uuid);
            var cached = ItemImages.FindSkin(null, [folder], id);
            Check(cached?.Png == Convert.ToBase64String(skin), "cross-pack profile not found");
            var other = Path.Combine(root, "versions", "Another");
            var custom = Directory.CreateDirectory(Path.Combine(other, "CustomSkinLoader", "caches"));
            var different = Convert.ToHexStringLower(SHA256.HashData(model));
            File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "assets", "skins", different[..2])).FullName, different), model);
            var swapped = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(texture).Replace(hash, different)));
            File.WriteAllText(Path.Combine(custom.FullName, key), JsonSerializer.Serialize(new { id = uuid, properties = new[] { new { name = "textures", value = swapped } } }));
            Check(ItemImages.FindSkin(null, [folder,other], id) is null, "conflicting profiles used");
            Check(ItemImages.FindSkin(folder, [other], id) == cached, "local profile ignored");
            Check(ItemImages.FindSkin(null, [folder,other], Guid.NewGuid()) is null, "wrong UUID matched");
        });
        test("Skin checksum mismatch and unreadable profile fall back without changing player data", () =>
        {
            Call(new { command = "role-open", world, player = "local" });
            var before = Call(new { command = "role-show" }).GetRawText();
            File.WriteAllBytes(path, icon);
            Check(!Call(inspect).GetProperty("custom").GetBoolean(), "wrong hash accepted");
            File.WriteAllText(Path.Combine(cache,key),"{broken");
            Check(!Call(inspect).GetProperty("custom").GetBoolean(), "corrupt profile accepted");
            Check(before == Call(new { command = "role-show" }).GetRawText(), "preview changed player");
        });
        test("Bedrock preview never reuses Java skin, HUD or equipment resources", () =>
        {
            Call(new { command = "role-open", world = bedrock, player = "~local_player" });
            var look = Call(inspect);
            Check(!look.GetProperty("custom").GetBoolean() && !look.GetProperty("textures").TryGetProperty("icons",out _), "Java resources leaked");
            if (look.GetProperty("armor")[0].ValueKind == JsonValueKind.String)
                Check(look.GetProperty("armor")[0].GetString() == "models/armor/iron_1", "wrong Bedrock armor");
            Check(look.GetProperty("armor")[3].ValueKind == JsonValueKind.Null, "boots were not empty");
        });
    }
}
