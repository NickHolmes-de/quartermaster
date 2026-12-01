using System.CommandLine;
using Quartermaster.ConsoleCommands;

namespace Quartermaster.Tests.ConsoleCommands;

public class ConsoleSessionTests
{
    private readonly ConsoleSession _session = new();

    [Fact]
    public void KeepOpen_IsTheOptionTheTrayPasses()
    {
        Assert.Equal("--keep-open", _session.KeepOpen.Name);
        Assert.True(Parse("--keep-open").GetValue(_session.KeepOpen));
        Assert.False(Parse().GetValue(_session.KeepOpen));
    }

    [Fact]
    public void WaitIfAsked_WithKeepOpen_SaysSoAndReadsALine()
    {
        var input = new StringReader("\nleft over\n");
        var output = new StringWriter();

        _session.WaitIfAsked(Parse("--keep-open"), input, output);

        Assert.Equal($"{Environment.NewLine}Press Enter to close this window.{Environment.NewLine}", output.ToString());
        Assert.Equal("left over", input.ReadLine());
    }

    [Fact]
    public void WaitIfAsked_WithKeepOpenAndNoInput_Returns()
    {
        var output = new StringWriter();

        _session.WaitIfAsked(Parse("--keep-open"), new StringReader(string.Empty), output);

        Assert.Contains("Press Enter", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void WaitIfAsked_WithoutKeepOpen_WritesAndReadsNothing()
    {
        var input = new StringReader("line\n");
        var output = new StringWriter();

        _session.WaitIfAsked(Parse(), input, output);

        Assert.Empty(output.ToString());
        Assert.Equal("line", input.ReadLine());
    }

    [Fact]
    public async Task RunAsync_ACommandThatThrows_PrintsTheErrorCleanedThenWaitsAndExits1()
    {
        var input = new StringReader("\n");
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = await _session.RunAsync(
            Parse("--keep-open"),
            () => throw new InvalidOperationException("A part of the archive named \u001b[2Jbad"),
            input,
            output,
            error);

        Assert.Equal(1, exit);
        Assert.Equal($"The command failed: A part of the archive named ?[2Jbad{Environment.NewLine}", error.ToString());
        Assert.Contains("Press Enter to close this window.", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(-1, input.Peek());
    }

    [Fact]
    public async Task RunAsync_ACommandThatEnds_WaitsAfterItAndGivesItsExit()
    {
        var output = new StringWriter();

        var exit = await _session.RunAsync(
            Parse("--keep-open"),
            async () =>
            {
                await output.WriteLineAsync("done");
                return 2;
            },
            new StringReader("\n"),
            output,
            new StringWriter());

        Assert.Equal(2, exit);
        Assert.StartsWith("done", output.ToString(), StringComparison.Ordinal);
        Assert.EndsWith($"Press Enter to close this window.{Environment.NewLine}", output.ToString(), StringComparison.Ordinal);
    }

    private ParseResult Parse(params string[] arguments) =>
        new RootCommand { _session.KeepOpen }.Parse(arguments);
}
