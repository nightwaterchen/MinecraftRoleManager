namespace PlayerData.Core;

// A withdrawal stays outside the visible vault until its draft is saved or discarded.
// Track logical slots, never sparse NBT list indices, and never tag the player's items.
internal sealed class VaultWithdrawals
{
    private const string Suffix = ".pending";
    private readonly Dictionary<(string Container, int Slot), FileStream> held = [];

    internal static void Recover(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var path in Directory.EnumerateFiles(folder, "*.mcitem" + Suffix))
        {
            // On Windows a running draft holds the pending file exclusively. An
            // interrupted process leaves a regular, recoverable .mcitem here.
            try { File.Move(path, path[..^Suffix.Length]); }
            catch (IOException e) when ((e.HResult & 0xffff) is 32 or 33) { }
        }
    }

    internal void Take(string original, (string, int) to, PlayerPackage? displaced, string? output)
    {
        var pending = original + Suffix;
        File.Move(original, pending);
        FileStream? handle = null;
        try
        {
            handle = File.Open(pending, FileMode.Open, FileAccess.Read, FileShare.None);
            if (displaced is not null) PackageStore.Save(displaced, output!);
            // A previous withdrawal in this slot is now stored in the vault.
            Consume(to);
            held.Add(to, handle);
        }
        catch
        {
            handle?.Dispose();
            File.Move(pending, original);
            throw;
        }
    }

    internal void Swap((string, int) from, (string, int) to)
    {
        if (from == to) return;
        held.Remove(from, out var first);
        held.Remove(to, out var second);
        if (first is not null) held[to] = first;
        if (second is not null) held[from] = second;
    }

    internal void Consume((string, int) slot)
    {
        if (!held.Remove(slot, out var file)) return;
        file.Dispose();
        File.Delete(file.Name);
    }

    internal void Commit(PlayerPackage? draft = null, string[]? sections = null)
    {
        var containers = draft is null || held.Count == 0 ? [] : Containers.Describe(draft.Player, draft.Manifest.Source);
        foreach (var key in held.Keys.ToArray())
        {
            var section = key.Container switch
            {
                "Inventory" when key.Slot < 36 => "inventory",
                "EnderItems" or "EnderChestInventory" => "enderChest",
                "Inventory" or "Armor" or "Offhand" => "equipment",
                _ => containers.FirstOrDefault(c => c.Name == key.Container)?.Adapter.Split('-')[0]
            };
            if (sections is null || section is not null && sections.Contains(section)) Consume(key);
        }
    }

    internal void Restore()
    {
        foreach (var file in held.Values)
        {
            file.Dispose();
            File.Move(file.Name, file.Name[..^Suffix.Length]);
        }
        held.Clear();
    }
}
