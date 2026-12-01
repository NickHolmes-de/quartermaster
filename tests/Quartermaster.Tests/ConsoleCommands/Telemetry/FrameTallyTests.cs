using Quartermaster.ConsoleCommands.Telemetry;
using Quartermaster.Game.Telemetry;

namespace Quartermaster.Tests.ConsoleCommands.Telemetry;

public class FrameTallyTests
{
    private const string Gear = "vehicle.gear";

    [Fact]
    public void Add_AValueThatChangesGoesMissingAndComesBack_CountsEachChange()
    {
        var tally = new FrameTally();

        var first = tally.Add([GearIs("RETRACTED")], 10);
        var same = tally.Add([GearIs("RETRACTED")], 10);
        var changed = tally.Add([GearIs("DEPLOYED")], 10);
        var missing = tally.Add([], 2);
        var back = tally.Add([GearIs("DEPLOYED")], 10);

        Assert.Equal([(Gear, FieldKind.Enum, "RETRACTED")], first);
        Assert.Empty(same);
        Assert.Equal([(Gear, FieldKind.Enum, "DEPLOYED")], changed);
        Assert.Equal([(Gear, FieldKind.Enum, (string?)null)], missing);
        Assert.Equal([(Gear, FieldKind.Enum, "DEPLOYED")], back);
        Assert.Equal(5, tally.Frames);
        Assert.Equal(42, tally.Bytes);
        Assert.Equal(10, tally.LargestFrame);

        var line = tally.Summary(withText: false).Split(Environment.NewLine)[1];
        Assert.Equal(["vehicle.gear", "enum", "Deployment", "4", "3", "RETRACTED,", "DEPLOYED"], line.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void Summary_NumbersAndStrings_GiveARangeAndACount()
    {
        var tally = new FrameTally();
        tally.Add([new FieldValue("speed", "float", "0", FieldKind.Number), new FieldValue("name", "string", "Ship_1", FieldKind.Text)], 1);
        tally.Add([new FieldValue("speed", "float", "3.5", FieldKind.Number), new FieldValue("name", "string", "Ship_2", FieldKind.Text)], 1);

        var hidden = tally.Summary(withText: false);
        var shown = tally.Summary(withText: true);

        Assert.Contains("0 .. 3.5", hidden, StringComparison.Ordinal);
        Assert.Contains("2 distinct", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("Ship_1", hidden, StringComparison.Ordinal);
        Assert.Contains("Ship_1, Ship_2", shown, StringComparison.Ordinal);
    }

    [Fact]
    public void Summary_TheGamesText_IsCleaned()
    {
        var tally = new FrameTally();
        tally.Add([new FieldValue("name\u001b[2J", "string\u0007", "Ship\u001b]52;c;AAAA\u0007", FieldKind.Text), GearIs("DOWN‮")], 1);

        var shown = tally.Summary(withText: true);

        Assert.DoesNotContain('\u001b', shown);
        Assert.DoesNotContain('\u0007', shown);
        Assert.DoesNotContain('‮', shown);
        Assert.Contains("name?[2J", shown, StringComparison.Ordinal);
        Assert.Contains("Ship?]52;c;AAAA?", shown, StringComparison.Ordinal);
        Assert.Contains("DOWN?", shown, StringComparison.Ordinal);
    }

    [Fact]
    public void FramesPerSecond_FramesOverTwoSeconds_IsTheirRateFromTheFirstToTheLast()
    {
        var tally = new FrameTally();
        Assert.Null(tally.FramesPerSecond);

        for (var i = 0; i <= 34; i++)
        {
            tally.Add([], 1, TimeSpan.FromSeconds(10 + (i / 17.0)));
        }

        Assert.Equal(17.0, tally.FramesPerSecond!.Value, precision: 6);
    }

    [Fact]
    public void Add_ThePathTwiceInOneFrame_CountsTheFirst()
    {
        var tally = new FrameTally();

        tally.Add([GearIs("RETRACTED"), GearIs("DEPLOYED")], 1);

        Assert.Contains("RETRACTED", tally.Summary(withText: false), StringComparison.Ordinal);
        Assert.DoesNotContain("DEPLOYED", tally.Summary(withText: false), StringComparison.Ordinal);
    }

    private static FieldValue GearIs(string value) => new(Gear, "enum Deployment", value, FieldKind.Enum);
}
