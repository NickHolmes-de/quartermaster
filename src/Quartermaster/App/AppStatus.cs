namespace Quartermaster.App;

/// <summary>The game is not running.</summary>
internal sealed record Idle;

/// <summary>The game is running, so the app follows it. <paramref name="Channel"/> is the game's channel; null when not known.</summary>
internal sealed record Recording(string? Channel = null);

/// <summary>The ledger can't be written, which the player can act on (docs/app.md "The Tray Icon").</summary>
internal sealed record LedgerProblem;

/// <summary>
/// The state the tray icon's tooltip shows (docs/app.md "Its States"), with the game's channel only while recording.
/// The text holds no value from the game or the ledger.
/// </summary>
internal union AppStatus(Idle, Recording, LedgerProblem)
{
    /// <summary>The text of the tooltip, which Windows cuts at 127 characters.</summary>
    public string Tooltip => this switch
    {
        Recording { Channel: { Length: > 0 } channel } => $"Quartermaster: recording ({channel})",
        Recording => "Quartermaster: recording",
        LedgerProblem => "Quartermaster: the ledger can't be written",
        Idle => "Quartermaster: waiting for the game",
    };
}
