using Mags.Protocol;

namespace MagsUI.Overlay;

/// <summary>The overlay's modes a panel shows in (docs/overlay.md "The Modes").</summary>
[Flags]
internal enum PanelModes
{
    /// <summary>Shows in neither mode.</summary>
    None = 0,

    /// <summary>Shows over the game, letting every click through.</summary>
    AlwaysOn = 1,

    /// <summary>Shows in the mode the overlay's hotkey opens.</summary>
    Interactive = 2,
}

/// <summary>
/// A block of the overlay with one job, drawn in a window of its own (docs/overlay.md "The Panels"). A closed hierarchy,
/// so that a panel added fails the build until it has its view (<see cref="PanelWindow"/>), the modes it shows in and
/// its default place.
/// </summary>
internal closed record OverlayPanel
{
    /// <summary>Every panel, in the order their windows are made.</summary>
    public static IReadOnlyList<OverlayPanel> All { get; } = [new Status(), new Voice(), new Conversation(), new Hydrogen(), new TripFuel(), new Earnings()];

    /// <summary>
    /// The modes the panel shows in; in the always-on mode, each only while it has something to show, the status panel
    /// only while the ledger can't be written (docs/overlay.md "The Panels").
    /// </summary>
    public PanelModes Modes => this switch
    {
        Status or Voice or Hydrogen or TripFuel or Earnings => PanelModes.AlwaysOn | PanelModes.Interactive,
        Conversation => PanelModes.Interactive,
    };

    /// <summary>The protocol's name for the panel, which its entry in the settings is held by.</summary>
    public PanelName Name => this switch
    {
        Status => PanelName.Status,
        Voice => PanelName.Voice,
        Conversation => PanelName.Conversation,
        Hydrogen => PanelName.Hydrogen,
        TripFuel => PanelName.TripFuel,
        Earnings => PanelName.Earnings,
    };

    /// <summary>Whether the player can switch the panel off for the always-on mode: each that shows in it can.</summary>
    public bool Switchable => Modes.HasFlag(PanelModes.AlwaysOn);

    /// <summary>The title its frame shows in the interactive mode.</summary>
    public string Title => this switch
    {
        Status => "Status",
        Voice => "Voice",
        Conversation => "Conversation",
        Hydrogen => "Hydrogen",
        TripFuel => "Trip fuel",
        Earnings => "Earnings",
    };

    /// <summary>Where the panel is until the player moves it (docs/overlay.md "Placing a Panel").</summary>
    public PanelPlace DefaultPlace => this switch
    {
        // The top left, 24 pixels in from a 1920 by 1080 working area, as the placeholder was.
        Status => new PanelPlace(PanelCorner.TopLeft, X: 0.0125, Y: 0.0222),

        // Below the status panel, halfway down, so that the two read as one column with room for the status panel's every
        // line in the interactive mode, about 300 pixels at 100 % and 450 at 150 % scaling, which ends at 475 pixels on a
        // 1920 by 1080 working area, above the 540 the voice panel begins at.
        Voice => new PanelPlace(PanelCorner.TopLeft, X: 0.0125, Y: 0.5),

        // In the middle: a panel 480 wide begins 720 pixels in on a 1920 by 1080 working area, a quarter of the way down.
        Conversation => new PanelPlace(PanelCorner.TopLeft, X: 0.375, Y: 0.25),

        // The readings in a column at the top right, 24 pixels in on a 1920 by 1080 working area: hydrogen, one line,
        // then trip fuel from 86 pixels down, up to two kinds of a warning and a line that wraps once, about 140 pixels,
        // then earnings from 270 pixels down, below the trip fuel panel at its tallest.
        Hydrogen => new PanelPlace(PanelCorner.TopRight, X: 0.0125, Y: 0.0222),
        TripFuel => new PanelPlace(PanelCorner.TopRight, X: 0.0125, Y: 0.08),
        Earnings => new PanelPlace(PanelCorner.TopRight, X: 0.0125, Y: 0.25),
    };

    /// <summary>The app's state, and in the interactive mode what the Status page shows (docs/overlay.md "The Status Panel").</summary>
    public sealed record Status : OverlayPanel;

    /// <summary>What voice heard and said, as it happens (docs/overlay.md "The Voice Panel").</summary>
    public sealed record Voice : OverlayPanel;

    /// <summary>
    /// The history to scroll back through and a field for a typed question, in the interactive mode only
    /// (docs/overlay.md "The Conversation Panel and Typed Questions").
    /// </summary>
    public sealed record Conversation : OverlayPanel;

    /// <summary>The minutes of hydrogen left at this burn (docs/overlay.md "Hydrogen").</summary>
    public sealed record Hydrogen : OverlayPanel;

    /// <summary>The fuel the next leg usually takes, against the tank (docs/overlay.md "Trip Fuel").</summary>
    public sealed record TripFuel : OverlayPanel;

    /// <summary>This session's aUEC per hour, the open run's costs and the last run's result (docs/overlay.md "Earnings").</summary>
    public sealed record Earnings : OverlayPanel;
}
