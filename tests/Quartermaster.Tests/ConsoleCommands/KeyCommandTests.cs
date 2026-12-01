using Quartermaster.ConsoleCommands;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice.Keys;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class KeyCommandTests : IDisposable
{
    // A made-up key of the shape, with a marker that must never be printed.
    private const string Key = "sk-ant-api03-MARKERzebrafish0000000000";

    private readonly FakeKeyStore _store = new();
    private readonly StringWriter _output = new();

    public void Dispose() => _output.Dispose();

    [Fact]
    public void Set_AKeyOfTheShape_KeepsItAndAsksForASpendingLimit()
    {
        var read = new char[KeyCommand.SecretRoom];

        Assert.Equal(0, KeyCommand.Set(ApiKeys.Anthropic, Reads(Key), _store, _output, read));

        Assert.Equal(Key, _store.Read(ApiKeys.Anthropic));
        Assert.Contains("spending limit", _output.ToString(), StringComparison.Ordinal);
        Assert.All(read, c => Assert.Equal('\0', c));
        AssertNoKeyPrinted();
    }

    [Fact]
    public void Set_Again_ReplacesTheKey()
    {
        KeyCommand.Set(ApiKeys.Anthropic, Reads(Key), _store, _output);

        Assert.Equal(0, KeyCommand.Set(ApiKeys.Anthropic, Reads(" sk-ant-api03-second-key-000000 "), _store, _output));

        Assert.Equal("sk-ant-api03-second-key-000000", _store.Read(ApiKeys.Anthropic));
    }

    [Theory]
    [InlineData("sk-proj-MARKERzebrafish0000000000")]
    [InlineData("sk-ant-MARKER zebrafish 000000000")]
    [InlineData("sk-ant-short")]
    public void Set_AKeyOfAnotherShape_IsNotKept(string key)
    {
        Assert.Equal(2, KeyCommand.Set(ApiKeys.Anthropic, Reads(key), _store, _output));

        Assert.Empty(_store.Keys);
        AssertNoKeyPrinted();
    }

    [Fact]
    public void Set_FromAPipe_IsRefused()
    {
        Assert.Equal(1, KeyCommand.Set(ApiKeys.Anthropic, _ => -1, _store, _output));

        Assert.Empty(_store.Keys);
        Assert.Contains("not read from a file or a pipe", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Set_WindowsRefuses_SaysSoWithoutTheKey()
    {
        _store.Failure = 5;

        Assert.Equal(1, KeyCommand.Set(ApiKeys.Anthropic, Reads(Key), _store, _output));

        Assert.Contains("CredWriteW failed with Windows error 5", _output.ToString(), StringComparison.Ordinal);
        AssertNoKeyPrinted();
    }

    [Fact]
    public void Remove_ForgetsTheKey()
    {
        _store.Keys[ApiKeys.Anthropic] = Key;

        Assert.Equal(0, KeyCommand.Remove(ApiKeys.Anthropic, _store, _output));
        Assert.Equal(0, KeyCommand.Remove(ApiKeys.Anthropic, _store, _output));

        Assert.Null(_store.Read(ApiKeys.Anthropic));
        Assert.Equal(["The anthropic key was removed.", "No anthropic key was set."], Lines());
    }

    [Fact]
    public void Status_SaysWhetherEachIsSetAndNothingOfIt()
    {
        KeyCommand.Status(_store, _output);
        _store.Keys[ApiKeys.Anthropic] = Key;
        KeyCommand.Status(_store, _output);

        Assert.StartsWith("anthropic: not set", Lines()[0], StringComparison.Ordinal);
        Assert.Equal("anthropic: set", Lines()[1]);
        AssertNoKeyPrinted();
    }

    [Fact]
    public void Target_IsTheAppsNameForTheService()
    {
        Assert.Equal("Quartermaster/anthropic", ApiKeys.Target(ApiKeys.Anthropic));
    }

    /// <summary>A reader that types <paramref name="text"/> into the buffer it is given.</summary>
    private static KeyCommand.SecretReader Reads(string text) => buffer =>
    {
        text.CopyTo(buffer);
        return text.Length;
    };

    private string[] Lines() => _output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private void AssertNoKeyPrinted()
    {
        Assert.DoesNotContain("MARKER", _output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("zebrafish", _output.ToString(), StringComparison.Ordinal);
    }
}
