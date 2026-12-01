using Quartermaster.Voice.Native;

namespace Quartermaster.Tests.Voice;

public sealed class SampleRingTests : IDisposable
{
    private readonly SampleRing _ring = new(capacity: 8);

    public void Dispose() => _ring.Dispose();

    private static float Sample(short value) => value / (float)short.MaxValue;

    private short[] ReadAll()
    {
        var into = new short[_ring.Count];
        Assert.Equal(into.Length, _ring.Read(into));
        return into;
    }

    [Fact]
    public void Write_AcrossTheRingsEnd_KeepsTheOrder()
    {
        _ring.Write([Sample(1), Sample(2), Sample(3), Sample(4), Sample(5), Sample(6)], CancellationToken.None);
        Assert.Equal([1, 2, 3, 4], ReadAll()[..4]);

        // The ring holds 5 and 6, and the next writes wrap round its end.
        _ring.Write([Sample(7), Sample(8), Sample(9), Sample(10)], CancellationToken.None);
        _ring.Write([Sample(11), Sample(12)], CancellationToken.None);

        Assert.Equal([7, 8, 9, 10, 11, 12], ReadAll());
    }

    [Fact]
    public void Write_ConvertsTo16BitClippingAtTheLimits()
    {
        _ring.Write([0f, 0.5f, -0.5f, 2f, -2f], CancellationToken.None);

        Assert.Equal([0, 16384, -16384, short.MaxValue, -short.MaxValue], ReadAll());
    }

    [Fact]
    public void Read_IntoLessRoom_TakesTheOldestAndLeavesTheRest()
    {
        _ring.Write([Sample(1), Sample(2), Sample(3)], CancellationToken.None);
        var into = new short[2];

        Assert.Equal(2, _ring.Read(into));
        Assert.Equal([1, 2], into);
        Assert.Equal(1, _ring.Count);
    }

    [Fact]
    public async Task Write_MoreThanTheRingHolds_WaitsUntilItIsRead()
    {
        var samples = Enumerable.Range(1, 12).Select(i => Sample((short)i)).ToArray();
        var write = Task.Run(() => _ring.Write(samples, CancellationToken.None), TestContext.Current.CancellationToken);

        await WaitUntil(() => _ring.Count == 8);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(write.IsCompleted);

        var first = new short[8];
        _ring.Read(first);
        await write.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], first);
        Assert.Equal([9, 10, 11, 12], ReadAll());
    }

    [Fact]
    public async Task Write_AFullRingCancelled_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        var write = Task.Run(() => _ring.Write(new float[12], cancellation.Token), TestContext.Current.CancellationToken);
        await WaitUntil(() => _ring.Count == 8);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => write.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task End_ZeroesTheRingAndLetsAWaitingWriteReturn()
    {
        var write = Task.Run(() => _ring.Write(Enumerable.Repeat(0.25f, 12).ToArray(), CancellationToken.None), TestContext.Current.CancellationToken);
        await WaitUntil(() => _ring.Count == 8);
        Assert.Contains(_ring.Memory.ToArray(), sample => sample != 0);

        _ring.End();
        await write.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.All(_ring.Memory.ToArray(), sample => Assert.Equal(0, sample));
        Assert.Equal(0, _ring.Count);
        Assert.True(_ring.Drained.WaitOne(0));

        _ring.Write([Sample(1)], CancellationToken.None);
        Assert.Equal(0, _ring.Count);
    }

    [Fact]
    public void Settle_DrainedOnlyWhenNothingWaitsAndTheDeviceIsDone()
    {
        Assert.True(_ring.Drained.WaitOne(0));
        _ring.Write([Sample(1)], CancellationToken.None);
        Assert.False(_ring.Drained.WaitOne(0));

        _ring.Settle(devicePlaying: false);
        Assert.False(_ring.Drained.WaitOne(0));

        ReadAll();
        _ring.Settle(devicePlaying: true);
        Assert.False(_ring.Drained.WaitOne(0));

        _ring.Settle(devicePlaying: false);
        Assert.True(_ring.Drained.WaitOne(0));
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition was not met in time");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }
}
