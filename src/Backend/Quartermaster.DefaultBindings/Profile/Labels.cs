using Quartermaster.GameData.Extraction;

namespace Quartermaster.DefaultBindings.Profile;

/// <summary>
/// The English text the profile's references name (docs/bindings.md "The Archive"), read through GameData's
/// <see cref="GlobalIni"/>, the one parser of <c>global.ini</c>, so that only the texts asked for are decoded.
/// </summary>
internal sealed class Labels
{
    private readonly GlobalIni? _text;

    private Labels(GlobalIni? text) => _text = text;

    /// <summary>
    /// No text at all, so that every reference resolves to nothing.
    /// </summary>
    public static Labels Empty { get; } = new(null);

    /// <summary>
    /// The text of an <c>.ini</c> file of <c>key=value</c> lines, in UTF-8, as <see cref="GlobalIni.Parse"/> reads it.
    /// </summary>
    public static Labels Parse(byte[] utf8) => new(GlobalIni.Parse(utf8));

    /// <summary>
    /// The text a profile's reference names: <c>@ui_CIEject</c> gives <c>Eject</c>. A reference the file does
    /// not hold, and no reference, give an empty text; a value that is no reference is itself.
    /// </summary>
    public string Resolve(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return "";
        }

        if (!reference.StartsWith('@'))
        {
            return reference.Trim();
        }

        return _text?.Value(reference.AsSpan(1)) ?? "";
    }
}
