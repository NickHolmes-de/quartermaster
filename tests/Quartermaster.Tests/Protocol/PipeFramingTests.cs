using System.Buffers.Binary;
using System.Text;
using Quartermaster.Protocol;

namespace Quartermaster.Tests.Protocol;

public sealed class PipeFramingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WriteAsync_ThenReadAsync_GivesTheMessageBack()
    {
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, new Refused("A reason"), Token);
        stream.Position = 0;

        Assert.Equal(new Refused("A reason"), await PipeFraming.ReadAsync(stream, Token));
        Assert.Null(await PipeFraming.ReadAsync(stream, Token));
    }

    [Fact]
    public async Task WriteAsync_WritesLengthThenJson()
    {
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, new Hello(1), Token);

        var bytes = stream.ToArray();
        Assert.Equal(bytes.Length - 4, BinaryPrimitives.ReadInt32LittleEndian(bytes));
        Assert.Equal("""{"type":"hello","version":1}""", Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(PipeFraming.MaxLength + 1)]
    public async Task ReadAsync_LengthOutsideTheBound_Throws(int length)
    {
        var prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, length);
        using var stream = new MemoryStream(prefix);

        await Assert.ThrowsAsync<PipeProtocolException>(() => PipeFraming.ReadAsync(stream, Token));
    }

    [Theory]
    [InlineData("""{"type":"unknown"}""")]
    [InlineData("""{"version":1}""")]
    [InlineData("not json")]
    public async Task ReadAsync_JsonNoMessage_Throws(string json)
    {
        using var stream = Frame(Encoding.UTF8.GetBytes(json));

        await Assert.ThrowsAsync<PipeProtocolException>(() => PipeFraming.ReadAsync(stream, Token));
    }

    [Fact]
    public async Task ReadAsync_PipeClosedWithinMessage_ThrowsEndOfStream()
    {
        var prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, 10);
        using var stream = new MemoryStream([.. prefix, 1, 2]);

        await Assert.ThrowsAsync<EndOfStreamException>(() => PipeFraming.ReadAsync(stream, Token));
    }

    [Fact]
    public async Task WriteAsync_MessageOverTheBound_ThrowsAndWritesNothing()
    {
        using var stream = new MemoryStream();

        await Assert.ThrowsAsync<PipeProtocolException>(
            () => PipeFraming.WriteAsync(stream, new Refused(new string('x', PipeFraming.MaxLength)), Token));
        Assert.Equal(0, stream.Length);
    }

    private static MemoryStream Frame(byte[] body)
    {
        var frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
        body.CopyTo(frame, 4);
        return new MemoryStream(frame);
    }
}
