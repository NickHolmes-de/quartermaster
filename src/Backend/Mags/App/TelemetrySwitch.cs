using Mags.App.Actions;
using Mags.Game.Telemetry.Setup;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// The Game Telemetry step's action (ADR 0050 "Game Telemetry, the first step", docs/telemetry.md "The Setup Check"):
/// on the player's click alone, the setup adds the lines <c>user.cfg</c> lacks and the user's variable (ADR 0003,
/// GAME-4). With no game folder known it is refused. It runs to its end when the window goes, since it takes a moment
/// and leaves its result in place. What it added is sent before its end, as a count and a flag, and a failure is an
/// outcome from a fixed set, so that no path or value is sent or logged. Called on the dispatcher.
/// </summary>
/// <param name="post">Runs work on the dispatcher, where the setup runs.</param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class TelemetrySwitch(TelemetrySetup setup, ActionRunner runner, Action<Action> post, Action<AppMessage> send, AppLog log)
{
    /// <summary>Checks again, so that the folder is the one there now, then starts the adding, or refuses it when no game folder is known.</summary>
    public void Start()
    {
        setup.Check();
        if (setup.Last is null)
        {
            log.Info($"The action {ActionKind.SwitchOnTelemetry} was refused, since no game folder is found");
            send(new AppMessage.ActionRefused(ActionKind.SwitchOnTelemetry, ActionRefusal.NoGameFolder));
            return;
        }

        runner.Start(new AppAction(ActionKind.SwitchOnTelemetry, WhenWindowGoes.RunOn, (_, token) => RunAsync(token)));
    }

    /// <summary>The adding's result as the action's outcome.</summary>
    public static ActionOutcome Outcome(AddResult result) => result.Failure switch
    {
        null => ActionOutcome.Done,
        AddFailure.NotWritten => ActionOutcome.NotWritten,
        _ => ActionOutcome.Failed,
    };

    /// <summary>
    /// Off the dispatcher: has the setup add on the dispatcher, waits for its result, and sends what it added before
    /// the action's end, which the runner posts after it. Only the app's stop cancels the wait; the writing itself, once
    /// begun, runs to its end. What the ask throws on the dispatcher, as a handler of the setup's change can, is thrown
    /// here, so that the action ends <c>failed</c> and never stays running.
    /// </summary>
    private async Task<ActionOutcome> RunAsync(CancellationToken token)
    {
        var asked = new TaskCompletionSource<Task<AddResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                asked.TrySetResult(setup.Add());
            }
            catch (Exception e)
            {
                asked.TrySetException(e);
            }
        });
        var result = await (await asked.Task.WaitAsync(token)).WaitAsync(token);
        if (result.Failure is null)
        {
            post(() => send(new AppMessage.TelemetryAdded(result.Lines, result.Variable)));
        }

        return Outcome(result);
    }
}
