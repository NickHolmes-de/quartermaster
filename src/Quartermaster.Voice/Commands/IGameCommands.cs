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
