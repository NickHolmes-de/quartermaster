using System.Buffers;
using System.Text;
using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry;

/// <summary>
/// Finds the telemetry service's <c>FileDescriptorProto</c>s packed inside <c>StarCitizen.exe</c>
/// (ADR 0004). The file is read in chunks, so that a 175 MB exe
/// costs a buffer, not its size in memory.
/// </summary>
internal static class DescriptorSearch
{
    /// <summary>The folder the telemetry service's <c>.proto</c> files are in, as the UTF-8 bytes it is searched for.</summary>
    public static ReadOnlySpan<byte> FolderPrefix => "sc/game/telemetry/v1/"u8;

    /// <summary>How much is read at a time.</summary>
    internal const int DefaultChunkSize = 4 << 20;

    /// <summary>The most a descriptor may take, so that a false start cannot read the whole file.</summary>
    internal const int MaxDescriptorSize = 1 << 20;

    private const byte NameTag = 0x0A; // Field 1, the file's name, length-delimited.
    private const int MaxNameLength = 0x7F; // So that the name's length is one byte.

    /// <summary>The folder as a string, for a decoded file's name.</summary>
    private static readonly string FolderName = Encoding.UTF8.GetString(FolderPrefix);

    private static ReadOnlySpan<byte> ProtoExtension => ".proto"u8;

    /// <summary>
    /// The descriptors found, each still encoded, one per file name, in the order first found. A
    /// descriptor that does not decode is passed over, so that a patch that breaks one leaves the others.
    /// Of two with the same name the longer is kept, so that a stray copy of the name that happens to
    /// decode as an empty file never hides the real one.
    /// </summary>
    public static IReadOnlyList<byte[]> Find(Stream exe, CancellationToken cancellationToken) =>
        Find(exe, DefaultChunkSize, cancellationToken);

    internal static IReadOnlyList<byte[]> Find(Stream exe, int chunkSize, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        // One window for every candidate, rented, so that a patch's many candidates don't each cost up to 1 MB.
        var window = ArrayPool<byte>.Shared.Rent(MaxDescriptorSize);
        try
        {
            foreach (var start in Candidates(exe, chunkSize, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Measure(exe, start, window) is not { } descriptor)
                {
                    continue;
                }

                var (name, bytes) = descriptor;
                if (!found.TryGetValue(name, out var earlier))
                {
                    names.Add(name);
                    found[name] = bytes;
                }
                else if (bytes.Length > earlier.Length)
                {
                    found[name] = bytes;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(window);
        }

        return names.Select(name => found[name]).ToList();
    }

    /// <summary>
    /// The offsets where a file's name under <see cref="FolderPrefix"/> follows the name's tag and its
    /// length, which is where a descriptor starts. The same name as a plain string, or as an import
    /// inside another descriptor, has another byte before it, and is not a candidate.
    /// </summary>
    private static List<long> Candidates(Stream exe, int chunkSize, CancellationToken cancellationToken)
    {
        // Each chunk starts with the end of the one before, so that a name across two chunks, with its
        // tag and length, is found whole.
        // Rented, as the window is, so that a search puts no 4 MB array on the large object heap.
        var overlap = 2 + MaxNameLength;
        var buffer = ArrayPool<byte>.Shared.Rent(chunkSize + overlap);
        try
        {
            return Candidates(exe, chunkSize, overlap, buffer, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static List<long> Candidates(Stream exe, int chunkSize, int overlap, byte[] buffer, CancellationToken cancellationToken)
    {
        var candidates = new List<long>();
        exe.Position = 0;
        long bufferStart = 0;
        var kept = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = exe.ReadAtLeast(buffer.AsSpan(kept, chunkSize), chunkSize, throwOnEndOfStream: false);
            var length = kept + read;
            var span = buffer.AsSpan(0, length);
            var from = 0;
            while (from < length)
            {
                var hit = span[from..].IndexOf(FolderPrefix);
                if (hit < 0)
                {
                    break;
                }

                hit += from;
                if (IsNameStart(span, hit) is { } start && !candidates.Contains(bufferStart + start))
                {
                    candidates.Add(bufferStart + start);
                }

                from = hit + 1;
            }

            if (read < chunkSize)
            {
                return candidates;
            }

            kept = Math.Min(overlap, length);
            span[(length - kept)..].CopyTo(buffer);
            bufferStart += length - kept;
        }
    }

    /// <summary>
    /// The offset of the tag, when the name at <paramref name="hit"/> has the tag and its length before
    /// it, and ends in <c>.proto</c> within the bytes the length gives; otherwise null, as for a name
    /// whose end is past the buffer, which the next chunk sees whole.
    /// </summary>
    private static int? IsNameStart(ReadOnlySpan<byte> span, int hit)
    {
        if (hit < 2 || span[hit - 2] != NameTag)
        {
            return null;
        }

        var length = span[hit - 1];
        if (length is <= 0 or > MaxNameLength || hit + length > span.Length)
        {
            return null;
        }

        return span.Slice(hit, length).EndsWith(ProtoExtension) ? hit - 2 : null;
    }

    /// <summary>
    /// The descriptor that starts at the offset: the longest run of a file's fields that decodes as a
    /// whole, since a descriptor carries no length of its own. Null when none does. The bytes are read into
    /// <paramref name="buffer"/>, of at least <see cref="MaxDescriptorSize"/>, and the descriptor found is copied out.
    /// </summary>
    private static (string Name, byte[] Bytes)? Measure(Stream exe, long start, byte[] buffer)
    {
        var window = buffer.AsSpan(0, (int)Math.Min(MaxDescriptorSize, exe.Length - start));
        exe.Position = start;
        exe.ReadExactly(window);

        // A byte after the descriptor can read as one more field, so shorter runs are tried in turn.
        var ends = DescriptorDecoder.FileFieldEnds(window);
        for (var i = ends.Count - 1; i >= 0; i--)
        {
            var bytes = window[..ends[i]];
            try
            {
                var file = DescriptorDecoder.DecodeFile(bytes);
                return file.Name.StartsWith(FolderName, StringComparison.Ordinal) ? (file.Name, bytes.ToArray()) : null;
            }
            catch (InvalidDataException)
            {
                // A shorter run may decode.
            }
        }

        return null;
    }
}
