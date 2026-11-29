using Quartermaster.Game.Bindings;
using Quartermaster.GameState;

namespace Quartermaster.Tests.GameState;

public class GameSignalsTests
{
    [Fact]
    public void Effects_NameOnlyActionsOfTheTable()
    {
        var names = DefaultActions.All.Select(action => action.Name).ToHashSet();

        Assert.All(GameSignals.Effects, effect => Assert.Contains(effect.Action, names));
    }

    [Fact]
    public void Effects_NameEachActionOnce() =>
        Assert.Equal(GameSignals.Effects.Count, GameSignals.Effects.Select(effect => effect.Action).Distinct().Count());

    [Fact]
    public void Ids_AreUnique() =>
        Assert.Equal(GameSignals.All.Count, GameSignals.All.Select(signal => signal.Id).Distinct().Count());

    [Fact]
    public void All_HoldsTenWarningSignalsWithoutStartState()
    {
        var warnings = GameSignals.All.Where(signal => signal.Id.StartsWith("warning_", StringComparison.Ordinal)).ToList();

        Assert.Equal(10, warnings.Count);
        Assert.All(warnings, warning => Assert.Null(warning.StartState));
    }

    [Fact]
    public void Effects_AreValidForTheirSignals()
    {
        var layer = new GameStateLayer(GameSignals.All, new Quartermaster.Logging.AppLog(TextWriter.Null, TimeProvider.System, profile: null));

        // The assumed-state source checks the list when it is created.
        _ = new AssumedState(layer, GameSignals.Effects, TimeProvider.System);
    }
}
