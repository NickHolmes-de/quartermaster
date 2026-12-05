using System.Buffers;
using System.Text.Json;
using Quartermaster.Logging;

namespace Quartermaster.Ledger;

/// <summary>
/// Queues the records the recorder makes and appends them to the ledger after each batch of the dispatcher, all
/// of a batch in one write (docs/app-files.md "The Ledger's File"). A record leaves the queue only once it is on the
/// disk (DATA-8), so that a write that fails leaves its records for the next batch. <see cref="Add"/> and
/// <see cref="WriteAsync"/> are called only on the dispatcher's loop, so that the queue needs no lock.
/// </summary>
public sealed class LedgerWriter(string path, Func<TimeSpan, CancellationToken, Task> delay, AppLog log)
{
    private readonly List<LedgerRecord> _queue = [];

    /// <summary>The batch's bytes, kept and reset for each batch, so that a batch makes no new buffer.</summary>
    private readonly ArrayBufferWriter<byte> _bytes = new();

    /// <summary>The writer over <see cref="_bytes"/>, made with the first batch and kept with it.</summary>
    private Utf8JsonWriter? _json;

    /// <summary>The records on the disk, since the app started.</summary>
    public int Written { get; private set; }

    /// <summary>The records still in the queue.</summary>
    public int Unwritten => _queue.Count;

    /// <summary>Whether the last write failed, so that the tray can show a problem. Setting it raises <see cref="FailingChanged"/> when it changes.</summary>
    public bool IsFailing
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            FailingChanged?.Invoke();
        }
    }

    /// <summary>Raised when <see cref="IsFailing"/> changes.</summary>
    public event Action? FailingChanged;

    public void Add(LedgerRecord record) => _queue.Add(record);

    /// <summary>
    /// Appends the queued records. A failure, a busy file that stays busy included, is logged by the exception's
    /// type (DATA-6), once for each run of failures, and the records stay queued. Any exception but a cancellation
    /// is such a failure, so that the tray shows the problem.
    /// </summary>
    public async ValueTask WriteAsync(CancellationToken cancellationToken)
    {
        if (_queue.Count == 0)
        {
            return;
        }

        var count = _queue.Count;
        _bytes.ResetWrittenCount();
        var json = _json ??= new Utf8JsonWriter(_bytes);
        json.Reset();
        foreach (var record in _queue)
        {
            LedgerFile.WriteLine(_bytes, json, record);
        }

        try
        {
            await LedgerFile.AppendAsync(path, _bytes.WrittenMemory, delay, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!IsFailing)
            {
                log.Warning($"The ledger can't be written, so {count} records wait: {e.GetType().Name}");
            }

            IsFailing = true;
            return;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Unexpected, so logged with the method that raised it (DATA-6), and shown as the same problem.
            if (!IsFailing)
            {
                log.Error($"The ledger can't be written, so {count} records wait", e);
            }

            IsFailing = true;
            return;
        }

        _queue.RemoveRange(0, count);
        Written += count;
        log.Debug($"Recorded {count} records");
        IsFailing = false;
    }
}
