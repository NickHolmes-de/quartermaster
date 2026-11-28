namespace Quartermaster.Tests;

public class AppCommandsTests
{
    [Theory]
    [InlineData("telemetry-watch", "--seconds", "5", "--port", "64000", "--strings", @"C:\Games\LIVE")]
    [InlineData("telemetry-watch", "--strings")]
    [InlineData("telemetry-schema", "--fields", @"C:\Games\LIVE")]
    [InlineData("telemetry-schema", @"C:\Games\LIVE", "--fields")]
    [InlineData("telemetry-schema")]
    public void Parse_ArgumentsACommandTakes_HasNoError(params string[] args)
    {
        var parse = AppCommands.Create().Parse(args);

        Assert.Empty(parse.Errors);
    }

    [Theory]
    [InlineData("telemetry-watch", "--port", "0")]
    [InlineData("telemetry-watch", "--port", "65536")]
    [InlineData("telemetry-watch", "--seconds", "0")]
    [InlineData("telemetry-watch", "--seconds", "five")]
    [InlineData("telemetry-watch", "--seconds")]
    [InlineData("telemetry-watch", "--colours")]
    [InlineData("telemetry-schema", "one", "two")]
    [InlineData("telemetry-schema", "--nope")]
    [InlineData("telemetry-report")]
    public async Task InvokeAsync_WrongArguments_PrintsTheErrorAndExits2(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await AppCommands.InvokeAsync(args, output, error);

        Assert.Equal(AppCommands.WrongArguments, exitCode);
        Assert.NotEmpty(error.ToString());
    }

    [Theory]
    [InlineData("telemetry-watch", "--seconds")]
    [InlineData("telemetry-schema", "--fields")]
    public async Task InvokeAsync_Help_PrintsTheCommandsOptionsAndExits0(string command, string option)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await AppCommands.InvokeAsync([command, "--help"], output, error);

        Assert.Equal(0, exitCode);
        Assert.Contains(option, output.ToString(), StringComparison.Ordinal);
        Assert.Contains("[<folder>]", output.ToString(), StringComparison.Ordinal);
    }
}
