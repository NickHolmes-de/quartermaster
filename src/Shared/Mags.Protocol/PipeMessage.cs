using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// A message on the pipe between the background app and the UI process (ADR 0043, docs/app-pipe.md "The Messages").
/// Each case is a record of its own, named in the JSON by <c>type</c>, so that a case a build does not know is refused
/// rather than misread.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(Refused), "refused")]
[JsonDerivedType(typeof(SettingsState), "settings")]
[JsonDerivedType(typeof(SetCallouts), "setCallouts")]
[JsonDerivedType(typeof(AppState), "appState")]
[JsonDerivedType(typeof(OverlayState), "overlay")]
[JsonDerivedType(typeof(CloseUi), "closeUi")]
public abstract record PipeMessage;

/// <summary>Each side's first message: the protocol's version it speaks.</summary>
public sealed record Hello(int Version) : PipeMessage;

/// <summary>
/// The last message before a side closes the connection, with the reason, which holds no value from a message but the
/// protocol's versions.
/// </summary>
public sealed record Refused(string Reason) : PipeMessage;

/// <summary>
/// From the background app: the settings a window shows, as they were written, sent once a client connects and after
/// each change, whoever made it, so that the window and the tray never disagree.
/// </summary>
public sealed record SettingsState(bool Callouts) : PipeMessage;

/// <summary>
/// From the UI: the player switched the callouts <paramref name="On"/> or off. The background app writes it and answers
/// with a <see cref="SettingsState"/> of what was written.
/// </summary>
public sealed record SetCallouts(bool On) : PipeMessage;

/// <summary>What the background app is doing, as the tray's first line says it (docs/app.md "Its States").</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AppActivity>))]
public enum AppActivity
{
    /// <summary>The game is not running.</summary>
    Waiting,

    /// <summary>The game is running, and the app records it.</summary>
    Recording,

    /// <summary>The ledger can't be written.</summary>
    LedgerProblem,
}

/// <summary>
/// From the background app: the overlay's one reading so far, what the app is doing and, while it records, the game's
/// <paramref name="Channel"/> (<c>LIVE</c>, <c>PTU</c>), null when not known. Sent once a client connects and at each
/// change. It holds no value from the ledger.
/// </summary>
public sealed record AppState(AppActivity Activity, string? Channel) : PipeMessage;

/// <summary>
/// From the background app: whether the overlay is <paramref name="Shown"/>, which the app holds and the tray's
/// "Overlay" switches. Sent once a client connects and after each change.
/// </summary>
public sealed record OverlayState(bool Shown) : PipeMessage;

/// <summary>
/// From the background app: the UI is to close its windows and end, as before an update is applied, so that no UI
/// outlives the app it belongs to (docs/app-install.md "Updates").
/// </summary>
public sealed record CloseUi : PipeMessage;

/// <summary>The messages' JSON, generated at build time so that no reflection is needed under NativeAOT.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PipeMessage))]
internal sealed partial class PipeJsonContext : JsonSerializerContext;
