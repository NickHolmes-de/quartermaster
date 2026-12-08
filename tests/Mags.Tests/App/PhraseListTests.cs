using System.Text;
using Mags.App;
using Mags.Game.Bindings;
using Mags.Logging;
using Mags.Protocol;
using Mags.Tests.Game.Bindings;
using Mags.Voice.Phrases;

namespace Mags.Tests.App;

public sealed class PhraseListTests : IDisposable
{
    // Made-up phrases for the sample table's actions: the landing gear and flight ready are bound by default, the
    // mining laser is not.
    private static readonly FixedPhrase Gear = new("toggle landing gear", ["landing gear"], "spaceship_movement", "v_toggle_landing_system");
    private static readonly FixedPhrase Ready = new("flight ready", [], "spaceship_general", "v_flightready");
    private static readonly FixedPhrase Laser = new("switch laser", ["laser type", "laser"], "spaceship_mining", "v_toggle_mining_laser_type");
    private static readonly FixedPhrase Missing = new("do a barrel roll", [], "spaceship_movement", "v_barrel_roll");

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly ActionBindings _defaults;
    private readonly ActionBindings _players;
    private readonly List<AppMessage> _sent = [];
    private (ActionBindings Bindings, bool Players) _now;

    public PhraseListTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _defaults = ActionBindings.Merge(BindingSamples.Defaults, new Dictionary<ActionId, PlayerRebind>(), _log);

        // The player cleared the landing gear's key, and bound the mining laser.
        _players = ActionBindings.Merge(
            BindingSamples.Defaults,
            new Dictionary<ActionId, PlayerRebind>
            {
                [new ActionId("spaceship_movement", "v_toggle_landing_system")] = new("kb1_ ", "tap"),
                [new ActionId("spaceship_mining", "v_toggle_mining_laser_type")] = new("kb1_lalt+l", "press"),
            },
            _log);
        _now = (_defaults, false);
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    private PhraseList List() => new([Gear, Laser, Ready], () => _now, _sent.Add);

    [Fact]
    public void Unbound_TheDefaults_GivesEachUnboundPhraseWithWhereTheScreenShowsIt()
    {
        var unbound = Assert.Single(PhraseList.Unbound([Gear, Laser, Ready], _defaults));

        Assert.Equal(("switch laser", "Vehicles - Mining", "Switch Mining Laser", "spaceship_mining", "v_toggle_mining_laser_type"), (unbound.Phrase, unbound.Category, unbound.ActionName, unbound.ActionMap, unbound.Action));
        Assert.Equal(["laser type", "laser"], unbound.Variants);
    }

    [Fact]
    public void Unbound_AnActionNotInTheTable_HasNoCategoryOrName()
    {
        var unbound = Assert.Single(PhraseList.Unbound([Missing], _defaults));

        Assert.Null(unbound.Category);
        Assert.Null(unbound.ActionName);
    }

    [Fact]
    public void Unbound_TheGamesNames_AreCleanedWithAWrittenLineBreakAsASpace()
    {
        var lights = new DefaultAction("lights_controller", "v_lights_on", "", "press", "Lights\u001b[2J", @"Headlights\n(Enable)");
        var bindings = ActionBindings.Merge([lights], new Dictionary<ActionId, PlayerRebind>(), _log);

        var unbound = Assert.Single(PhraseList.Unbound([new("lights on", [], "lights_controller", "v_lights_on")], bindings));

        Assert.Equal("Lights?[2J", unbound.Category);
        Assert.Equal("Headlights (Enable)", unbound.ActionName);
    }

    [Fact]
    public void Unbound_AnEmptyCategoryAndName_ShowTheActionsMapAndName()
    {
        var lights = new DefaultAction("lights_controller", "v_lights_on", "", "press", "", "");
        var bindings = ActionBindings.Merge([lights], new Dictionary<ActionId, PlayerRebind>(), _log);

        var unbound = Assert.Single(PhraseList.Unbound([new("lights on", [], "lights_controller", "v_lights_on")], bindings));

        Assert.Equal(("lights_controller", "v_lights_on"), (unbound.Category, unbound.ActionName));
    }

    [Fact]
    public void Asked_TheGameNotRunning_SendsTheDefaultsList()
    {
        List().Asked();

        var phrases = Assert.IsType<AppMessage.Phrases>(Assert.Single(_sent));
        Assert.False(phrases.PlayersBindings);
        Assert.Equal(3, phrases.Total);
        Assert.Equal("switch laser", Assert.Single(phrases.Unbound).Phrase);
    }

    [Fact]
    public void Asked_TheGameRunning_SendsThePlayersList()
    {
        _now = (_players, true);

        List().Asked();

        var phrases = Assert.IsType<AppMessage.Phrases>(Assert.Single(_sent));
        Assert.True(phrases.PlayersBindings);
        Assert.Equal("toggle landing gear", Assert.Single(phrases.Unbound).Phrase);
    }

    [Fact]
    public void Asked_Again_SendsItAgain()
    {
        var list = List();

        list.Asked();
        list.Asked();

        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public void BindingsMayHaveChanged_NotAsked_SendsNothing()
    {
        var list = List();
        _now = (_players, true);

        list.BindingsMayHaveChanged();

        Assert.Empty(_sent);
    }

    [Fact]
    public void BindingsMayHaveChanged_TheGameStarted_SendsThePlayersList()
    {
        var list = List();
        list.Asked();
        _now = (_players, true);

        list.BindingsMayHaveChanged();

        Assert.Equal(2, _sent.Count);
        Assert.True(Assert.IsType<AppMessage.Phrases>(_sent[1]).PlayersBindings);
    }

    [Fact]
    public void BindingsMayHaveChanged_TheSameBindings_SendsNothingMore()
    {
        var list = List();
        list.Asked();

        list.BindingsMayHaveChanged();

        Assert.Single(_sent);
    }

    [Fact]
    public void Connected_AfterAnAsk_SendsNothingUntilAskedAgain()
    {
        var list = List();
        list.Asked();
        list.Connected();
        _now = (_players, true);

        list.BindingsMayHaveChanged();

        Assert.Single(_sent);
    }

    [Fact]
    public async Task Asked_TheRealPhrasesWithNoBindings_FitThePipesBound()
    {
        // No action bound at all is the longest list the table can give.
        var none = ActionBindings.Merge(
            [.. DefaultActions.All.Select(action => action with { Binding = "" })],
            new Dictionary<ActionId, PlayerRebind>(),
            _log);
        var sent = new List<AppMessage>();
        new PhraseList(PhraseTable.Commands, () => (none, false), sent.Add).Asked();
        var phrases = Assert.IsType<AppMessage.Phrases>(Assert.Single(sent));
        Assert.Equal(PhraseTable.Commands.Count, phrases.Unbound.Count);
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, phrases, TestContext.Current.CancellationToken);

        // Well under the bound, so that the table may grow.
        Assert.True(stream.Length < PipeFraming.MaxLength / 4, Encoding.UTF8.GetString(stream.ToArray()));
    }
}
