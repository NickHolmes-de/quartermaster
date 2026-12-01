using System.CommandLine;
using System.Globalization;
using Quartermaster.Game;
using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Logging;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// <c>Quartermaster.exe send &lt;action map&gt;/&lt;action&gt; &lt;press&gt;</c>: sends one game action as scan codes
/// through the input queue, five seconds after it starts, so that a binding can be tried in game
/// (docs/bindings.md "Trying a Press"). It is for the developer, and logs to the console, never to the app's
/// log.
/// </summary>
internal static class SendCommand
{
    public const string Name = "send";

    private static readonly TimeSpan Countdown = TimeSpan.FromSeconds(5);

    /// <summary>The command, with its two arguments, for the root command (ADR 0007).</summary>
    public static Command Create()
    {
        var action = new Argument<string>("action") { Description = "The action map and action: spaceship_movement/v_toggle_landing_system." };
        action.Validators.Add(result =>
        {
            if (result.Tokens is [{ Value: var text }] && ParseAction(text) is null)
            {
                result.AddError($"Not an action map and action: '{text}'.");
            }
        });
        var press = new Argument<string>("press") { Description = "tap, double-tap, hold-for=<ms> (a hold for a set time) or hold=<ms> (a hold and its release after that time)." };
        press.Validators.Add(result =>
        {
            if (result.Tokens is [{ Value: var text }] && ParsePress(text) is null)
            {
                result.AddError($"Not a press: '{text}'.");
            }
        });
        var command = new Command(Name, "Send one game action as scan codes, five seconds after it starts, to try a binding in game.")
        {
            action,
            press,
        };
        command.SetAction((parse, _) =>
        {
            var (pressed, heldFor) = ParsePress(parse.GetValue(press)!)!.Value;
            return RunAsync(ParseAction(parse.GetValue(action)!)!.Value, pressed, heldFor);
        });
        return command;
    }

    /// <summary>The action an argument names, <c>map/action</c>; null when it names none.</summary>
    internal static ActionId? ParseAction(string text)
    {
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        return slash <= 0 || slash == text.Length - 1 || text.IndexOf('/', slash + 1) >= 0
            ? null
            : new ActionId(text[..slash], text[(slash + 1)..]);
    }

    /// <summary>The press an argument names, and for a hold how long the command holds it; null when it names none.</summary>
    internal static (Press Press, TimeSpan? HeldFor)? ParsePress(string text) => text switch
    {
        "tap" => (new Tap(), null),
        "double-tap" => (new DoubleTap(), null),
        _ when Milliseconds(text, "hold-for=") is { } time => (new HoldFor(time), null),
        _ when Milliseconds(text, "hold=") is { } time => (new Hold(), time),
        _ => null,
    };

    /// <summary>Exits 0 when the press was sent, and 1 when it was not.</summary>
    private static async Task<int> RunAsync(ActionId action, Press press, TimeSpan? heldFor)
    {
        using var log = new AppLog(Console.Out, TimeProvider.System, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
        {
            DebugEnabled = true,
        };
        var install = new WindowsGameProcess().Find()?.ExecutablePath is { } path ? GameInstall.FromExecutable(path) : null;
        log.Info(install is null
            ? "The game is not running, so its default bindings are used"
            : $"The game runs ({install.Channel}), so the player's bindings are used");

        var bindings = new BindingStore(() => install, DefaultActions.All, log);

        // Ctrl+C cancels the queue rather than ending the process, so that the queue lets go of a key it holds
        // (docs/bindings.md "Sending").
        using var stop = new CancellationTokenSource();
        using var ctrlC = CtrlC.OnConsole(stop);

        // Scan codes only, never through the telemetry service, since it tries a binding.
        var queue = new InputQueue(
            new WindowsGameKeyboard(),
            () => bindings.Current,
            service: null,
            Task.Delay,
            work => work(),
            (sentAction, _) => log.Info($"Sent {sentAction.ActionMap}/{sentAction.Name}"),
            TimeProvider.System,
            log);
        var running = queue.RunAsync(stop.Token);

        log.Info(string.Create(CultureInfo.InvariantCulture, $"Sending {action.ActionMap}/{action.Name} in {Countdown.TotalSeconds:0} s: switch to the game"));
        try
        {
            await Task.Delay(Countdown, stop.Token);

            var result = new TaskCompletionSource<bool>();
            if (heldFor is { } holdTime)
            {
                var held = queue.Hold(action, result.SetResult);
                if (await result.Task.WaitAsync(stop.Token))
                {
                    await Task.Delay(holdTime, stop.Token);
                }

                held.Release();
            }
            else
            {
                queue.Send(action, press, result.SetResult);
            }

            var sent = await result.Task.WaitAsync(stop.Token);
            queue.Complete();
            await running;
            return sent ? 0 : 1;
        }
        catch (OperationCanceledException)
        {
            // The queue was cancelled with the rest, and lets go of every key it holds as its loop ends.
            await stop.CancelAsync();
            try
            {
                await running;
            }
            catch (OperationCanceledException)
            {
            }

            log.Info("Stopped by Ctrl+C, with every key up");
            return 1;
        }
    }

    private static TimeSpan? Milliseconds(string text, string prefix) =>
        text.StartsWith(prefix, StringComparison.Ordinal)
        && int.TryParse(text.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds)
            ? TimeSpan.FromMilliseconds(milliseconds)
            : null;
}
