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
    public async Task AppendTo_AWriteThatFailsPartWay_LeavesTheFileAsItWas()
    {
        var before = LedgerFile.Line(Record(LedgerKinds.SessionStart, T0, T0));
        using var stream = new FailingStream(failAfter: before.Length + 10);
        stream.Write(before);

        var batch = LedgerFile.Line(Record(LedgerKinds.SessionInGame, T0.AddSeconds(20), T0))
            .Concat(LedgerFile.Line(Record(LedgerKinds.SessionEnd, T0.AddSeconds(600), T0, how: "left")))
            .ToArray();
        await Assert.ThrowsAsync<IOException>(() => LedgerFile.AppendToAsync(stream, batch, CancellationToken.None));

        Assert.Equal(before, stream.ToArray());
    }

    /// <summary>A stream whose writes fail once it holds <c>failAfter</c> bytes, as a full disk does, after taking what fits.</summary>
    private sealed class FailingStream(int failAfter) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            var room = (int)Math.Max(0, failAfter - Position);
            // The array overload: a subclass's span write would call back into this class's.
            var fits = buffer[..Math.Min(room, buffer.Length)].ToArray();
            base.Write(fits, 0, fits.Length);
            if (buffer.Length > room)
            {
                throw new IOException("There is not enough space on the disk.");
            }
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Write(buffer.Span);
            return ValueTask.CompletedTask;
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Write(buffer.AsSpan(offset, count));
            return Task.CompletedTask;
        }
    }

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
    public async Task ReadAsync_ALedgerOfSeveralChunks_ReadsAsWritten()
    {
        // Lines of varying lengths, so that one crosses each chunk's edge, and one longer than a chunk.
        var records = new List<LedgerRecord>();
        var written = 0;
        for (var i = 0; written < 3 * LedgerFile.ChunkSize; i++)
        {
            var record = i == 40
                ? new LedgerRecord { Kind = LedgerKinds.GameStart, Time = T0.AddSeconds(i), Game = "LIVE 4.10.0.1", Version = new string('9', LedgerFile.ChunkSize + 100) }
                : Record(LedgerKinds.Balance, T0.AddSeconds(i), T0, state: new string('a', i % 97));
            records.Add(record);
            written += LedgerFile.Line(record).Length;
        }

        var bytes = Concat([.. records]);
        await File.WriteAllBytesAsync(Path, bytes, TestContext.Current.CancellationToken);

        var load = await LedgerFile.ReadAsync(Path, NoDelay, TestContext.Current.CancellationToken);

        Assert.NotEqual((byte)'\n', bytes[LedgerFile.ChunkSize - 1]);
        Assert.NotEqual((byte)'\n', bytes[(2 * LedgerFile.ChunkSize) - 1]);
        Assert.Equal(0, load.SetAside);
        Assert.Equal(records.Count, load.Records.Count);
        Assert.Equal(bytes, Concat([.. load.Records]));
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
    public void Parse_TheKindAndFormat_AreReadWhereverTheyStandAndOnlyAtTheTop()
    {
        var text = string.Join(
            "\n",
            "{\"time\":\"2026-01-01T12:00:45.000Z\",\"format\":1,\"kind\":\"app.start\"}",
            "{\"at\":{\"kind\":\"app.stop\",\"format\":1},\"time\":\"2026-01-01T12:00:46.000Z\"}",
            "{\"kind\":null,\"format\":1,\"time\":\"2026-01-01T12:00:47.000Z\"}",
            "{\"kind\":\"app.stop\",\"format\":\"1\",\"time\":\"2026-01-01T12:00:48.000Z\"}",
            "{\"kind\":\"app.stop\",\"format\":1.5,\"time\":\"2026-01-01T12:00:49.000Z\"}",
            "[{\"kind\":\"app.stop\",\"format\":1}]",
            "{\"kind\":\"app.stop\",\"format\":1,\"time\":\"2026-01-01T12:00:50.000Z\"",
            "");

        var load = LedgerFile.Parse(Encoding.UTF8.GetBytes(text));

        Assert.Equal([LedgerKinds.AppStart], load.Records.Select(record => record.Kind));
        Assert.Equal(6, load.SetAside);
    }

    [Fact]
    public void Parse_LandingsWrittenAfterLaterRecords_AreTakenInTimeOrder()
    {
        static LedgerRecord Flying(string kind, double minutes, bool landed, double hydrogen) => new()
        {
            Kind = kind,
            Time = T0.AddMinutes(minutes),
            Game = "LIVE 4.10.0.1",
            Session = T0,
            At = new LedgerContext { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = landed, Power = true, Hydrogen = hydrogen },
        };

        // Each landing is written once it has held, after a record with a later time.
        var bytes = Concat(
            Record(LedgerKinds.SessionStart, T0, T0),
            Flying(LedgerKinds.Landing, 2, landed: true, 0.9),
            Flying(LedgerKinds.Power, 10, landed: false, 0.85),
            Flying(LedgerKinds.Landing, 5, landed: false, 0.9),
            Record(LedgerKinds.SessionEnd, T0.AddMinutes(21), T0, how: "left"),
            Flying(LedgerKinds.Landing, 20, landed: true, 0.7));

        var records = LedgerFile.Parse(bytes).Records;

        Assert.Equal(records.OrderBy(record => record.Time).Select(record => record.Time), records.Select(record => record.Time));
        Assert.Equal([(T0.AddMinutes(5), T0.AddMinutes(20), "AEGS_Example")], LedgerMeasures.PilotedTime(records));
        var leg = Assert.Single(LedgerLegs.Derive(records));
        Assert.Equal((T0.AddMinutes(5), T0.AddMinutes(20)), (leg.Departure.Time, leg.Arrival?.Time));
    }

    [Fact]
    public void Parse_RecordsOfOneTime_KeepTheOrderWritten()
    {
        var bytes = Concat(
            Record(LedgerKinds.AppStart, T0.AddSeconds(1)),
            Record(LedgerKinds.SessionStart, T0, T0),
            Record(LedgerKinds.SessionInGame, T0, T0));

        var records = LedgerFile.Parse(bytes).Records;

        Assert.Equal([LedgerKinds.SessionStart, LedgerKinds.SessionInGame, LedgerKinds.AppStart], records.Select(record => record.Kind));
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
