using System.Buffers.Binary;
using System.Text.Json;

namespace Quartermaster.Protocol;

/// <summary>
/// A message's frame on the pipe (docs/app-pipe.md "The Messages"): its length as 4 bytes, little-endian, then that many
/// bytes of UTF-8 JSON. A length over <see cref="MaxLength"/> is refused before anything is allocated for it, so that a
/// client can't make the app allocate without limit.
/// </summary>
public static class PipeFraming
{
    /// <summary>The protocol's version, which each side's <see cref="Hello"/> carries.</summary>
    public const int Version = 1;

    /// <summary>The longest message either side takes, in bytes of JSON.</summary>
    public const int MaxLength = 64 * 1024;

    private const int PrefixLength = sizeof(int);

    /// <summary>
    /// Reads the next message; null when the other side closed the pipe before a new message began.
    /// </summary>
    /// <exception cref="PipeProtocolException">The length is not above 0 or over the bound, or the JSON is no message
    /// this build knows.</exception>
    /// <exception cref="EndOfStreamException">The pipe closed within a message.</exception>
    public static async Task<PipeMessage?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var prefix = new byte[PrefixLength];
        var read = await stream.ReadAtLeastAsync(prefix, PrefixLength, throwOnEndOfStream: false, cancellationToken);
        if (read == 0)
        {
            return null;
        }

        if (read < PrefixLength)
        {
            throw new EndOfStreamException();
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is <= 0 or > MaxLength)
        {
            throw new PipeProtocolException("The message's length is outside the bound");
        }

        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancellationToken);
        try
        {
            return JsonSerializer.Deserialize(body, PipeJsonContext.Default.PipeMessage)
                ?? throw new PipeProtocolException("The message is empty");
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new PipeProtocolException("The message was not understood");
        }
    }

    /// <summary>Writes <paramref name="message"/> as one frame, in one write.</summary>
    /// <exception cref="PipeProtocolException">The message is over the bound, so that it is never sent.</exception>
    public static async Task WriteAsync(Stream stream, PipeMessage message, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(message, PipeJsonContext.Default.PipeMessage);
        if (json.Length > MaxLength)
        {
            throw new PipeProtocolException("The message's length is outside the bound");
        }

        var frame = new byte[PrefixLength + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, json.Length);
        json.CopyTo(frame, PrefixLength);
        await stream.WriteAsync(frame, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }
}

/// <summary>
/// A message that breaks the protocol: the connection is closed with <see cref="Exception.Message"/> as the reason,
/// which is one of the protocol's own sentences and holds no value from the message.
/// </summary>
public sealed class PipeProtocolException : Exception
{
    public PipeProtocolException()
    {
    }

    public PipeProtocolException(string message)
        : base(message)
    {
    }

    public PipeProtocolException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
