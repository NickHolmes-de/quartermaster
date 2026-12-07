using System.Text.Json;
using System.Text.Json.Serialization;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// A name from the game as the allow-list sends it (docs/voice-llm.md "Text From the Game"): only <see cref="Of"/> and
/// <see cref="OfShip"/> make one, through <see cref="SpokenText.Name"/> and <see cref="SpokenText.ShipName"/>, so that
/// every name field of the allow-list's records, typed as this, is cleaned of GAME-13's characters and cut at 64
/// characters, and a name field added without the cleaning does not compile. A name field typed as text instead, or
/// any text field the allow-list's test doesn't know, fails that test. It is written to JSON as its text.
/// </summary>
[JsonConverter(typeof(GameNameConverter))]
public sealed class GameName : IEquatable<GameName>
{
    private GameName(string text) => Text = text;

    /// <summary>The name, cleaned and cut.</summary>
    public string Text { get; }

    /// <summary>A name from the game, cleaned and cut (<see cref="SpokenText.Name"/>); null for null.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(fromGame))]
    public static GameName? Of(string? fromGame) => fromGame is null ? null : new GameName(SpokenText.Name(fromGame));

    /// <summary>A ship's class as a name (<see cref="SpokenText.ShipName"/>): <c>DRAK_Cutlass_Black</c> is "Cutlass Black"; null for null.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(shipClass))]
    public static GameName? OfShip(string? shipClass) => shipClass is null ? null : new GameName(SpokenText.ShipName(shipClass));

    /// <summary>
    /// The name's text, so that a name reads where a string is wanted. Never the other way: no string becomes a name
    /// but through <see cref="Of"/> or <see cref="OfShip"/>.
    /// </summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(name))]
    public static implicit operator string?(GameName? name) => name?.Text;

    public bool Equals(GameName? other) => other is not null && string.Equals(Text, other.Text, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as GameName);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Text);

    public override string ToString() => Text;

    public static bool operator ==(GameName? left, GameName? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(GameName? left, GameName? right) => !(left == right);
}

/// <summary>
/// Writes a <see cref="GameName"/> as its text, and reads one through <see cref="GameName.Of"/>, so that a name read
/// back is cleaned and cut again.
/// </summary>
internal sealed class GameNameConverter : JsonConverter<GameName>
{
    public override GameName? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        GameName.Of(reader.GetString());

    public override void Write(Utf8JsonWriter writer, GameName value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStringValue(value.Text);
    }
}
