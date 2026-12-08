using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Mags.Protocol;

/// <summary>
/// A message's frame on the pipe (docs/app-pipe.md "The Messages"): its length as 4 bytes, little-endian, then that many
/// bytes of UTF-8 JSON, through the direction's own context. A length over <see cref="MaxLength"/> is refused before
/// anything is allocated for it, so that a client can't make the app allocate without limit. Internal, so that a
/// message is read and written only through an end, <see cref="UiEnd"/> or <see cref="AppEnd"/>.
/// </summary>
internal static class PipeFraming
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
            throw new PipeProtocolException(RefusalReason.LengthOutsideBound);
        }

        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancellationToken);
        try
        {
            return JsonSerializer.Deserialize(body, type)
                ?? throw new PipeProtocolException(RefusalReason.NotAMessage);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new PipeProtocolException(RefusalReason.NotAMessage);
        }
    }

    private static async Task WriteAsync<T>(Stream stream, T message, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(message, type);
        if (json.Length > MaxLength)
        {
            throw new PipeProtocolException(RefusalReason.LengthOutsideBound);
        }

        var frame = new byte[PrefixLength + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, json.Length);
        json.CopyTo(frame, PrefixLength);
        await stream.WriteAsync(frame, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }
}

/// <summary>The length of a message as the pipe writes it, so that a message built to fit can be checked against the bound.</summary>
public static class MessageLength
{
    /// <summary>The longest message either side takes, in bytes of JSON.</summary>
    public const int Max = PipeFraming.MaxLength;

    /// <summary>
    /// The bytes of JSON <paramref name="message"/> is written as, escapes included: the protocol's JSON writes an
    /// apostrophe or a character outside ASCII as a six-byte escape.
    /// </summary>
    public static int Of(AppMessage message) =>
        JsonSerializer.SerializeToUtf8Bytes(message, AppMessageJsonContext.Default.AppMessage).Length;

    /// <summary>
    /// The bytes of JSON <paramref name="line"/> takes as an element of a <see cref="AppMessage.Conversation"/>'s lines,
    /// with no <c>type</c>, so that a history can sum its lines' lengths rather than write itself whole at each line.
    /// </summary>
    public static int OfLine(AppMessage.ConversationLine line) =>
        JsonSerializer.SerializeToUtf8Bytes(line, AppMessageJsonContext.Default.ConversationLine).Length;
}

/// <summary>
/// A message that breaks the protocol: the connection is closed with a refusal of <see cref="Reason"/>.
/// <see cref="Exception.Message"/> is the reason's sentence for the log, and holds no value from the message.
/// </summary>
public sealed class PipeProtocolException(RefusalReason reason) : Exception(reason.Sentence)
{
    /// <summary>Why the message breaks the protocol, which the refusal carries.</summary>
    public RefusalReason Reason { get; } = reason;
}
