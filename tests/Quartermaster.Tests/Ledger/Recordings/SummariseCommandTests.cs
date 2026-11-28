using Quartermaster.Game.Telemetry;
using Quartermaster.Ledger.Recordings;

namespace Quartermaster.Tests.Ledger.Recordings;

public sealed class SummariseCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-summary-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private string MakeCapture()
    {
        var path = Path.Combine(_folder, "capture.txt");
        File.WriteAllLines(path, [Capture.Header, "# started 2026-01-01T12:00:00.000Z", "1.000\tactor.state.uec_balance\t100", "2.000\tactor.state.uec_balance\t150"]);
        return path;
    }

    [Fact]
    public void Run_ACapture_WritesTheSummaryToTheNewFile()
    {
        var output = Path.Combine(_folder, "summary.md");

        var exit = SummariseCommand.Run(MakeCapture(), null, output);

        Assert.Equal(0, exit);
        Assert.Contains("balance +50 aUEC", File.ReadAllText(output), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_NoOutput_WritesToTheConsole()
    {
        using var console = new StringWriter();

        var exit = SummariseCommand.Run(MakeCapture(), null, null, console);

        Assert.Equal(0, exit);
        Assert.Contains("# Session summary", console.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_AnOutputThatExists_IsNotOverwritten()
    {
        var output = Path.Combine(_folder, "mine.md");
        File.WriteAllText(output, "keep");

        var exit = SummariseCommand.Run(MakeCapture(), null, output);

        Assert.Equal(AppCommands.WrongArguments, exit);
        Assert.Equal("keep", File.ReadAllText(output));
    }

    [Fact]
    public void Run_NoInputNamed_Exits2() =>
        Assert.Equal(AppCommands.WrongArguments, SummariseCommand.Run(null, null, null));

    [Fact]
    public void Run_AFileThatIsMissingOrNotACapture_Exits1()
    {
        var notCapture = Path.Combine(_folder, "other.txt");
        File.WriteAllText(notCapture, "hello");

        Assert.Equal(1, SummariseCommand.Run(Path.Combine(_folder, "missing.txt"), null, null));
        Assert.Equal(1, SummariseCommand.Run(notCapture, null, null));
    }

    [Fact]
    public void Run_AGameLog_IsSummarised()
    {
        var log = Path.Combine(_folder, "Game.log");
        File.WriteAllLines(log, ["<2026-01-01T12:00:00.000Z> [CGlobalGameUI::OpenLoadingScreen] Started"]);
        using var console = new StringWriter();

        var exit = SummariseCommand.Run(null, log, null, console);

        Assert.Equal(0, exit);
        Assert.Contains("loading screen opened", console.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_TheOptions_HaveNoError()
    {
        var parse = AppCommands.Create().Parse(["summarise-session", "--telemetry", "a", "--log", "b", "--output", "c"]);

        Assert.Empty(parse.Errors);
    }
}
