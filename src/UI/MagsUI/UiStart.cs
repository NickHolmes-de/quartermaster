using Mags.Protocol;

namespace MagsUI;

/// <summary>
/// How the background app started the UI (docs/app.md "The UI Executable"): for the overlay alone
/// (<see cref="Contract.OverlayArgument"/>), or with its window at a page (<see cref="Contract.PageArgument"/>) and its
/// section (<see cref="Contract.SectionArgument"/>), or with the report window in place of it
/// (<see cref="Contract.ReportArgument"/>), at its unplaced entries' page (<see cref="Contract.UnplacedArgument"/>), and
/// not activated (<see cref="Contract.NoActivateArgument"/>).
/// </summary>
/// <param name="OverlayOnly">Started for the overlay alone, with no window.</param>
/// <param name="Page">The page the window opens at; null for the opening page the setup chooses, or for a name no page has.</param>
/// <param name="Section">The page's section it opens at; null for its top, or for a name no section has.</param>
/// <param name="Activate">Whether the window is activated as it opens; not while the game has the focus (GAME-20).</param>
/// <param name="Report">Started for the report window, which opens in place of the settings window.</param>
/// <param name="Unplaced">The report window opens at its unplaced entries' page; only with <paramref name="Report"/>.</param>
internal sealed record UiStart(bool OverlayOnly, SettingsPage? Page, KeySection? Section, bool Activate, bool Report = false, bool Unplaced = false)
{
    /// <summary>Reads the command line; an argument it does not know is ignored.</summary>
    public static UiStart Parse(IReadOnlyList<string> args)
    {
        SettingsPage? page = null;
        KeySection? section = null;
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (args[i] == Contract.PageArgument)
            {
                page = SettingsPageNames.Find(args[i + 1]);
            }
            else if (args[i] == Contract.SectionArgument)
            {
                section = SettingsPageNames.FindSection(args[i + 1]);
            }
        }

        return new UiStart(
            OverlayOnly: args.Contains(Contract.OverlayArgument, StringComparer.Ordinal),
            Page: page,
            Section: page is null ? null : section,
            Activate: !args.Contains(Contract.NoActivateArgument, StringComparer.Ordinal),
            Report: args.Contains(Contract.ReportArgument, StringComparer.Ordinal),
            Unplaced: args.Contains(Contract.ReportArgument, StringComparer.Ordinal) && args.Contains(Contract.UnplacedArgument, StringComparer.Ordinal));
    }
}
