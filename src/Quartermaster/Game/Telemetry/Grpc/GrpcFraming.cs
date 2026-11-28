using System.Buffers.Binary;

namespace Quartermaster.Game.Telemetry.Grpc;

/// <summary>
/// gRPC's framing of a message on HTTP/2: a 5-byte prefix of a compression flag and the message's length,
/// big-endian, then the message (ADR 0004). The app asks for no compression, so a compressed message is
/// an error.
/// </summary>
internal static class GrpcFraming
{
    /// <summary>The prefix's length: one flag byte and four length bytes.</summary>
    public const int PrefixLength = 5;

    /// <summary>
    /// The longest message read, 4 MB as gRPC's own default, so that a broken length never costs more
    /// memory than that.
    /// </summary>
    public const int MaxMessageLength = 4 * 1024 * 1024;

    /// <summary>A message with its prefix, uncompressed.</summary>
    public static byte[] Frame(ReadOnlySpan<byte> message)
    {
        var framed = new byte[PrefixLength + message.Length];
        BinaryPrimitives.WriteUInt32BigEndian(framed.AsSpan(1), (uint)message.Length);
        message.CopyTo(framed.AsSpan(PrefixLength));
        return framed;
    }
}

/// <summary>
/// Reads gRPC messages from a response body, one at a time. A body that ends inside a message, a
/// compressed message and one longer than <see cref="GrpcFraming.MaxMessageLength"/> throw
/// <see cref="InvalidDataException"/>.
/// </summary>
internal sealed class GrpcFrameReader
{
    private readonly Stream _body;
    private readonly byte[] _prefix = new byte[GrpcFraming.PrefixLength];

    public GrpcFrameReader(Stream body)
    {
        _body = body;
    }

    /// <summary>The next message; null when the body ends between messages.</summary>
    public async Task<byte[]?> ReadAsync(CancellationToken cancellationToken)
    {
        var read = await _body.ReadAtLeastAsync(_prefix, _prefix.Length, throwOnEndOfStream: false, cancellationToken);
        if (read == 0)
        {
            return null;
        }

        if (read < _prefix.Length)
        {
            throw new InvalidDataException($"The body ends {read} bytes into a message's prefix.");
        }

        if (_prefix[0] != 0)
        {
            throw new InvalidDataException($"A message has the compression flag {_prefix[0]}, though none was asked for.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(_prefix.AsSpan(1));
        if (length > GrpcFraming.MaxMessageLength)
        {
            throw new InvalidDataException($"A message of {length} bytes is longer than {GrpcFraming.MaxMessageLength}.");
        }

        var message = new byte[length];
        read = await _body.ReadAtLeastAsync(message, message.Length, throwOnEndOfStream: false, cancellationToken);
        if (read < message.Length)
        {
            throw new InvalidDataException($"The body ends {read} bytes into a message of {length}.");
        }

        return message;
    }
}
