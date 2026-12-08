using Mags.App.Actions;
using Mags.ConsoleCommands;
using Mags.Game.Bindings;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Protocol;
using Mags.Voice.Buttons;

namespace Mags.App;

/// <summary>
/// Key Bindings' picks of a push-to-talk button in the background app (ADR 0047 "Picking a push-to-talk button", docs/voice-listening.md
/// "Picking a Button"): a pick is an action, cancelled when the window goes, that runs only while a window of the UI's
/// process is in front and takes a press only while one still is (DATA-26). Push-to-talk stops reading the buttons for
/// it, since Raw Input is registered once per process, and the app starts it again once the pick ends. The refusals
/// and the warning are <c>voice pick</c>'s. The button's name is sent only to the window that asked, and never logged.
/// Every member is called on the dispatcher.
/// </summary>
/// <param name="pause">
/// Off the dispatcher: stops push-to-talk's reading for the pick; whether it was reading, or null when voice is
/// released, as the app stops, when the pick ends at once.
/// </param>
/// <param name="resume">Off the dispatcher, as the pick ends: whether push-to-talk was asked to start meanwhile.</param>
/// <param name="ended">
/// On the dispatcher, before the action's end is sent: the pick ended, with whether push-to-talk is to start again, and
/// the settings it wrote, if it kept a button.
/// </param>
/// <param name="inFront">Whether a window of the process given is the foreground window.</param>
/// <param name="post">Posts an item to the dispatcher, which does nothing once the app stops.</param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class ButtonPicks(
    IButtonPicker picker,
    SettingsStore store,
    Func<ActionBindings> bindings,
    ActionRunner runner,
    Func<bool?> pause,
    Func<bool> resume,
    Action<bool, Settings?> ended,
    Func<int, bool> inFront,
    Action<Action> post,
    Action<AppMessage> send,
    AppLog log)
{
    // The window's connection, counted, so that a press heard reaches only the window that asked.
    private int _connection;

    // Set on the dispatcher, read by the tray's menu too.
    private volatile bool _picking;

    // Each mode's button with its name, kept while the button is the same, so that the settings sent to the window
    // don't open a controller's device each time.
    private (PushToTalkButton Button, string Name)? _privateName;
    private (PushToTalkButton Button, string Name)? _sharedName;

    /// <summary>
    /// Whether a pick runs, from its start to its <c>ended</c>, during which push-to-talk is not started; any thread.
    /// </summary>
    public bool Picking => _picking;

    /// <summary>A window connected, or the one connected went.</summary>
    public void ConnectionChanged() => _connection++;

    /// <summary>
    /// Starts a pick of <paramref name="mode"/>'s button for the client <paramref name="client"/>, the connected UI's
    /// process: refused while none of its windows is in front, or while another action runs.
    /// </summary>
    public void Pick(ButtonMode mode, int? client)
    {
        if (client is not { } process || !inFront(process))
        {
            log.Info("A pick of a push-to-talk button was refused, since the settings window is not in front");
            send(new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.WindowNotInFront));
            return;
        }

        // Set only by a pick that starts, so that one refused since another runs leaves the first's flag.
        var connection = _connection;
        if (runner.Start(new AppAction(
            ActionKind.PickButton,
            WhenWindowGoes.Cancel,
            (_, token) => PickAsync(mode, process, connection, token))) is not null)
        {
            _picking = true;
        }
    }

    /// <summary>Forgets <paramref name="mode"/>'s button, as <c>voice clear</c> does; the settings written, or null when they can't be.</summary>
    public Settings? Clear(ButtonMode mode)
    {
        if (store.Update(settings => settings.WithButton(Mode(mode), null)) is { } changed)
        {
            log.Info($"The {Text(mode)} push-to-talk button was cleared");
            return changed;
        }

        log.Warning($"The {Text(mode)} push-to-talk button was not cleared, since the settings can't be written");
        return null;
    }

    /// <summary>
    /// The names of <paramref name="buttons"/>' picked buttons, as the window shows them: each worked out once while
    /// the button stays the same.
    /// </summary>
    public (string? Private, string? Shared) Names(PushToTalkButtons buttons) =>
        (Name(buttons.Private, ref _privateName), Name(buttons.Shared, ref _sharedName));

    private string? Name(PushToTalkButton? button, ref (PushToTalkButton Button, string Name)? held)
    {
        if (button is not { } picked)
        {
            held = null;
            return null;
        }

        if (held is not { } known || !Equals(known.Button, picked))
        {
            known = (picked, picker.Name(picked));
            held = known;
        }

        return known.Name;
    }

    /// <summary>Off the dispatcher: pauses push-to-talk, waits for the press, and keeps it or refuses it.</summary>
    private async Task<ActionOutcome> PickAsync(ButtonMode mode, int process, int connection, CancellationToken token)
    {
        var restart = false;
        Settings? kept = null;
        try
        {
            if (pause() is not { } reading)
            {
                return ActionOutcome.Cancelled;
            }

            restart = reading;
            if (await picker.PickAsync(VoiceCommand.Wait, () => inFront(process), token) is not { } picked)
            {
                log.Info($"No {Text(mode)} push-to-talk button was picked, since nothing was pressed in time");
                return ActionOutcome.NothingPressed;
            }

            var settings = store.Load();
            if (settings.Buttons.Clash(Mode(mode), picked.Button, settings.MuteKey) is { } clash)
            {
                var refusal = clash switch
                {
                    OtherModesButton => ButtonRefusal.OtherModesButton,
                    TheMuteKey => ButtonRefusal.MuteKey,
                };
                log.Info($"The button pressed was not kept as the {Text(mode)} push-to-talk button, since it is {Said(refusal)}");
                Heard(connection, new AppMessage.ButtonHeard(mode, picked.Name, refusal, null));
                return ActionOutcome.Refused;
            }

            var boundTo = picked.Button is KeyButton key && GameKeys.BoundTo(bindings(), key.ScanCode, key.Extended) is { } bound
                ? MuteKeyCommand.ActionName(bound)
                : null;
            if (store.Update(current => current.WithButton(Mode(mode), picked.Button)) is not { } changed)
            {
                log.Warning($"The {Text(mode)} push-to-talk button picked was not kept, since the settings can't be written");
                return ActionOutcome.Failed;
            }

            kept = changed;

            // The first button starts a push-to-talk that had none to read.
            restart |= !settings.Buttons.Picked().Any();
            log.Info($"The {Text(mode)} push-to-talk button was picked{(boundTo is null ? "" : ", a key bound in the game")}");
            Heard(connection, new AppMessage.ButtonHeard(mode, picked.Name, null, boundTo));
            return ActionOutcome.Done;
        }
        finally
        {
            restart |= resume();
            post(() =>
            {
                _picking = false;
                ended(restart, kept);
            });
        }
    }

    /// <summary>Sends the press heard to the window, unless the one that asked has gone meanwhile (DATA-26).</summary>
    private void Heard(int connection, AppMessage.ButtonHeard heard) => post(() =>
    {
        if (connection == _connection)
        {
            send(heard);
        }
    });

    private static PushToTalkMode Mode(ButtonMode mode) => mode == ButtonMode.Shared ? PushToTalkMode.Shared : PushToTalkMode.Private;

    private static string Text(ButtonMode mode) => mode == ButtonMode.Shared ? "shared" : "private";

    private static string Said(ButtonRefusal refusal) => refusal switch
    {
        ButtonRefusal.OtherModesButton => "the other mode's button",
        _ => "the voice chat's mute key",
    };
}
