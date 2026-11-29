using Quartermaster.Game.Telemetry.Grpc;

namespace Quartermaster.Tests.Game.Telemetry.Grpc;

public class GrpcFramingTests
{
    [Fact]
    public void Frame_AMessage_HasAFlagAndItsLengthBigEndianFirst()
    {
        Assert.Equal([0, 0, 0, 0, 3, 1, 2, 3], GrpcFraming.Frame([1, 2, 3]));
        Assert.Equal([0, 0, 0, 0, 0], GrpcFraming.Frame([]));
    }

    [Fact]
    public void Frame_ALongMessage_HasItsLengthInFourBytes()
    {
        var framed = GrpcFraming.Frame(new byte[0x0102]);

        Assert.Equal([0, 0, 0, 1, 2], framed[..5]);
        Assert.Equal(5 + 0x0102, framed.Length);
    }

    [Fact]
    public async Task ReadAsync_MessagesSplitAcrossReads_AreReadWhole()
    {
        var reader = new GrpcFrameReader(new TrickleStream(FakeGrpc.Body([1, 2, 3], [], [9])));

        Assert.Equal([1, 2, 3], (await reader.ReadAsync(CancellationToken.None))?.ToArray());
        Assert.Equal(Array.Empty<byte>(), (await reader.ReadAsync(CancellationToken.None))?.ToArray());
        Assert.Equal([9], (await reader.ReadAsync(CancellationToken.None))?.ToArray());
        Assert.Null(await reader.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ReadAsync_TheNextMessage_IsWrittenOverTheLast()
    {
        var reader = new GrpcFrameReader(new TrickleStream(FakeGrpc.Body([1, 2, 3], [7, 8, 9])));

        var first = (await reader.ReadAsync(CancellationToken.None))!.Value;
        var second = (await reader.ReadAsync(CancellationToken.None))!.Value;

        // One buffer: what the first read gave now holds the second message, so that a caller copies what it keeps.
        Assert.Equal([7, 8, 9], first.ToArray());
        Assert.Equal([7, 8, 9], second.ToArray());
    }

    [Fact]
    public async Task ReadAsync_AMessageLongerThanTheBuffer_IsReadWhole()
    {
        var longer = Enumerable.Range(0, 40_000).Select(i => (byte)i).ToArray();
        var reader = new GrpcFrameReader(new TrickleStream(FakeGrpc.Body([1], longer, [2])));

        Assert.Equal([1], (await reader.ReadAsync(CancellationToken.None))?.ToArray());
        Assert.Equal(longer, (await reader.ReadAsync(CancellationToken.None))?.ToArray());
        Assert.Equal([2], (await reader.ReadAsync(CancellationToken.None))?.ToArray());
    }

    [Theory]
    [InlineData(new byte[] { 0, 0, 0 })] // Inside the prefix.
    [InlineData(new byte[] { 0, 0, 0, 0, 3, 1, 2 })] // Inside the message.
    [InlineData(new byte[] { 1, 0, 0, 0, 1, 5 })] // Compressed.
    [InlineData(new byte[] { 0, 0x7F, 0, 0, 0 })] // Longer than the most allowed.
    public async Task ReadAsync_ABrokenBody_Throws(byte[] body)
    {
        var reader = new GrpcFrameReader(new TrickleStream(body));

        await Assert.ThrowsAsync<InvalidDataException>(async () => await reader.ReadAsync(CancellationToken.None));
    }
}
