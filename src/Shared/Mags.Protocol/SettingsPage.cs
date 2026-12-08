using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// A page of the settings window, in ADR 0050's order (docs/app.md "The UI Executable"): the overview, Status, the
/// setup's steps in the first start's order, then Phrases and General. Written as its camelCase name, in a message and after
/// <see cref="Contract.PageArgument"/>.
/// </summary>
[JsonConverter(typeof(SettingsPageConverter))]
public enum SettingsPage
{
    /// <summary>Setting Up, the overview: each step with its state.</summary>
    SettingUp,

    /// <summary>Status: the link, the game, telemetry, what the build offers, voice, the ledger and the setup left.</summary>
    Status,

    /// <summary>The game's telemetry service, switched on at the player's click.</summary>
    GameTelemetry,

    /// <summary>The voice's files and their downloads.</summary>
    VoiceFiles,

    /// <summary>The push-to-talk buttons.</summary>
    PushToTalk,

    /// <summary>The voice chat's mute key.</summary>
    VoiceChat,

    /// <summary>The clips, the test speech, the playback device, and the callouts and the debriefs.</summary>
    Speaking,

    /// <summary>The Anthropic key.</summary>
    AnthropicKey,

    /// <summary>The store of places.</summary>
    GameData,

    /// <summary>The overlay's hotkey.</summary>
    Overlay,

    /// <summary>The fixed phrases whose action has no keyboard binding.</summary>
    Phrases,

    /// <summary>Start with Windows, and the game's folder.</summary>
    General,
}

/// <summary>A page's name, as a message and the UI's command line write it.</summary>
public static class SettingsPageNames
{
    extension(SettingsPage page)
    {
        /// <summary>The page's camelCase name, as <c>voiceFiles</c>.</summary>
        public string Name => JsonNamingPolicy.CamelCase.ConvertName(page.ToString());
    }

    /// <summary>The page named <paramref name="name"/>, matched exactly; null for none.</summary>
    public static SettingsPage? Find(string? name) =>
        Enum.GetValues<SettingsPage>().Select(page => (SettingsPage?)page).FirstOrDefault(page => page!.Value.Name == name);
}

/// <summary>Writes a <see cref="SettingsPage"/> as its camelCase name, and reads no number.</summary>
internal sealed class SettingsPageConverter() : JsonStringEnumConverter<SettingsPage>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
