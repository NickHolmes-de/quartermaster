using System.Globalization;
using Quartermaster.App;
using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Reports;
using Quartermaster.Voice.Buttons;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// <c>Quartermaster.exe voice mute-key [--send] [--test]</c>: sets the voice chat's push-to-mute key up for the
/// private mode (docs/voice-listening.md "Muting the Chat"). Without an option it names the action the key is bound to
/// in the game, if any, and offers the next free key of F13 to F24. <c>--send</c> sends the key once, five seconds
/// after it starts, so that Discord can record it; <c>--test</c> holds it for five seconds, so that the player sees
/// Discord's mute icon come on. A key bound in the game is never sent, since it would act in the game.
/// </summary>
internal static class MuteKeyCommand
{
    /// <summary>The keys a mute key may be, in the order they are offered: F13 to F24, which no keyboard has.</summary>
    public static IReadOnlyList<string> Keys { get; } = [.. Enumerable.Range(13, 12).Select(i => string.Create(CultureInfo.InvariantCulture, $"f{i}"))];

    /// <summary>How long <c>--send</c> waits before it sends, and <c>--test</c> holds the key.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Checks the mute key, or sends or holds it. Exits 0 when the key is free (and kept, sent or held), and 1 when it
    /// is bound in the game and no other was taken, can't be sent, or the settings can't be written.
    /// </summary>
    /// <param name="wait">Waits a time; a test passes one that returns at once.</param>
    internal static async Task<int> RunAsync(
        SettingsStore store,
        Func<ActionBindings> bindings,
        IGameKeyboard keyboard,
        Func<TimeSpan, CancellationToken, Task> wait,
        bool send,
        bool test,
        TextReader input,
        TextWriter output,
        CancellationToken cancellation)
    {
        var settings = store.Load();
        var key = settings.MuteKey;
        if (!send && !test)
        {
            return Check(store, bindings(), settings.Buttons, key, input, output);
        }

        if (Problem(bindings(), settings.Buttons, key) is { } problem)
        {
            output.WriteLine($"{problem} So it is not sent: run \"quartermaster voice mute-key\" to pick a free one.");
            return 1;
        }

        var mute = new ChatMute(keyboard, bindings, key);
        if (send)
        {
            output.WriteLine($"{Name(key)} is sent in 5 seconds. In Discord's settings, \"Keybinds\", add the action \"Push to Mute\" and click \"Record Keybind\" now.");
            try
            {
                await wait(Wait, cancellation);
            }
            catch (OperationCanceledException)
            {
                output.WriteLine($"Stopped: {Name(key)} was not sent.");
                return 1;
            }

            if (mute.Down() != ChatMuteOutcome.Sent)
            {
                return Refused(key, output);
            }

            mute.Up();
            output.WriteLine($"{Name(key)} was sent. Save the keybind in Discord, then try it with \"quartermaster voice mute-key --test\".");
        }

        if (test)
        {
            if (mute.Down() != ChatMuteOutcome.Sent)
            {
                return Refused(key, output);
            }

            output.WriteLine($"{Name(key)} is held for 5 seconds: Discord's mute icon should come on, and go off after.");
            // Ctrl+C ends the wait, and the key goes up all the same, so that the chat is never left muted by a key no
            // keyboard has.
            var stopped = false;
            try
            {
                await wait(Wait, cancellation);
            }
            catch (OperationCanceledException)
            {
                stopped = true;
            }
            finally
            {
                mute.Up();
            }

            if (stopped)
            {
                output.WriteLine($"Stopped: {Name(key)} is up again.");
                return 1;
            }

            output.WriteLine($"{Name(key)} is up again. If the icon did not come on, set the keybind up again with --send.");
        }

        return 0;
    }

    /// <summary>
    /// The next key of <see cref="Keys"/> after <paramref name="key"/>, going round, that nothing in the game is bound
    /// to and that is no push-to-talk button; null when every one is taken.
    /// </summary>
    internal static string? NextFree(ActionBindings bindings, PushToTalkButtons buttons, string key)
    {
        var start = Keys.ToList().IndexOf(key);
        for (var i = 1; i <= Keys.Count; i++)
        {
            var candidate = Keys[(start + i + Keys.Count) % Keys.Count];
            if (candidate != key && Problem(bindings, buttons, candidate) is null)
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>A key as the player reads it: <c>F13</c>.</summary>
    internal static string Name(string key) => key.ToUpperInvariant();

    /// <summary>
    /// The action bound to the key, as the player knows it from the game's options, cleaned for the terminal, since it
    /// comes from the game's files (ADR 0008).
    /// </summary>
    internal static string ActionName(BoundAction bound) =>
        ConsoleText.Clean(bound.Action.DisplayName is { Length: > 0 } shown ? shown : $"{bound.Action.ActionMap}/{bound.Action.Name}");

    private static int Check(SettingsStore store, ActionBindings bindings, PushToTalkButtons buttons, string key, TextReader input, TextWriter output)
    {
        if (Problem(bindings, buttons, key) is not { } problem)
        {
            output.WriteLine($"{Name(key)} is the voice chat's mute key, and nothing in the game is bound to it.");
            output.WriteLine("Set it up in Discord with \"quartermaster voice mute-key --send\", and try it with \"--test\".");
            return 0;
        }

        output.WriteLine($"{problem} So a private press opens no microphone.");
        if (NextFree(bindings, buttons, key) is not { } free)
        {
            output.WriteLine("Every key of F13 to F24 is bound in the game or a push-to-talk button: unbind one in the game's options, then run this again.");
            return 1;
        }

        output.Write($"Use {Name(free)}, which nothing in the game is bound to? [Y/n] ");
        // Enter takes the offer; the end of the input, as from a closed pipe, does not.
        if (input.ReadLine()?.Trim() is not ({ Length: 0 } or "y" or "Y" or "yes"))
        {
            output.WriteLine("The mute key is left as it is.");
            return 1;
        }

        if (store.Update(settings => settings with { MuteKey = free }) is null)
        {
            output.WriteLine("The settings can't be written, so the mute key is left as it is.");
            return 1;
        }

        output.WriteLine($"{Name(free)} is the mute key, at once if the app runs. Set it up in Discord with \"quartermaster voice mute-key --send\".");
        return 0;
    }

    /// <summary>
    /// Why the key can't be the mute key, or null when it can: the rule of <see cref="ChatMute.Problem"/>, then
    /// <see cref="PushToTalkButtons.Holding"/>, the pick's rule the other way round.
    /// </summary>
    private static string? Problem(ActionBindings bindings, PushToTalkButtons buttons, string key)
    {
        if (ChatMute.Problem(bindings, key) is { } problem)
        {
            return problem switch
            {
                KeyNotSendable => $"{Name(key)} is not a key the app can send.",
                KeyBoundInGame bound => $"{Name(key)} is bound in the game to {ActionName(bound.Action)}.",
            };
        }

        return buttons.Holding(key) is { } mode
            ? $"{Name(key)} is the {(mode == PushToTalkMode.Private ? "private" : "shared")} push-to-talk button."
            : null;
    }

    private static int Refused(string key, TextWriter output)
    {
        output.WriteLine($"Windows refused to send {Name(key)}, as it does when the chat runs as administrator and the app does not.");
        return 1;
    }
}
