namespace Quartermaster.Ledger;

/// <summary>How a session ends, as <c>session.end</c> writes it.</summary>
public static class SessionEnds
{
    public const string Left = "left";
    public const string Quit = "quit";
    public const string GameStopped = "game_stopped";
}
