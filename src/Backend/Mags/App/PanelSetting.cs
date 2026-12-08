using System.Text.Json;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// An overlay panel's entry as the settings file keeps it (docs/app-files.md "The Settings"): the panel's and the corner's
/// names as text, so that a name this build doesn't know, as one a later build wrote or a hand edit mistyped, drops that
/// entry alone as the file is read, rather than making the whole file unreadable and every setting its default.
/// </summary>
internal sealed record PanelSetting
{
    public string? Panel { get; init; }

    public bool Shown { get; init; } = true;

    public string? Corner { get; init; }

    public double X { get; init; }

    public double Y { get; init; }

    /// <summary>The entry the file names; null when it names a panel or a corner this build doesn't know.</summary>
    internal PanelEntry? Entry =>
        Named<PanelName>(Panel) is { } panel && Named<PanelCorner>(Corner) is { } corner ? new PanelEntry(panel, Shown, corner, X, Y) : null;

    /// <summary>The entry as the file keeps it.</summary>
    internal static PanelSetting Of(PanelEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new PanelSetting { Panel = Name(entry.Panel), Shown = entry.Shown, Corner = Name(entry.Corner), X = entry.X, Y = entry.Y };
    }

    /// <summary>The value whose camelCase name is <paramref name="name"/>, as the protocol writes it; null for none.</summary>
    private static T? Named<T>(string? name)
        where T : struct, Enum =>
        Enum.GetValues<T>().Where(value => Name(value) == name).Select(value => (T?)value).FirstOrDefault();

    private static string Name<T>(T value)
        where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
