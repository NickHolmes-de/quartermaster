using System.Text.Json;
using Mags.App;
using Mags.Protocol;

namespace Mags.Tests.App;

public sealed class OverlayPanelsTests
{
    private static readonly PanelEntry Voice = new(PanelName.Voice, Shown: false, PanelCorner.BottomLeft, 0.1, 0.2);
    private static readonly PanelEntry Status = new(PanelName.Status, Shown: true, PanelCorner.TopRight, 0, 0);

    [Fact]
    public void Kept_NoEntries_IsEmpty()
    {
        Assert.Empty(OverlayPanels.Kept(new Settings()));
    }

    [Fact]
    public void Kept_AnEntryOffTheMonitorAndASecondForAPanel_KeepsTheFirstValidOne()
    {
        var settings = new Settings { OverlayPanels = [Voice with { X = 2 }, Status, Voice, Voice with { Y = 0.9 }] };

        Assert.Equal([Status, Voice], OverlayPanels.Kept(settings));
    }

    [Fact]
    public void With_APanelHeld_TakesTheOldEntrysPlace_AndKeepsTheOthers()
    {
        var settings = new Settings { OverlayPanels = [Voice, Status] };
        var moved = Voice with { Corner = PanelCorner.TopLeft, Shown = true };

        Assert.Equal([Status, moved], OverlayPanels.With(settings, moved).OverlayPanels);
    }

    [Fact]
    public void Settings_Entries_AreWrittenInCamelCase_AndNoneIsNotWritten()
    {
        var none = JsonSerializer.Serialize(new Settings(), SettingsJsonContext.Default.Settings);
        var held = JsonSerializer.Serialize(new Settings { OverlayPanels = [Voice] }, SettingsJsonContext.Default.Settings);

        Assert.DoesNotContain("overlayPanels", none, StringComparison.Ordinal);
        Assert.Contains("\"panel\": \"voice\"", held, StringComparison.Ordinal);
        Assert.Contains("\"corner\": \"bottomLeft\"", held, StringComparison.Ordinal);
        Assert.Equal([Voice], JsonSerializer.Deserialize(held, SettingsJsonContext.Default.Settings)!.OverlayPanels);
    }

    [Fact]
    public void Settings_AnEntryNamingAPanelOrCornerNotKnown_IsDroppedAlone_AndTheOtherSettingsAreRead()
    {
        const string File = """
            {
              "muteKey": "f14",
              "overlayPanels": [
                { "panel": "readings", "shown": true, "corner": "topLeft", "x": 0, "y": 0 },
                { "panel": "status", "shown": true, "corner": "topright", "x": 0, "y": 0 },
                { "panel": "voice", "shown": false, "corner": "bottomLeft", "x": 0.1, "y": 0.2 }
              ]
            }
            """;

        var read = JsonSerializer.Deserialize(File, SettingsJsonContext.Default.Settings)!;

        Assert.Equal("f14", read.MuteKey);
        Assert.Equal([Voice], read.OverlayPanels);
    }
}
