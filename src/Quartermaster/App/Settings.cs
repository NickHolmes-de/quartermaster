using System.Text.Json.Serialization;
using Quartermaster.Voice.Buttons;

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

    /// <summary>Whether voice is on (docs/voice.md "Switching Voice On and Off"); off until the player first switches it on.</summary>
    public bool Voice { get; init; }

    /// <summary>The private mode's push-to-talk button; null while none is picked.</summary>
    public PushToTalkButton? PrivateButton { get; init; }

    /// <summary>The shared mode's push-to-talk button; null while none is picked.</summary>
    public PushToTalkButton? SharedButton { get; init; }

    /// <summary>The voice chat's push-to-mute key, by the game's name for it (docs/voice.md "Muting the Chat").</summary>
    public string MuteKey { get; init; } = "f13";

    /// <summary>Whether the callouts play while voice is on (docs/voice.md "Silencing"); on until the player switches them off.</summary>
    public bool Callouts { get; init; } = true;

    /// <summary>Whether the debriefs are given while voice is on (docs/voice.md "Silencing"); on until the player switches them off.</summary>
    public bool Debriefs { get; init; } = true;

    /// <summary>The push-to-talk buttons picked.</summary>
    [JsonIgnore]
    public PushToTalkButtons Buttons => new(PrivateButton, SharedButton);

    /// <summary>The settings with <paramref name="button"/> as the mode's button; null forgets it.</summary>
    public Settings WithButton(PushToTalkMode mode, PushToTalkButton? button) =>
        mode == PushToTalkMode.Private ? this with { PrivateButton = button } : this with { SharedButton = button };

    /// <summary>The mode's button; null while none is picked.</summary>
    public PushToTalkButton? Button(PushToTalkMode mode) => mode == PushToTalkMode.Private ? PrivateButton : SharedButton;
}

/// <summary>
/// The settings' JSON, generated at build time so that no reflection is needed under NativeAOT.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
