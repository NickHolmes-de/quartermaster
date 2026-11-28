using System.Text.Json.Serialization;

namespace Quartermaster.App;

/// <summary>
/// The settings the player or the developer can change (docs/app.md "The Settings"). A setting that is not in
/// the file has its default here.
/// </summary>
internal sealed record Settings
{
    /// <summary>Whether the app starts with Windows; on until the player turns it off.</summary>
    public bool StartWithWindows { get; init; } = true;

    /// <summary>Whether debug lines are logged.</summary>
    public bool Debug { get; init; }

    /// <summary>
    /// The game's folder, as an override for when Windows refuses the process's path
    /// (<see cref="Game.GameInstall.FromSetting"/>); null for none.
    /// </summary>
    public string? GameFolder { get; init; }
}

/// <summary>
/// The settings' JSON, generated at build time so that no reflection is needed under NativeAOT.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
