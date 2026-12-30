using fNbt;

namespace PlayerData.Core;

public static class Containers
{
    public static readonly string[] CuriosPath = ["ForgeCaps", "curios:inventory"];
    public static readonly string[] TrinketsPath = ["cardinal_components", "trinkets:trinkets"];

    public static ContainerView[] Describe(NbtCompound player, WorldInfo world, PlayerPackage? package = null)
    {
        var result = new List<ContainerView>();
        foreach (var key in new[] { "Inventory", "Armor", "Offhand", "Mainhand", "EnderItems", "EnderChestInventory" })
            if (player[key] is NbtList items) result.Add(View("vanilla", key, [key], items, key == "Inventory" ? 36 : null));

        if (world.Edition == Edition.Java && world.DataVersion is 3465 or 3955)
        {
            var modern = world.DataVersion == 3955;
            string[] curios = modern ? ["neoforge:attachments", "curios:inventory"] : CuriosPath;
            if (NbtData.At(player, [.. curios, "Curios"]) is NbtList slots)
                for (var i = 0; i < slots.Count; i++)
                    if (slots[i] is NbtCompound slot)
                        foreach (var kind in new[] { "Stacks", "Cosmetics" })
                        {
                            string[] path = [.. curios, "Curios", NbtData.Index(i), "StacksHandler", kind, "Items"];
                            if (NbtData.At(player, path) is NbtList items)
                                result.Add(View(modern ? "curios-1.21.1" : "curios-1.20.1", (NbtData.Text(slot["Identifier"]) ?? "?") + "/" + kind, path, items,
                                    (int?)NbtData.Number(NbtData.At(player, [.. path[..^1], "Size"]))));
                        }
            if (!modern && NbtData.At(player, TrinketsPath) is NbtCompound groups)
                foreach (var group in groups.OfType<NbtCompound>())
                    foreach (var slot in group.OfType<NbtCompound>())
                        if (slot["Items"] is NbtList items)
                            result.Add(View("trinkets-1.20.1", group.Name + "/" + slot.Name,
                                [.. TrinketsPath, group.Name!, slot.Name!, "Items"], items, items.Count));
        }
        return result.ToArray();

        ContainerView View(string adapter, string name, string[] path, NbtList items, int? capacity)
            => new(adapter, name, path, capacity, items.Select((item, index) => (object)new
            {
                index, slot = item is NbtCompound c ? NbtData.Number(c["Slot"]) ?? index : index,
                id = item is NbtCompound d ? NbtData.Text(d["id"]) ?? NbtData.Text(d["Name"]) : null,
                count = item is NbtCompound e ? NbtData.Number(e["count"]) ?? NbtData.Number(e["Count"]) : null,
                path = path.Append(NbtData.Index(index)).ToArray(), data = NbtData.View(item),
                contents = package is not null && JavaItemData.Supported(world) ? JavaItemData.Describe(package, item) : null
            }).ToArray());
    }
}
