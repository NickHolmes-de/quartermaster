using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Quartermaster.Ledger;

/// <summary>What a load of the ledger found: the records it could read, and how many it set aside.</summary>
internal sealed record LedgerLoad(IReadOnlyList<LedgerRecord> Records, int SetAside);

/// <summary>
/// The ledger's file, <c>ledger.jsonl</c>: one JSON object a line, only appended to and read whole, by one process
/// at a time (ADR 0009, docs/app.md "The Ledger's File").
/// </summary>
internal static class LedgerFile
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
        byte[] bytes;
        try
        {
            bytes = await WithRetryAsync(
                async () =>
                {
                    // Sharing read only, no one appends while it is read, so its length holds.
                    await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    var whole = new byte[stream.Length];
                    await stream.ReadExactlyAsync(whole, cancellationToken);
                    return whole;
                },
                delay,
                cancellationToken);
        }
        catch (FileNotFoundException)
        {
            return new LedgerLoad([], 0);
        }
        catch (DirectoryNotFoundException)
        {
            return new LedgerLoad([], 0);
        }

        return Parse(bytes);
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
    public static byte[] Line(LedgerRecord record)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var json = new Utf8JsonWriter(buffer);
        WriteLine(buffer, json, record);
        return buffer.WrittenSpan.ToArray();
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
        var records = new List<LedgerRecord>();
        var setAside = 0;
        var start = 0;
        while (start < bytes.Length)
        {
            var end = bytes[start..].IndexOf((byte)'\n');
            if (end < 0)
            {
                // No line break: the write was cut short.
                setAside++;
                break;
            }

            var line = bytes.Slice(start, end).TrimEnd((byte)'\r');
            start += end + 1;
            if (line.IsEmpty)
            {
                continue;
            }

            if (ParseLine(line) is { } record)
            {
                records.Add(record);
            }
            else
            {
                setAside++;
            }
        }

        return new LedgerLoad(records, setAside);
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

    private static LedgerRecord? ParseLine(ReadOnlySpan<byte> line)
    {
        try
        {
            var header = JsonSerializer.Deserialize(line, LedgerJsonContext.Default.LedgerHeader);
            if (header?.Kind is not { } kind || !LedgerKinds.All.Contains(kind) || header.Format != LedgerRecord.CurrentFormat)
            {
                return null;
            }

            return JsonSerializer.Deserialize(line, LedgerJsonContext.Default.LedgerRecord);
        }
        catch (Exception e) when (e is JsonException or FormatException or DecoderFallbackException)
        {
            return null;
        }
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
