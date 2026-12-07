using Mags.Protocol;

namespace MagsUI;

/// <summary>
/// How the background app started the UI (docs/app.md "The UI Executable"): for the overlay alone
/// (<see cref="Contract.OverlayArgument"/>), or with its window at a page (<see cref="Contract.PageArgument"/>) and
/// not activated (<see cref="Contract.NoActivateArgument"/>).
/// </summary>
/// <param name="OverlayOnly">Started for the overlay alone, with no window.</param>
/// <param name="Page">The page the window opens at; null for the overview, or for a name no page has.</param>
/// <param name="Activate">Whether the window is activated as it opens; not while the game has the focus (GAME-20).</param>
internal sealed record UiStart(bool OverlayOnly, SettingsPage? Page, bool Activate)
{
    /// <summary>Reads the command line; an argument it does not know is ignored.</summary>
    public static UiStart Parse(IReadOnlyList<string> args)
    {
        SettingsPage? page = null;
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (args[i] == Contract.PageArgument)
            {
                page = SettingsPageNames.Find(args[i + 1]);
            }
        }

        return new UiStart(
            OverlayOnly: args.Contains(Contract.OverlayArgument, StringComparer.Ordinal),
            Page: page,
            Activate: !args.Contains(Contract.NoActivateArgument, StringComparer.Ordinal));
    }
}
