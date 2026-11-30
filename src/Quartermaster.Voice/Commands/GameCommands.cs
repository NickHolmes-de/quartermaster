using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Voice.Commands;

/// <summary>The game as a spoken command reaches it, so that a test stands in for the input queue and the detection.</summary>
public interface IGameCommands
{
    /// <summary>Whether the game runs, so that a command can reach it.</summary>
    bool GameRunning { get; }

    /// <summary>
    /// Queues one press of the command's action; <paramref name="done"/> is called on the dispatcher with whether it
    /// was sent, or why not.
    /// </summary>
    void Send(FixedPhrase command, Action<SendOutcome> done);
}

/// <summary>
/// Sends a command as one press of its action through the input queue (docs/voice.md "Carrying Out a Command",
/// GAME-15): through the telemetry service where it takes the action, and otherwise as scan codes from the player's
/// bindings, with the focus checked before each key down (GAME-12).
/// </summary>
/// <param name="bindings">The bindings at each press: <see cref="BindingStore.Current"/>.</param>
/// <param name="gameRunning">Whether the game runs: <c>GameDetection.IsRunning</c>.</param>
public sealed class GameCommands(InputQueue queue, Func<ActionBindings> bindings, Func<bool> gameRunning) : IGameCommands
{
    public bool GameRunning => gameRunning();

    public void Send(FixedPhrase command, Action<SendOutcome> done)
    {
        ArgumentNullException.ThrowIfNull(command);
        queue.Send(new ActionId(command.ActionMap, command.Action), PressFor(command, bindings()), done);
    }

    /// <summary>
    /// The press that suits the action's activation mode, the player's or else the default (docs/bindings.md "Press
    /// Types"). A hold mode gets a tap, since a command is one press, and the queue holds a key only while a caller
    /// holds it.
    /// </summary>
    internal static Press PressFor(FixedPhrase command, ActionBindings bindings)
    {
        var press = Press.For(bindings.Find(command.ActionMap, command.Action)?.ActivationMode ?? string.Empty);
        return press is Hold ? new Tap() : press;
    }
}
