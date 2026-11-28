using System.Threading.Channels;
using Quartermaster.Logging;

namespace Quartermaster.Scheduling;

/// <summary>
/// The one loop that runs every work item touching state, one at a time, so that no state
/// needs a lock. Any thread may post to it.
/// </summary>
internal sealed class Dispatcher(AppLog log)
{
    private readonly Channel<Action> _items = Channel.CreateUnbounded<Action>(
        new UnboundedChannelOptions { SingleReader = true });

    /// <summary>
    /// Queues a work item. An item posted after <see cref="Complete"/> is dropped.
    /// </summary>
    public void Post(Action item) => _items.Writer.TryWrite(item);

    /// <summary>
    /// Ends the loop once the items already posted have run.
    /// </summary>
    public void Complete() => _items.Writer.TryComplete();

    /// <summary>
    /// Runs the items in the order posted until <see cref="Complete"/>. After each batch of items that were
    /// waiting, it awaits <paramref name="afterBatch"/>, which sends what they queued, so that only this loop
    /// writes to its output. An item or an <paramref name="afterBatch"/> that throws is logged, and the loop goes on.
    /// </summary>
    public async Task RunAsync(Func<CancellationToken, ValueTask> afterBatch, CancellationToken cancellationToken)
    {
        while (await _items.Reader.WaitToReadAsync(cancellationToken))
        {
            while (_items.Reader.TryRead(out var item))
            {
                try
                {
                    item();
                }
                catch (Exception e)
                {
                    log.Error("A work item failed", e);
                }
            }

            try
            {
                await afterBatch(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                log.Error("A batch's output failed", e);
            }
        }
    }
}
