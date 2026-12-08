using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// The overlay panels' entries the settings hold (docs/overlay.md "Placing a Panel"): which are kept and sent, and the
/// settings with one changed. An entry is kept only when it is valid (LOCAL-16), and only the first for each panel, so
/// that a file edited by hand can't put a panel off the monitor's shares or in two places.
/// </summary>
internal static class OverlayPanels
{
    /// <summary>The entries <paramref name="settings"/> hold that are kept: each valid, the first for each panel.</summary>
    public static IReadOnlyList<PanelEntry> Kept(Settings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.OverlayPanels is { } entries
            ? [.. entries.Where(entry => entry is not null && entry.IsValid()).DistinctBy(entry => entry.Panel)]
            : [];
    }

    /// <summary>The message of the entries <paramref name="settings"/> hold that are kept.</summary>
    public static AppMessage.PanelsState Message(Settings settings) => new(Kept(settings));

    /// <summary>
    /// <paramref name="settings"/> with <paramref name="entry"/> in place of the panel's entry, or added after the others;
    /// entries not kept are dropped.
    /// </summary>
    public static Settings With(Settings settings, PanelEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var kept = Kept(settings).Where(held => held.Panel != entry.Panel);
        return settings with { OverlayPanels = [.. kept, entry] };
    }

    /// <summary>Whether two lists hold the same entries in the same order, since a list compares by reference.</summary>
    public static bool Same(IReadOnlyList<PanelEntry> first, IReadOnlyList<PanelEntry> second) =>
        first.SequenceEqual(second);
}
