using Quartermaster.Game.GameLog;
using Quartermaster.Ledger;

namespace Quartermaster.App;

/// <summary>
/// The log's moments of the player's health and standing, held for <c>player_now</c> (docs/crew-member-query.md "The
/// Views"): when the crime stat last rose in this session, and the last <c>bleeding</c> or <c>downed</c> notice since the
/// player last spawned in it. A join, a leave, a quit and the game's start or stop forget both, and a death or a spawn
/// forgets the wound. Like <see cref="ContractsNow"/>, it takes every line of the running game, so that a restart rebuilds it from
/// the log read again. In memory only, never written to disk or to the app's log, and never kept in the ledger
/// (docs/ledger.md "What Is Never Kept", DATA-5, DATA-23); fed and read on the dispatcher.
/// </summary>
internal sealed class LogMomentsNow
{
    /// <summary>The wound's word for the game's bleeding notice.</summary>
    public const string Bleeding = "bleeding";

    /// <summary>The wound's word for the game's incapacitated notice.</summary>
    public const string Downed = "downed";

    private DateTimeOffset? _crimeStatRaised;
    private (string Word, DateTimeOffset Time)? _wound;

    /// <summary>The moments held now.</summary>
    public HeldMoments Now => new(_crimeStatRaised, _wound?.Word, _wound?.Time);

    /// <summary>
    /// Follows one line of the log: the crime stat raised, the two notices, and a death or a spawn, which forget the
    /// wound; every other line is nothing to it.
    /// </summary>
    public void Take(GameLogEvent line)
    {
        switch (line.Kind)
        {
            case GameLogKind.CrimeStatRaised:
                _crimeStatRaised = line.Time;
                break;
            case GameLogKind.Bleeding:
                _wound = (Bleeding, line.Time);
                break;
            case GameLogKind.Incapacitated:
                _wound = (Downed, line.Time);
                break;
            case GameLogKind.PlayerDied or GameLogKind.ClientSpawned:
                // A death ends the wound, and a spawn, a respawn's or a move's, starts afresh, so that a wound is
                // never held past either; a revive shows no line, so it is still held then.
                _wound = null;
                break;
        }
    }

    /// <summary>Follows one input as the recorder takes it: a session's end or start, or the game's, forgets both moments.</summary>
    public void Take(GameEvent input)
    {
        if (input is GameStarted or GameStopped or ServerJoined or ServerLeft or GameQuit)
        {
            _crimeStatRaised = null;
            _wound = null;
        }
    }
}

/// <summary>
/// The log's moments held: when the crime stat last rose, and the last wound's word (<c>bleeding</c> or <c>downed</c>)
/// with its time, each null with none.
/// </summary>
internal readonly record struct HeldMoments(DateTimeOffset? CrimeStatRaised, string? Wound, DateTimeOffset? WoundAt);
