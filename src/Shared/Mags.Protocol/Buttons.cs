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

/// <summary>Writes a <see cref="ButtonMode"/> as its camelCase name, and reads no number.</summary>
internal sealed class ButtonModeConverter() : JsonStringEnumConverter<ButtonMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes a <see cref="ButtonRefusal"/> as its camelCase name, and reads no number.</summary>
internal sealed class ButtonRefusalConverter() : JsonStringEnumConverter<ButtonRefusal>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
