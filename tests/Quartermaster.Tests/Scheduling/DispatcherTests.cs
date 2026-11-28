using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.Tests.Scheduling;

public sealed class DispatcherTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly Dispatcher _dispatcher;

    public DispatcherTests()
    {
        _dispatcher = new Dispatcher(new AppLog(_logText, TimeProvider.System, profile: null));
    }

    public void Dispose() => _logText.Dispose();

    [Fact]
    public async Task RunAsync_AnAfterBatchThrows_LogsItAndRunsLaterItems()
    {
        var batches = 0;
        var ran = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ValueTask AfterBatch(CancellationToken _)
        {
            if (++batches == 1)
            {
                throw new InvalidOperationException("Once.");
            }

            return ValueTask.CompletedTask;
        }

        _dispatcher.Post(() => { });
        var run = _dispatcher.RunAsync(AfterBatch, TestContext.Current.CancellationToken);
        await Eventually(() => batches >= 1);

        _dispatcher.Post(ran.SetResult);
        await ran.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        _dispatcher.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Contains("A batch's output failed: InvalidOperationException", _logText.ToString(), StringComparison.Ordinal);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition was not met in 10 seconds.");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }
}
