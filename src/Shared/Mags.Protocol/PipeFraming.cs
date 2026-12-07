using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Mags.Protocol;

/// <summary>
/// A message's frame on the pipe (docs/app-pipe.md "The Messages"): its length as 4 bytes, little-endian, then that many
/// bytes of UTF-8 JSON, through the direction's own context. A length over <see cref="MaxLength"/> is refused before
/// anything is allocated for it, so that a client can't make the app allocate without limit.
/// </summary>
public static class PipeFraming
{
    /// <summary>The longest message either side takes, in bytes of JSON.</summary>
    public const int MaxLength = 64 * 1024;

    private const int PrefixLength = sizeof(int);

    /// <summary>Reads the next message the app sent; null when it closed the pipe before a new message began.</summary>
    /// <exception cref="PipeProtocolException">The length is not above 0 or over the bound, or the JSON is no message
    /// of the app's this build knows.</exception>
    /// <exception cref="EndOfStreamException">The pipe closed within a message.</exception>
    public static Task<AppMessage?> ReadAppMessageAsync(Stream stream, CancellationToken cancellationToken) =>
        ReadAsync(stream, AppMessageJsonContext.Default.AppMessage, cancellationToken);

    /// <summary>Reads the next message the UI sent; null when it closed the pipe before a new message began.</summary>
    /// <exception cref="PipeProtocolException">The length is not above 0 or over the bound, or the JSON is no message
    /// of the UI's this build knows.</exception>
    /// <exception cref="EndOfStreamException">The pipe closed within a message.</exception>
    public static Task<UiMessage?> ReadUiMessageAsync(Stream stream, CancellationToken cancellationToken) =>
        ReadAsync(stream, UiMessageJsonContext.Default.UiMessage, cancellationToken);

    /// <summary>Writes the app's <paramref name="message"/> as one frame, in one write.</summary>
    /// <exception cref="PipeProtocolException">The message is over the bound, so that it is never sent.</exception>
    public static Task WriteAsync(Stream stream, AppMessage message, CancellationToken cancellationToken) =>
        WriteAsync(stream, message, AppMessageJsonContext.Default.AppMessage, cancellationToken);

    /// <summary>Writes the UI's <paramref name="message"/> as one frame, in one write.</summary>
    /// <exception cref="PipeProtocolException">The message is over the bound, so that it is never sent.</exception>
    public static Task WriteAsync(Stream stream, UiMessage message, CancellationToken cancellationToken) =>
        WriteAsync(stream, message, UiMessageJsonContext.Default.UiMessage, cancellationToken);

    private static async Task<T?> ReadAsync<T>(Stream stream, JsonTypeInfo<T> type, CancellationToken cancellationToken)
        where T : class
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
            throw new PipeProtocolException(RefusalReason.LengthOutsideBound, "The message's length is outside the bound");
        }

        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancellationToken);
        try
        {
            return JsonSerializer.Deserialize(body, type)
                ?? throw new PipeProtocolException(RefusalReason.NotAMessage, "The message is empty");
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new PipeProtocolException(RefusalReason.NotAMessage, "The message was not understood");
        }
    }

    private static async Task WriteAsync<T>(Stream stream, T message, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(message, type);
        if (json.Length > MaxLength)
        {
            throw new PipeProtocolException(RefusalReason.LengthOutsideBound, "The message's length is outside the bound");
        }

        var frame = new byte[PrefixLength + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, json.Length);
        json.CopyTo(frame, PrefixLength);
        await stream.WriteAsync(frame, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }
}

/// <summary>
/// A message that breaks the protocol: the connection is closed with a refusal of <see cref="Reason"/>.
/// <see cref="Exception.Message"/> is for the log alone, and holds no value from the message.
/// </summary>
public sealed class PipeProtocolException(RefusalReason reason, string message) : Exception(message)
{
    /// <summary>Why the message breaks the protocol, which the refusal carries.</summary>
    public RefusalReason Reason { get; } = reason;
}
