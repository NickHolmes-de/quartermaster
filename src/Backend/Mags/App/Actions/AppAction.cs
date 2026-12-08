using Mags.Protocol;

namespace Mags.App.Actions;

/// <summary>What becomes of an action when the window that asked for it goes
/// (docs/app-pipe.md "The Actions").</summary>
internal enum WhenWindowGoes
{
    /// <summary>Cancelled, since it needs the player at the window, as a pick of a button or the mute key's test.</summary>
    Cancel,

    /// <summary>Left to run to its end, since the player consented and it leaves its result in place, as the downloads.</summary>
    RunOn,
}

/// <summary>
/// One action the background app runs for the settings window (docs/app-pipe.md "The Actions"): its kind, what becomes
/// of it when the window goes, and its work, which runs off the dispatcher, reports its progress and ends in an outcome.
/// A cancel cancels the token; the work then ends as it can, with <see cref="ActionOutcome.Cancelled"/> or by throwing
/// <see cref="OperationCanceledException"/>.
/// </summary>
internal sealed record AppAction(
    ActionKind Kind,
    WhenWindowGoes WhenWindowGoes,
    Func<IProgress<ActionStep>, CancellationToken, Task<ActionOutcome>> Run);
