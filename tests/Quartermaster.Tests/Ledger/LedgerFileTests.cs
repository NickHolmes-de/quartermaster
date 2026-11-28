using System.Text;
using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The records are made up, in the shapes of docs/ledger.md, never taken from a real ledger.</summary>
public sealed class LedgerFileTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 45, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-ledger-").FullName;

    private string Path => System.IO.Path.Combine(_folder, LedgerFile.FileName);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    internal static LedgerRecord Record(string kind, DateTimeOffset time, DateTimeOffset? session = null, string? how = null, string? state = null) =>
        new() { Kind = kind, Time = time, Game = "LIVE 4.10.0.1", Session = session, How = how, State = state };

    [Fact]
    public void Line_WritesTheFieldsInOrderAndLeavesUnknownOnesOut()
    {
        var line = Encoding.UTF8.GetString(LedgerFile.Line(Record(LedgerKinds.SessionEnd, T0.AddMilliseconds(5), T0, how: "left")));

        Assert.Equal(
            "{\"kind\":\"session.end\",\"format\":1,\"time\":\"2026-01-01T12:00:45.005Z\",\"game\":\"LIVE 4.10.0.1\",\"session\":\"2026-01-01T12:00:45.000Z\",\"how\":\"left\"}\n",
            line);
    }

    [Fact]
    public void Line_AContext_WritesOnlyWhatIsKnown()
    {
        var record = new LedgerRecord
        {
            Kind = LedgerKinds.Power,
            Time = T0,
            At = new LedgerContext { Seat = "SEATED", Landed = false, Hydrogen = 0.72 },
        };

        var line = Encoding.UTF8.GetString(LedgerFile.Line(record));

        Assert.Contains("\"at\":{\"seat\":\"SEATED\",\"landed\":false,\"hydrogen\":0.72}", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadAsync_NoFile_IsAnEmptyLedger()
    {
        var load = await LedgerFile.ReadAsync(Path, NoDelay, TestContext.Current.CancellationToken);

        Assert.Empty(load.Records);
        Assert.Equal(0, load.SetAside);
    }

    [Fact]
    public async Task AppendAsync_ThenReadAsync_RoundTripsTheRecords()
    {
        var first = new LedgerRecord { Kind = LedgerKinds.GameStart, Time = T0, Game = "LIVE 4.10.0.1", Channel = "LIVE", Version = "4.10.0.1" };
        var second = Record(LedgerKinds.SessionStart, T0.AddSeconds(3), T0.AddSeconds(3));

        await LedgerFile.AppendAsync(Path, Concat(first, second), NoDelay, TestContext.Current.CancellationToken);
        var load = await LedgerFile.ReadAsync(Path, NoDelay, TestContext.Current.CancellationToken);

        Assert.Equal(0, load.SetAside);
        Assert.Equal([LedgerKinds.GameStart, LedgerKinds.SessionStart], load.Records.Select(record => record.Kind));
        Assert.Equal("4.10.0.1", load.Records[0].Version);
        Assert.Equal(T0.AddSeconds(3), load.Records[1].Session);
        Assert.Null(load.Records[1].Channel);
        Assert.Null(load.Records[1].Quit);
    }

    [Fact]
    public async Task ReadAsync_ATornLastRecord_IsSetAsideAndTheRestKept()
    {
        var whole = Encoding.UTF8.GetString(LedgerFile.Line(Record(LedgerKinds.AppStart, T0)));
        var torn = Encoding.UTF8.GetString(LedgerFile.Line(Record(LedgerKinds.AppStop, T0.AddSeconds(1))));
        await File.WriteAllTextAsync(Path, whole + torn[..20], TestContext.Current.CancellationToken);

        var load = await LedgerFile.ReadAsync(Path, NoDelay, TestContext.Current.CancellationToken);

        Assert.Single(load.Records);
        Assert.Equal(1, load.SetAside);
    }

    [Fact]
    public async Task AppendAsync_AfterATornRecord_StartsOnALineOfItsOwn()
    {
        var whole = Encoding.UTF8.GetString(LedgerFile.Line(Record(LedgerKinds.AppStart, T0)));
        await File.WriteAllTextAsync(Path, whole + "{\"kind\":\"app.st", TestContext.Current.CancellationToken);

        await LedgerFile.AppendAsync(Path, LedgerFile.Line(Record(LedgerKinds.AppStop, T0.AddSeconds(5))), NoDelay, TestContext.Current.CancellationToken);
        var load = await LedgerFile.ReadAsync(Path, NoDelay, TestContext.Current.CancellationToken);

        Assert.Equal([LedgerKinds.AppStart, LedgerKinds.AppStop], load.Records.Select(record => record.Kind));
        Assert.Equal(1, load.SetAside);
        Assert.Contains("{\"kind\":\"app.st\n", await File.ReadAllTextAsync(Path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnknownKindsFormatsAndGarbage_AreSetAsideAndCounted()
    {
        var text = string.Join(
            "\n",
            "{\"kind\":\"app.start\",\"format\":1,\"time\":\"2026-01-01T12:00:45.000Z\"}",
            "{\"kind\":\"future.kind\",\"format\":1,\"time\":\"2026-01-01T12:00:46.000Z\"}",
            "{\"kind\":\"app.stop\",\"format\":2,\"time\":\"2026-01-01T12:00:47.000Z\"}",
            "not json",
            "{\"kind\":\"app.stop\",\"format\":1,\"time\":\"yesterday\"}",
            "{\"kind\":\"app.stop\",\"format\":1}",
            "",
            "{\"kind\":\"app.stop\",\"format\":1,\"time\":\"2026-01-01T12:00:48.000Z\",\"later\":\"a field added since\"}",
            "");

        var load = LedgerFile.Parse(Encoding.UTF8.GetBytes(text));

        Assert.Equal([LedgerKinds.AppStart, LedgerKinds.AppStop], load.Records.Select(record => record.Kind));
        Assert.Equal(5, load.SetAside);
    }

    [Fact]
    public async Task ReadAsync_AFileAnotherProcessHolds_WaitsForItThenReads()
    {
        await File.WriteAllBytesAsync(Path, LedgerFile.Line(Record(LedgerKinds.AppStart, T0)), TestContext.Current.CancellationToken);
        var holder = new FileStream(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var waits = 0;

        var load = await LedgerFile.ReadAsync(
            Path,
            (_, _) =>
            {
                waits++;
                holder.Dispose();
                return Task.CompletedTask;
            },
            TestContext.Current.CancellationToken);

        Assert.Equal(1, waits);
        Assert.Single(load.Records);
    }

    [Fact]
    public async Task AppendAsync_AFileThatStaysBusy_GivesUpAfterFiveSeconds()
    {
        await File.WriteAllBytesAsync(Path, LedgerFile.Line(Record(LedgerKinds.AppStart, T0)), TestContext.Current.CancellationToken);
        using var holder = new FileStream(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var waited = TimeSpan.Zero;

        await Assert.ThrowsAsync<IOException>(() => LedgerFile.AppendAsync(
            Path,
            LedgerFile.Line(Record(LedgerKinds.AppStop, T0)),
            (by, _) =>
            {
                waited += by;
                return Task.CompletedTask;
            },
            TestContext.Current.CancellationToken));

        Assert.Equal(TimeSpan.FromSeconds(4.95), waited);
    }

    private static byte[] Concat(params LedgerRecord[] records) => [.. records.SelectMany(LedgerFile.Line)];

    private static Task NoDelay(TimeSpan by, CancellationToken token) => Task.CompletedTask;
}
