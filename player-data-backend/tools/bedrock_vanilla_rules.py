"""Generate the Bedrock vanilla item registry from PrismarineJS minecraft-data 3.120.0."""
import argparse
from collections import defaultdict
import json
from pathlib import Path
import textwrap


# Some bundled registry entries are available only when a world enables experiments.
# https://www.minecraft.net/en-us/article/minecraft-bedrock-1-20-80
# https://www.minecraft.net/en-us/article/minecraft-1-21-40-bedrock-changelog
TRICKY_TRIALS = {
    "bogged_spawn_egg", "breeze_spawn_egg", "breeze_rod", "crafter", "heavy_core",
    "mace", "ominous_bottle", "ominous_trial_key", "trial_key", "trial_spawner",
    "vault", "wind_charge", "flow_banner_pattern", "guster_banner_pattern",
    "flow_armor_trim_smithing_template", "bolt_armor_trim_smithing_template",
    "flow_pottery_sherd", "guster_pottery_sherd", "scrape_pottery_sherd",
    "music_disc_creator", "music_disc_creator_music_box", "music_disc_precipice",
}


def enabled_in_release(name, version):
    minor, patch = map(int, version.split(".")[1:])
    if minor == 20:
        if name in {"armadillo_scute", "armadillo_spawn_egg", "wolf_armor"}:
            return patch >= 80
        if (name in TRICKY_TRIALS or "copper_bulb" in name or "copper_grate" in name
                or "copper_door" in name or "copper_trapdoor" in name
                or ("tuff" in name and name != "tuff") or name.endswith("chiseled_copper")):
            return False
    if name == "bundle" or name.endswith("_bundle"):
        return minor > 21 or (minor == 21 and patch >= 40)
    return True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("data", type=Path, help="Path to minecraft-data/data")
    args = parser.parse_args()
    data = args.data
    paths = json.loads((data / "dataPaths.json").read_text(encoding="utf-8"))["bedrock"]
    # These platform-specific patch numbers share the neighboring registry.
    paths.update({"1.20.60": paths["1.20.61"], "1.20.70": paths["1.20.71"],
                  "1.21.40": paths["1.21.42"]})
    versions = sorted((v for v in paths if v.split(".")[1] in {"20", "21", "26"}),
                      key=lambda v: tuple(map(int, v.split("."))))
    if len(versions) > 64:
        raise ValueError("Registry mask supports at most 64 versions")
    groups = defaultdict(list)
    defaults = defaultdict(list)
    for index, version in enumerate(versions):
        registry = {}
        for item in json.loads((data / paths[version]["items"] / "items.json").read_text(encoding="utf-8")):
            name, stack = item["name"], item["stackSize"]
            if not enabled_in_release(name, version):
                continue
            if name in registry and registry[name] != stack:
                raise ValueError(f"Conflicting stack sizes for {version} {name}")
            registry[name] = stack
        for name, stack in registry.items():
            groups[name, stack].append(index)
        # An inventory block can carry the permutation of a placed block. Only
        # omit that compound when it exactly describes this version's default.
        catalog = paths[version]
        if 'blocks' not in catalog or 'blockStates' not in catalog:
            continue
        permutations = json.loads((data / catalog['blockStates'] / 'blockStates.json').read_text(encoding='utf-8'))
        for block in json.loads((data / catalog['blocks'] / 'blocks.json').read_text(encoding='utf-8')):
            pos = block.get('defaultState', -1)
            if block['name'] not in registry or not 0 <= pos < len(permutations):
                continue
            definition = permutations[pos]
            if definition['name'] != block['name'] or not definition['states']:
                continue
            signature = ','.join(f"{k}={v['value']}" for k, v in sorted(definition['states'].items()))
            defaults[block['name'], signature].append(index)

    by_availability = defaultdict(list)
    for (name, stack), indices in sorted(groups.items()):
        mask = sum(1 << index for index in indices)
        by_availability[mask, stack].append(name)

    blocks = []
    for (mask, stack), names in sorted(by_availability.items()):
        blocks.append(f"        Add(result, 0x{mask:X}UL, {stack}, \"\"\"")
        blocks.extend(textwrap.wrap(" ".join(names), width=116, initial_indent=" " * 12,
                                   subsequent_indent=" " * 12, break_long_words=False))
        blocks.append('            """);')

    grouped = defaultdict(list)
    for (name, signature), indices in sorted(defaults.items()):
        grouped[signature, sum(1 << index for index in indices)].append(name)
    rows = []
    for (signature, mask), names in sorted(grouped.items()):
        rows.append(f'        AddDefaults(0x{mask:X}UL, "{signature}", """')
        rows.extend(textwrap.wrap(" ".join(names), width=116, initial_indent=" " * 12,
                                  subsequent_indent=" " * 12, break_long_words=False))
        rows.append('            """);')

    header = '''namespace PlayerData.Core;

// Generated by tools/bedrock_vanilla_rules.py from minecraft-data 3.120.0 (MIT).
// See licenses/minecraft-data.md. Each bit selects one registered game version.
internal static class BedrockVanillaRules
{
    private static readonly Version[] Versions =
    [
'''
    version_rows = "\n".join(f'        new("{version}"),' for version in versions)
    template = '''
    ];

    private sealed record Entry(ulong Versions, int MaxStack);
    private static readonly Dictionary<string, List<Entry>> Items = Build();

    internal static int VersionIndex(string version)
    {
        var parts = version.Split('.');
        if (parts.Length is not (3 or 5) || parts.Any(part => part.Length == 0 || part.Any(c => c is < '0' or > '9'))
            || !Version.TryParse(string.Join(".", parts.Take(3)), out var build)
            || build.Major != 1 || build.Minor is not (20 or 21 or 26))
            return -1;
        // Revisions and platform build numbers use the preceding registry in their series.
        return Array.FindLastIndex(Versions, v => v.Minor == build.Minor && v <= build);
    }

    internal static bool TryStack(int version, string id, out int maxStack)
    {
        maxStack = 0;
        if (version < 0 || !Items.TryGetValue(id, out var entries)) return false;
        var entry = entries.Find(candidate => (candidate.Versions & (1UL << version)) != 0);
        if (entry == null) return false;
        maxStack = entry.MaxStack;
        return true;
    }

    private static readonly Dictionary<(string Id, string State), ulong> Defaults = BuildDefaults();

    internal static bool IsDefault(int version, string id, string state) =>
        version >= 0 && (Defaults.GetValueOrDefault((id, state)) & (1UL << version)) != 0;

    private static Dictionary<(string, string), ulong> BuildDefaults()
    {
        var result = new Dictionary<(string, string), ulong>();
        void AddDefaults(ulong versions, string state, string names)
        {
            foreach (var id in names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                result.Add((id, state), versions);
        }
DEFAULTS
        return result;
    }

    private static Dictionary<string, List<Entry>> Build()
    {
        var result = new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
BLOCKS
        return result;
    }

    private static void Add(Dictionary<string, List<Entry>> result, ulong versions, int stack, string names)
    {
        var entry = new Entry(versions, stack);
        foreach (var name in names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!result.TryGetValue(name, out var entries)) result[name] = entries = [];
            entries.Add(entry);
        }
    }
}
'''
    output = Path(__file__).resolve().parents[1] / "src/PlayerData.Core/BedrockVanillaRules.cs"
    output.write_text(header + version_rows + template.replace("BLOCKS", "\n".join(blocks)).replace("DEFAULTS", "\n".join(rows)), encoding="utf-8")


if __name__ == "__main__":
    main()
