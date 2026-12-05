using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Quartermaster.Voice.Speaking;

/// <summary>
/// The prerecorded clips in <c>clips\</c> in the app's folder (docs/voice-speaking.md "The Clips"): one 24 kHz mono
/// 16-bit WAV file a clip, named by its name, and <c>clips.txt</c> beside them, a line a clip of its name, the SHA-256
/// of its words, the voice and the model's hash, so that a clip whose words or voice changed is made again and the rest
/// are kept. They stay out of the repo, since any copy of the app can make them again.
/// </summary>
/// <param name="folder">The <c>clips\</c> folder.</param>
public sealed class ClipFiles(string folder)
{
    /// <summary>The name of the clips' folder in the app's folder.</summary>
    public const string FolderName = "clips";

    /// <summary>The list of the clips made, beside them.</summary>
    public const string ListName = "clips.txt";

    /// <summary>The clips' rate, Kokoro's.</summary>
    public const int SampleRate = 24_000;

    /// <summary>The voice a clip is made with: its name, its speaker and the model's hash.</summary>
    public static string Voice => string.Create(CultureInfo.InvariantCulture, $"{SynthesisFiles.VoiceName}\t{SynthesisFiles.Model.Sha256}");

    /// <summary>The line <c>clips.txt</c> holds for a clip made with <see cref="Voice"/>.</summary>
    public static string Line(Clip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);

        // The words encoded and hashed on the stack; only the line is made a string.
        var length = Encoding.UTF8.GetByteCount(clip.Words);
        Span<byte> utf8 = length <= 512 ? stackalloc byte[length] : new byte[length];
        Encoding.UTF8.GetBytes(clip.Words, utf8);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(utf8, hash);
        return $"{clip.Name}\t{Convert.ToHexStringLower(hash)}\t{Voice}";
    }

    /// <summary>The clips of the table whose file is missing or whose line in <c>clips.txt</c> doesn't match.</summary>
    public IReadOnlyList<Clip> Stale()
    {
        var lines = ReadList();
        return [.. ClipTable.All.Where(c => !lines.Contains(Line(c)) || !File.Exists(PathOf(c.Name)))];
    }

    /// <summary>
    /// Makes every stale clip with the voice, writes <c>clips.txt</c> for the table, and returns how many were made.
    /// <paramref name="made"/> hears each clip's name once it is written.
    /// </summary>
    public int Make(ISpeechSynthesis voice, Action<string>? made = null)
    {
        ArgumentNullException.ThrowIfNull(voice);
        if (voice.SampleRate != SampleRate)
        {
            throw new InvalidOperationException("The voice's rate is not the clips' rate");
        }

        Directory.CreateDirectory(folder);
        var stale = Stale();
        foreach (var clip in stale)
        {
            var samples = new List<float>();
            var text = voice.Words.Prepare(SpokenText.ForVoice(clip.Words), out _);
            foreach (var sentence in SpokenText.Sentences(text))
            {
                voice.Speak(sentence, chunk =>
                {
                    samples.AddRange(chunk);
                    return true;
                });
            }

            WriteWave(PathOf(clip.Name), [.. samples]);
            made?.Invoke(clip.Name);
        }

        File.WriteAllLines(Path.Combine(folder, ListName), ClipTable.All.Select(Line), Encoding.UTF8);
        return stale.Count;
    }

    /// <summary>A clip's samples, or null when its file is missing or is not a 24 kHz mono 16-bit WAV file.</summary>
    public float[]? Load(string name)
    {
        try
        {
            // Read into a rented buffer, so that a clip over 85 KB is not put on the large object heap only to be
            // turned into its samples.
            using var file = File.OpenRead(PathOf(name));
            if (file.Length > int.MaxValue)
            {
                return null;
            }

            var length = (int)file.Length;
            var bytes = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                file.ReadExactly(bytes, 0, length);
                return ReadWave(bytes.AsSpan(0, length));
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(bytes);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A WAV file of 24 kHz mono 16-bit samples.</summary>
    public static void WriteWave(string path, ReadOnlySpan<float> samples)
    {
        var data = samples.Length * 2;
        var bytes = new byte[44 + data];
        var span = bytes.AsSpan();
        Encoding.ASCII.GetBytes("RIFF", span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + data);
        Encoding.ASCII.GetBytes("WAVEfmt ", span[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], SampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        Encoding.ASCII.GetBytes("data", span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], data);
        for (var i = 0; i < samples.Length; i++)
        {
            var value = (short)Math.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(span[(44 + (i * 2))..], value);
        }

        File.WriteAllBytes(path, bytes);
    }

    /// <summary>The samples of a WAV file's bytes, or null when they are not 24 kHz mono 16-bit PCM.</summary>
    public static float[]? ReadWave(ReadOnlySpan<byte> bytes) => ReadWave(bytes, SampleRate);

    /// <summary>The samples of a WAV file's bytes, or null when they are not mono 16-bit PCM at <paramref name="sampleRate"/>.</summary>
    public static float[]? ReadWave(ReadOnlySpan<byte> bytes, int sampleRate)
    {
        if (bytes.Length < 12 || !bytes[..4].SequenceEqual("RIFF"u8) || !bytes[8..12].SequenceEqual("WAVE"u8))
        {
            return null;
        }

        var formatSeen = false;
        var position = 12;
        while (position + 8 <= bytes.Length)
        {
            var id = bytes.Slice(position, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(bytes[(position + 4)..]);
            var body = position + 8;
            if (size < 0 || body + size > bytes.Length)
            {
                return null;
            }

            if (id.SequenceEqual("fmt "u8))
            {
                var format = bytes.Slice(body, size);
                formatSeen = size >= 16 &&
                    BinaryPrimitives.ReadInt16LittleEndian(format) == 1 &&
                    BinaryPrimitives.ReadInt16LittleEndian(format[2..]) == 1 &&
                    BinaryPrimitives.ReadInt32LittleEndian(format[4..]) == sampleRate &&
                    BinaryPrimitives.ReadInt16LittleEndian(format[14..]) == 16;
                if (!formatSeen)
                {
                    return null;
                }
            }
            else if (id.SequenceEqual("data"u8) && formatSeen)
            {
                var samples = new float[size / 2];
                for (var i = 0; i < samples.Length; i++)
                {
                    samples[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(body + (i * 2))..]) / (float)short.MaxValue;
                }

                return samples;
            }

            position = body + size + (size & 1);
        }

        return null;
    }

    private string PathOf(string name) => Path.Combine(folder, name + ".wav");

    private HashSet<string> ReadList()
    {
        try
        {
            return new HashSet<string>(File.ReadAllLines(Path.Combine(folder, ListName), Encoding.UTF8), StringComparer.Ordinal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
