using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Quartermaster.Ledger;

/// <summary>What a load of the ledger found: the records it could read, and how many it set aside.</summary>
public sealed record LedgerLoad(IReadOnlyList<LedgerRecord> Records, int SetAside);

/// <summary>
/// The ledger's file, <c>ledger.jsonl</c>: one JSON object a line, only appended to and read whole, by one process
/// at a time (ADR 0009, docs/app.md "The Ledger's File").
/// </summary>
public static class LedgerFile
{
    /// <summary>The file's name in the app's folder.</summary>
    public const string FileName = "ledger.jsonl";

    /// <summary>The time between attempts to open a file another process holds.</summary>
    public static readonly TimeSpan RetryEvery = TimeSpan.FromMilliseconds(50);

    /// <summary>How many attempts there are: 5 seconds of them.</summary>
    private const int Attempts = 100;

    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;

    /// <summary>
    /// Reads the whole file and sets aside what it can't read: a torn last line, which has no line break, a line
    /// that is not JSON, and a record of a kind or format this app doesn't know (DATA-9). A file that is not
    /// there is an empty ledger. The file is opened sharing read only, so that a writer waits and a read never
    /// sees half a write.
    /// </summary>
    /// <param name="delay">Waits between attempts to open a busy file.</param>
    public static async Task<LedgerLoad> ReadAsync(string path, Func<TimeSpan, CancellationToken, Task> delay, CancellationToken cancellationToken)
    {
        LedgerLoad load;
        try
        {
            load = await WithRetryAsync(() => ReadChunksAsync(path, cancellationToken), delay, cancellationToken);
        }
        catch (FileNotFoundException)
        {
            return new LedgerLoad([], 0);
        }
        catch (DirectoryNotFoundException)
        {
            return new LedgerLoad([], 0);
        }

        return load with { Records = InTimeOrder(load.Records) };
    }

    /// <summary>The bytes read at a time, through a pooled buffer, so that no read holds the whole file.</summary>
    internal const int ChunkSize = 64 * 1024;

    /// <summary>
    /// One attempt at reading the file: chunk by chunk through a pooled buffer, each parsed as it comes, so that the
    /// file is never held whole. Sharing read only, no one appends while it is read.
    /// </summary>
    private static async Task<LedgerLoad> ReadChunksAsync(string path, CancellationToken cancellationToken)
    {
        // No buffer of the stream's own: each read fills the chunk directly.
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        using var lines = new Lines();
        var chunk = ArrayPool<byte>.Shared.Rent(ChunkSize);
        try
        {
            int count;
            while ((count = await stream.ReadAsync(chunk.AsMemory(0, ChunkSize), cancellationToken)) > 0)
            {
                lines.Take(chunk.AsSpan(0, count));
            }
        }
        finally
        {
            // Cleared, since the ledger is the player's data and the pool's next user is any code.
            ArrayPool<byte>.Shared.Return(chunk, clearArray: true);
        }

        return lines.End();
    }

    /// <summary>
    /// Appends <paramref name="bytes"/>, whole lines, in one write that is flushed through to the disk before it
    /// returns (DATA-8). The file is opened sharing nothing, so that at most one process writes (DATA-11). A file
    /// that does not end with a line break, as after a crash in the middle of a write, gets one first, so that
    /// the torn record stays a line apart and the next is whole. A write that fails sets the file back to its
    /// length before it, so that the lines that did reach it are not there twice once the batch is written again.
    /// </summary>
    public static Task AppendAsync(string path, ReadOnlyMemory<byte> bytes, Func<TimeSpan, CancellationToken, Task> delay, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return WithRetryAsync(
            async () =>
            {
                await using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                await AppendToAsync(stream, bytes, cancellationToken);
                return 0;
            },
            delay,
            cancellationToken);
    }

    /// <summary>
    /// Appends to an open stream of the file, and sets it back to its length before the write when the write
    /// fails.
    /// </summary>
    internal static async Task AppendToAsync(Stream stream, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        var length = stream.Length;
        try
        {
            await WriteAsync(stream, bytes, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            TrySetLength(stream, length);
            throw;
        }
    }

    /// <summary>The append itself, with the line break a torn last record needs first.</summary>
    private static async Task WriteAsync(Stream stream, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        if (stream.Length > 0)
        {
            stream.Seek(-1, SeekOrigin.End);
            if (stream.ReadByte() != '\n')
            {
                stream.Write(Newline);
            }
        }

        stream.Seek(0, SeekOrigin.End);
        await stream.WriteAsync(bytes, cancellationToken);
        if (stream is FileStream file)
        {
            file.Flush(flushToDisk: true);
        }
        else
        {
            await stream.FlushAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Sets the file back to <paramref name="length"/>. A disk that fails this too leaves the lines that reached it,
    /// which the derivations take as repeats (docs/app.md "The Ledger's File").
    /// </summary>
    private static void TrySetLength(Stream stream, long length)
    {
        try
        {
            stream.SetLength(length);
            if (stream is FileStream file)
            {
                file.Flush(flushToDisk: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The original failure is the one rethrown.
        }
    }

    /// <summary>The line break that ends every line.</summary>
    private static ReadOnlySpan<byte> Newline => "\n"u8;

    /// <summary>One record as the line the file holds, with its line break.</summary>
    public static ReadOnlyMemory<byte> Line(LedgerRecord record)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var json = new Utf8JsonWriter(buffer);
        WriteLine(buffer, json, record);
        return buffer.WrittenMemory;
    }

    /// <summary>
    /// Writes one record and its line break to <paramref name="buffer"/>, through <paramref name="json"/>, a writer
    /// over that buffer, so that a batch of records is built in one buffer with no copy of each.
    /// </summary>
    public static void WriteLine(ArrayBufferWriter<byte> buffer, Utf8JsonWriter json, LedgerRecord record)
    {
        JsonSerializer.Serialize(json, record, LedgerJsonContext.Default.LedgerRecord);
        json.Flush();
        json.Reset();
        buffer.Write(Newline);
    }

    /// <summary>The records in the bytes of a file, in time order, and the number of lines set aside.</summary>
    internal static LedgerLoad Parse(ReadOnlySpan<byte> bytes)
    {
        var load = ParseAsWritten(bytes);
        return load with { Records = InTimeOrder(load.Records) };
    }

    /// <summary>The records in the bytes of a file, in the order written, and the number of lines set aside.</summary>
    internal static LedgerLoad ParseAsWritten(ReadOnlySpan<byte> bytes)
    {
        using var lines = new Lines();
        lines.Take(bytes);
        return lines.End();
    }

    /// <summary>
    /// The file's lines as its bytes come, in chunks: each line ended within a chunk is parsed from it directly, and
    /// only one begun in an earlier chunk goes through the carry, a pooled buffer that grows for a long line.
    /// </summary>
    private sealed class Lines : IDisposable
    {
        private readonly List<LedgerRecord> _records = [];
        private int _setAside;
        private byte[] _carry = [];
        private int _carryLength;

        /// <summary>Parses each line <paramref name="chunk"/> ends, and carries the start of one it doesn't.</summary>
        public void Take(ReadOnlySpan<byte> chunk)
        {
            while (!chunk.IsEmpty)
            {
                var end = chunk.IndexOf((byte)'\n');
                if (end < 0)
                {
                    Carry(chunk);
                    return;
                }

                if (_carryLength == 0)
                {
                    Line(chunk[..end]);
                }
                else
                {
                    Carry(chunk[..end]);
                    Line(_carry.AsSpan(0, _carryLength));
                    _carryLength = 0;
                }

                chunk = chunk[(end + 1)..];
            }
        }

        /// <summary>The records read, in the order written; bytes left with no line break are a write cut short, set aside.</summary>
        public LedgerLoad End()
        {
            if (_carryLength > 0)
            {
                _setAside++;
                _carryLength = 0;
            }

            return new LedgerLoad(_records, _setAside);
        }

        public void Dispose()
        {
            Release();
            _carry = [];
        }

        private void Line(ReadOnlySpan<byte> line)
        {
            line = line.TrimEnd((byte)'\r');
            if (line.IsEmpty)
            {
                return;
            }

            if (ParseLine(line) is { } record)
            {
                _records.Add(record);
            }
            else
            {
                _setAside++;
            }
        }

        private void Carry(ReadOnlySpan<byte> bytes)
        {
            if (_carryLength + bytes.Length > _carry.Length)
            {
                var larger = ArrayPool<byte>.Shared.Rent(Math.Max(_carryLength + bytes.Length, 2 * _carry.Length));
                _carry.AsSpan(0, _carryLength).CopyTo(larger);
                Release();
                _carry = larger;
            }

            bytes.CopyTo(_carry.AsSpan(_carryLength));
            _carryLength += bytes.Length;
        }

        // Cleared, as the chunk is, since a line is the player's data.
        private void Release()
        {
            if (_carry.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(_carry, clearArray: true);
            }
        }
    }

    /// <summary>
    /// The records by their times, with those of one time in the order written, so that every derivation walks them
    /// in the same order. A <c>landing</c> or <c>fuel</c> record is written seconds after its time, so the file is
    /// not in time order (docs/ledger.md "The File").
    /// </summary>
    private static IReadOnlyList<LedgerRecord> InTimeOrder(IReadOnlyList<LedgerRecord> records)
    {
        for (var i = 1; i < records.Count; i++)
        {
            if (records[i].Time < records[i - 1].Time)
            {
                // OrderBy is stable.
                return [.. records.OrderBy(record => record.Time)];
            }
        }

        return records;
    }

    /// <summary>
    /// One line's record, or null to set it aside. Its <c>kind</c> and <c>format</c> are checked first, in one pass
    /// that decodes neither, so that a kind or format this app doesn't know is set aside without being parsed; then
    /// the line is deserialised once.
    /// </summary>
    private static LedgerRecord? ParseLine(ReadOnlySpan<byte> line)
    {
        try
        {
            return Known(line) ? JsonSerializer.Deserialize(line, LedgerJsonContext.Default.LedgerRecord) : null;
        }
        catch (Exception e) when (e is JsonException or FormatException or DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the line is an object whose <c>kind</c> is one of <see cref="LedgerKinds.All"/> and whose
    /// <c>format</c> is <see cref="LedgerRecord.CurrentFormat"/>. A field given twice counts as its last value.
    /// </summary>
    private static bool Known(ReadOnlySpan<byte> line)
    {
        var reader = new Utf8JsonReader(line);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return false;
        }

        var kind = false;
        var format = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("kind"u8))
            {
                reader.Read();
                kind = reader.TokenType == JsonTokenType.String && IsKind(ref reader);
            }
            else if (reader.ValueTextEquals("format"u8))
            {
                reader.Read();
                format = reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number) && number == LedgerRecord.CurrentFormat;
            }
            else
            {
                reader.Read();
                reader.Skip();
            }
        }

        return kind && format;
    }

    private static bool IsKind(ref Utf8JsonReader reader)
    {
        foreach (var kind in LedgerKinds.All)
        {
            if (reader.ValueTextEquals(kind))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<T> WithRetryAsync<T>(Func<Task<T>> attempt, Func<TimeSpan, CancellationToken, Task> delay, CancellationToken cancellationToken)
    {
        for (var tried = 1; ; tried++)
        {
            try
            {
                return await attempt();
            }
            catch (IOException e) when (tried < Attempts && IsBusy(e))
            {
                await delay(RetryEvery, cancellationToken);
            }
        }
    }

    private static bool IsBusy(IOException e) => (e.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation;
}
