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

        Assert.Equal([1, 2, 3], await reader.ReadAsync(CancellationToken.None));
        Assert.Equal(Array.Empty<byte>(), await reader.ReadAsync(CancellationToken.None));
        Assert.Equal([9], await reader.ReadAsync(CancellationToken.None));
        Assert.Null(await reader.ReadAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(new byte[] { 0, 0, 0 })] // Inside the prefix.
    [InlineData(new byte[] { 0, 0, 0, 0, 3, 1, 2 })] // Inside the message.
    [InlineData(new byte[] { 1, 0, 0, 0, 1, 5 })] // Compressed.
    [InlineData(new byte[] { 0, 0x7F, 0, 0, 0 })] // Longer than the most allowed.
    public async Task ReadAsync_ABrokenBody_Throws(byte[] body)
    {
        var reader = new GrpcFrameReader(new TrickleStream(body));

        await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAsync(CancellationToken.None));
    }
}
