using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mags.Logging;

namespace Mags.Voice.Llm;

/// <summary>
/// <c>transcript.jsonl</c> in the app's folder (docs/app-files.md "The Transcript", DATA-30): one line an exchange,
/// always appended, with no bound and no rotation. Only a build published with the transcript makes one; in any other
/// nothing constructs it. A line that can't be written is dropped, and the log names the exception's type alone, never
/// the line (DATA-6, DATA-19).
/// </summary>
/// <param name="path">The file's full path.</param>
public sealed class TranscriptFile(string path, AppLog log)
{
    /// <summary>The file's name in the app's folder.</summary>
    public const string Name = "transcript.jsonl";

    /// <summary>
    /// The options of a line: snake case, a field with no value left out, and the relaxed encoder, so that a quote or an
    /// apostrophe in the SQL or the words reads as itself; the file is only ever read as text, never put in a page.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly TranscriptJson Json = new(Options);
    private readonly Lock _lock = new();

    /// <summary>
    /// Appends <paramref name="line"/> as one line, handed to Windows and not forced to the disk, so that the exchange's
    /// end never waits on the disk; a line lost to a power cut costs the developer one exchange's record.
    /// </summary>
    public void Append(TranscriptLine line)
    {
        var bytes = Line(line);
        lock (_lock)
        {
            try
            {
                using var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                file.Write(bytes);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log.Error("A line of the transcript could not be written", e);
            }
        }
    }

    /// <summary>The line's UTF-8 JSON with its line break.</summary>
    internal static byte[] Line(TranscriptLine line)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(line, Json.TranscriptLine);
        var bytes = new byte[json.Length + 1];
        json.CopyTo(bytes, 0);
        bytes[^1] = (byte)'\n';
        return bytes;
    }
}

/// <summary>The source-generated JSON context of the transcript's line, and of nothing else.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TranscriptLine))]
internal sealed partial class TranscriptJson : JsonSerializerContext;
