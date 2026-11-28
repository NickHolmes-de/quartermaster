namespace Quartermaster.App;

/// <summary>What the tray icon shows of the app's state (docs/app.md "Its States").</summary>
internal enum AppState
{
    /// <summary>The game is not running.</summary>
    Idle,

    /// <summary>The game is running, so the app follows it.</summary>
    Recording,

    /// <summary>The ledger can't be written, which the player can act on (docs/app.md "The Tray Icon").</summary>
    LedgerProblem,
}

/// <summary>
/// The state the tray icon's tooltip shows, with the game's channel while the game runs. The text holds no
/// value from the game or the ledger.
/// </summary>
internal sealed record AppStatus(AppState State, string? Channel = null)
{
    public static AppStatus Idle { get; } = new(AppState.Idle);

    public static AppStatus LedgerProblem { get; } = new(AppState.LedgerProblem);

    /// <summary>The text of the tooltip, which Windows cuts at 127 characters.</summary>
    public string Tooltip => State switch
    {
        AppState.Recording when Channel is { Length: > 0 } channel => $"Quartermaster: recording ({channel})",
        AppState.Recording => "Quartermaster: recording",
        AppState.LedgerProblem => "Quartermaster: the ledger can't be written",
        _ => "Quartermaster: waiting for the game",
    };
}
