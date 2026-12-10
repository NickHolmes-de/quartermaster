namespace Mags.Ledger;

/// <summary>
/// The contracts the player is on in this run of the game (docs/crew-member-store.md "The Tables"): each taken and not
/// yet ended, with its ID, its definition and when it was taken. It takes the same inputs as the recorder, those the
/// recorder skips as already written after a restart included, so that a restart rebuilds it from the log read again and
/// history and the state of play never disagree. A contract taken in an earlier run of the game is not known until the
/// game announces it again. In memory only, never written to disk or to the app's log; fed and read on the dispatcher.
/// </summary>
public sealed class ContractsNow
{
    private readonly Dictionary<Guid, DateTimeOffset> _taken = [];
    private readonly HashSet<Guid> _ended = [];
    private readonly Dictionary<Guid, (string? Definition, Guid? DefinitionId)> _definitions = [];
    private string? _channel;

    /// <summary>The game's channel and the contracts held, oldest taken first.</summary>
    public HeldContracts Now =>
        new(_channel, [.. _taken
            .OrderBy(held => held.Value)
            .Select(held =>
            {
                var (definition, definitionId) = _definitions.GetValueOrDefault(held.Key);
                return new HeldContract(held.Key, definition, definitionId?.ToString("D"), held.Value);
            })]);

    /// <summary>Follows one input, as the recorder takes it, whether or not the recorder writes it.</summary>
    public void Take(GameEvent input)
    {
        switch (input)
        {
            case GameStarted game:
                Forget();
                _channel = game.Channel;
                break;
            case GameStopped:
                Forget();
                _channel = null;
                break;
            case ContractAccepted { Contract: { } id } accepted:
                // A contract announced again keeps the time it was first taken; one that has ended is not taken again.
                if (!_ended.Contains(id))
                {
                    _taken.TryAdd(id, accepted.Time);
                }

                break;
            case ContractEnded { Contract: { } id }:
                _taken.Remove(id);
                _ended.Add(id);
                break;
            case ObjectiveMarked { Contract: { } id } marked:
                // The first definition named is kept, as a run takes its first (LedgerRuns), so that the two agree.
                var (definition, definitionId) = _definitions.GetValueOrDefault(id);
                _definitions[id] = (definition ?? marked.Definition, definitionId ?? marked.DefinitionId);
                break;
        }
    }

    private void Forget()
    {
        _taken.Clear();
        _ended.Clear();
        _definitions.Clear();
    }
}

/// <summary>The contracts held in this run of the game, and the game's channel, which tells the store their factions are found in first (docs/ledger-runs.md "A Contract's Faction").</summary>
public sealed record HeldContracts(string? Channel, IReadOnlyList<HeldContract> Contracts);

/// <summary>A contract held: its ID, its definition and the definition's ID (null until a marker names them), and when it was taken.</summary>
public readonly record struct HeldContract(Guid Id, string? Definition, string? DefinitionId, DateTimeOffset Taken);
