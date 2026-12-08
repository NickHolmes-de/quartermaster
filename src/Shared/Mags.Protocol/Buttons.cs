using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// A push-to-talk mode, whose button the Push-to-Talk page picks or clears (docs/voice-listening.md "The Two Modes"),
/// written as its camelCase name.
/// </summary>
[JsonConverter(typeof(ButtonModeConverter))]
public enum ButtonMode
{
    /// <summary>The button that mutes the voice chat while it is held.</summary>
    Private,

    /// <summary>The button that leaves the voice chat open.</summary>
    Shared,
}

/// <summary>Why the button pressed in a pick was not kept: <c>voice pick</c>'s refusals, a fixed set.</summary>
[JsonConverter(typeof(ButtonRefusalConverter))]
public enum ButtonRefusal
{
    /// <summary>It is the other mode's button already, and the same button can't be both.</summary>
    OtherModesButton,

    /// <summary>It is the voice chat's mute key.</summary>
    MuteKey,
}

/// <summary>What makes a key unusable as the voice chat's mute key: <c>voice mute-key</c>'s reasons, a fixed set.</summary>
[JsonConverter(typeof(MuteKeyRefusalConverter))]
public enum MuteKeyRefusal
{
    /// <summary>It is not a key the app can send.</summary>
    NotSendable,

    /// <summary>An action in the game is bound to it, so holding it would act in the game.</summary>
    BoundInGame,

    /// <summary>It is a picked push-to-talk button.</summary>
    PushToTalkButton,
}

/// <summary>
/// One of F13 to F24 offered as the mute key (docs/voice-listening.md "Muting the Chat"): its <paramref name="Key"/>,
/// as the game names it (<c>f13</c>), and what makes it unusable, if anything.
/// </summary>
/// <param name="Refusal">Why it can't be the mute key; null when it can.</param>
/// <param name="BoundTo">The game's action bound to it, cleaned, for <see cref="MuteKeyRefusal.BoundInGame"/>; else null.</param>
/// <param name="Button">The mode whose button it is, for <see cref="MuteKeyRefusal.PushToTalkButton"/>; else null.</param>
public sealed record MuteKeyOption(string Key, MuteKeyRefusal? Refusal, string? BoundTo, ButtonMode? Button);

/// <summary>Writes a <see cref="MuteKeyRefusal"/> as its camelCase name, and reads no number.</summary>
internal sealed class MuteKeyRefusalConverter() : JsonStringEnumConverter<MuteKeyRefusal>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes a <see cref="ButtonMode"/> as its camelCase name, and reads no number.</summary>
internal sealed class ButtonModeConverter() : JsonStringEnumConverter<ButtonMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes a <see cref="ButtonRefusal"/> as its camelCase name, and reads no number.</summary>
internal sealed class ButtonRefusalConverter() : JsonStringEnumConverter<ButtonRefusal>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
