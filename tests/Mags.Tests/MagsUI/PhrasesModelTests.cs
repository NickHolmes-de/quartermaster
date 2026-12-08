using Mags.Protocol;
using Mags.Tests.Voice;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class PhrasesModelTests
{
    private static readonly UnboundPhrase Lights = new("lights on", ["headlights on"], "Lights", "Headlights (Enable)", "lights_controller", "v_lights_on");
    private static readonly UnboundPhrase Eject = new("eject", [], null, null, "seat_general", "v_eject");

    private readonly PhrasesModel _model = new();

    [Fact]
    public void Show_TheDefaults_SaysSoAndListsEachPhrase()
    {
        _model.Show(new AppMessage.Phrases(PlayersBindings: false, 19, [Lights, Eject]));

        Assert.StartsWith("With the game's default bindings", _model.BindingsText, StringComparison.Ordinal);
        Assert.StartsWith("2 of 19 fixed phrases do nothing", _model.SummaryText, StringComparison.Ordinal);
        Assert.Equal(
            [
                new PhraseRow("lights on (headlights on)", "Lights > Headlights (Enable) [lights_controller / v_lights_on]"),
                new PhraseRow("eject", "Not in the game's actions table [seat_general / v_eject]"),
            ],
            _model.Rows);
    }

    [Fact]
    public void Show_ThePlayersWithEveryActionBound_SaysSo()
    {
        _model.Show(new AppMessage.Phrases(PlayersBindings: true, 19, []));

        Assert.StartsWith("With your bindings", _model.BindingsText, StringComparison.Ordinal);
        Assert.Equal("Every fixed phrase's action has a key.", _model.SummaryText);
        Assert.Empty(_model.Rows);
    }

    [Fact]
    public void Show_Null_ShowsNothing()
    {
        _model.Show(new AppMessage.Phrases(PlayersBindings: true, 19, [Lights]));

        _model.Show(null);

        Assert.Equal("", _model.BindingsText);
        Assert.Equal("", _model.SummaryText);
        Assert.Empty(_model.Rows);
    }

    [Fact]
    public void Show_ThePhrasesPage_AsksForTheList()
    {
        var settings = new SettingsModel(new StatusModel(), new FakeKeyStore());
        var asked = 0;
        settings.Phrases.ListWanted += () => asked++;

        settings.Show(SettingsPage.Phrases);

        Assert.Equal(1, asked);
    }
}
