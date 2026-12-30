using System.Text.Json;
using System.Text.Json.Serialization;
using fNbt;

namespace PlayerData.Core;

public sealed class BackendException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
}

public enum Edition { Java, Bedrock }
public record WorldInfo(string Name, Edition Edition, string Version, int? DataVersion);
public record PlayerInfo(string Id, string Location, string? Uuid, string? Name = null);
public record HouseLink(string Key, string Name, bool IncludesAir, int? StandingOffset = null);
public record StoredItem(string Id, int Count);
public record ItemFile(string Key, int Stacks);
public record PackageManifest(int SchemaVersion, WorldInfo Source, string PlayerId, DateTimeOffset CreatedAt,
    HouseLink[]? Houses = null, StoredItem? StoredItem = null, string? ResourcePackFolder = null, ItemFile[]? ItemFiles = null);
public record PlayerPackage(PackageManifest Manifest, NbtCompound Player, Dictionary<string, NbtCompound>? Structures = null,
    Dictionary<string, NbtCompound>? ItemData = null)
{
    internal string[] ItemWarnings { get; init; } = [];
}
public record EditOperation(string Op, string[] Path, string? Snbt = null);
public record ImportOptions(string Mode, string[] Sections, string[][]? CustomPaths = null, bool AllowUnregistered = false,
    string[]? Effects = null, bool BackupTarget = false);
public record Change(string Path, string? Before, string? After);
public record ContentCheck(string Kind, string Id, string Status);
public record SlotChange(string Container, int Slot, StoredItem? Before, StoredItem? After);
public record ImportPlan(bool CanApply, string[] Conflicts, string[] Warnings, Change[] Changes, ContentCheck[]? Checks = null,
    SlotChange[]? Slots = null, string[]? IncompatibleAccessories = null);
public record ImportResult(string Output, ImportPlan Plan, string? Backup = null);
public record ContainerView(string Adapter, string Name, string[] Path, int? Capacity, object[] Items);
