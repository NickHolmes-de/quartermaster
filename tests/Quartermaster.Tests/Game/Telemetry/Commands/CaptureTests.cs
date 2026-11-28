using Quartermaster.Game.Telemetry.Commands;

namespace Quartermaster.Tests.Game.Telemetry.Commands;

public sealed class CaptureTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-capture-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("actor.state.locomotion", (int)FieldKind.Enum, true)]
    [InlineData("vehicle.state.lights_enabled", (int)FieldKind.Bool, true)]
    [InlineData("vehicle", (int)FieldKind.Message, true)]
    [InlineData("weapons.weapons[0]", (int)FieldKind.Message, false)]
    [InlineData("actor.state.uec_balance", (int)FieldKind.Number, true)]
    [InlineData("vehicle.state.flight.instruments.hydrogen_fuel", (int)FieldKind.Number, true)]
    [InlineData("actor.vitals.hunger.current", (int)FieldKind.Number, false)]
    [InlineData("vehicle.state.class_name", (int)FieldKind.Text, true)]
    [InlineData("vehicle.state.name", (int)FieldKind.Text, false)]
    [InlineData("actor.state.seat_name", (int)FieldKind.Text, false)]
    [InlineData("#9", (int)FieldKind.Unknown, false)]
    public void Keeps_OnlyWhatTheSummaryNeeds(string path, int kind, bool expected) =>
        Assert.Equal(expected, Capture.Keeps(path, (FieldKind)kind));

    [Fact]
    public void Line_AMissingPath_HasNoValue() =>
        Assert.Equal("1.500\tvehicle", Capture.Line(TimeSpan.FromSeconds(1.5), "vehicle", null));

    [Fact]
    public void Line_AValueWithTabsOrLineBreaks_KeepsOneLine() =>
        Assert.Equal("0.000\tp\ta b c d", Capture.Line(TimeSpan.Zero, "p", "a\tb\nc\rd"));

    [Fact]
    public void WriterAndReader_RoundTripWhatIsKept()
    {
        var path = Path.Combine(_folder, "capture.txt");
        var started = new DateTimeOffset(2026, 1, 1, 12, 0, 0, 250, TimeSpan.Zero);
        using (var writer = new CaptureWriter(path, started))
        {
            writer.Write(TimeSpan.FromSeconds(1), "actor.state.uec_balance", FieldKind.Number, "1000");
            writer.Write(TimeSpan.FromSeconds(2), "actor.vitals.hunger.current", FieldKind.Number, "50");
            writer.Write(TimeSpan.FromSeconds(3), "vehicle", FieldKind.Message, null);
        }

        var content = CaptureContent.Read(File.ReadLines(path));

        Assert.Equal(started, content.Started);
        Assert.Equal(
            [new CaptureRecord(TimeSpan.FromSeconds(1), "actor.state.uec_balance", "1000"), new CaptureRecord(TimeSpan.FromSeconds(3), "vehicle", null)],
            content.Records);
        Assert.Equal(0, content.BadLines);
    }

    [Fact]
    public void Writer_AnExistingFile_IsNeverOverwritten()
    {
        var path = Path.Combine(_folder, "mine.txt");
        File.WriteAllText(path, "keep");

        Assert.Throws<IOException>(() => new CaptureWriter(path, DateTimeOffset.UnixEpoch));
        Assert.Equal("keep", File.ReadAllText(path));
    }

    [Fact]
    public void Read_ALineThatIsNoChange_IsCountedAndSkipped()
    {
        var content = CaptureContent.Read([Capture.Header, "# started 2026-01-01T12:00:00.000Z", "1.0\tvehicle", "garbage", "x\tvehicle", "-1\tvehicle", "2.0\t\tvalue", "3.0\ta\tb\tc", ""]);

        Assert.Single(content.Records);
        Assert.Equal(5, content.BadLines);
    }

    [Fact]
    public void Read_NoHeaderOrNoStart_Throws()
    {
        Assert.Throws<InvalidDataException>(() => CaptureContent.Read(["# started 2026-01-01T12:00:00.000Z", "1.0\tvehicle"]));
        Assert.Throws<InvalidDataException>(() => CaptureContent.Read([Capture.Header, "1.0\tvehicle"]));
    }
}
