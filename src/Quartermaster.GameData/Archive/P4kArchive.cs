using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Quartermaster.GameData.Archive;

/// <summary>
/// Reads files out of the game's <c>Data.p4k</c>, a ZIP64 archive whose entries are mostly ZStandard-compressed,
/// one entry at a time, so that a reader never unpacks the whole archive (ADR 0006, ADR 0018, docs/bindings.md "The Archive").
/// It opens the archive for reading only.
/// </summary>
public sealed class P4kArchive : IDisposable
{
    /// <summary>The archive's file in a channel's folder, which the places and the default bindings are read from.</summary>
    public const string FileName = "Data.p4k";

    private const uint Zip64LocatorSignature = 0x07064B50;
    private const uint Zip64EndOfDirectorySignature = 0x06064B50;
    private const uint DirectoryEntrySignature = 0x02014B50;
    private const uint LocalHeaderSignature = 0x04034B50;
    private const ushort Zip64ExtraField = 0x0001;
    private const ushort EncryptionExtraField = 0x5002;
    private const int ExtraFieldHeaderLength = 4;
    private const int DirectoryEntryLength = 46;
    private const int LocalHeaderLength = 30;
    private const int EndOfDirectoryLength = 22;
    private const int Zip64LocatorLength = 20;
    private const int Zip64EndOfDirectoryLength = 56;

    // The end-of-directory record is followed by its comment, at most 64 KiB, and the game's archive has a few
    // bytes more after it, so the search looks a little further back than the format needs.
    private const int EndSearchLength = 128 * 1024;

    private readonly FileStream _file;
    private readonly long _directoryOffset;
    private readonly long _directoryLength;

    private P4kArchive(FileStream file, long directoryOffset, long directoryLength, long entryCount)
    {
        _file = file;
        _directoryOffset = directoryOffset;
        _directoryLength = directoryLength;
        EntryCount = entryCount;
    }

    /// <summary>
    /// The number of entries the archive's directory holds.
    /// </summary>
    public long EntryCount { get; }

    /// <summary>
    /// Opens the archive at <paramref name="path"/> for reading, sharing it with a game that has it open.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not a ZIP64 archive.</exception>
    public static P4kArchive Open(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess);
        try
        {
            var (offset, length, count) = ReadEndOfDirectory(file);
            return new P4kArchive(file, offset, length, count);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Every entry in the archive's directory, in its order, read as the caller goes, so that a search that
    /// stops early reads no further.
    /// </summary>
    public IEnumerable<P4kEntry> ReadDirectory() => ReadDirectory(wanted: null);

    /// <summary>
    /// The entries in the archive's directory whose names <paramref name="wanted"/> takes, in its order, read as the
    /// caller goes. Each name is decoded onto the stack for <paramref name="wanted"/>, so that only a wanted entry's
    /// name becomes a string.
    /// </summary>
    /// <param name="wanted">Whether an entry's name is wanted; every entry is, without it.</param>
    /// <exception cref="InvalidDataException">A directory entry is damaged: no entry where one should be, or a wanted
    /// entry's extra field shorter than its header or running past its end.</exception>
    public IEnumerable<P4kEntry> ReadDirectory(EntryFilter? wanted)
    {
        // A stream of its own over the same file, so that reading an entry meanwhile moves nothing here.
        using var file = new FileStream(_file.Name, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan);
        file.Position = _directoryOffset;
        var end = _directoryOffset + _directoryLength;
        var variable = ArrayPool<byte>.Shared.Rent(1024);
        try
        {
            while (file.Position < end)
            {
                if (ReadDirectoryEntry(file, ref variable, wanted) is { } entry)
                {
                    yield return entry;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(variable);
        }
    }

    /// <summary>The longest name decoded on the stack; a longer one rents its buffer.</summary>
    private const int NameOnStack = 512;

    /// <summary>
    /// Reads the directory entry at the stream's position: its fixed part onto the stack, the variable part into
    /// <paramref name="variable"/>, a pooled buffer that grows for a long one. Null when <paramref name="wanted"/>
    /// doesn't take its name.
    /// </summary>
    private static P4kEntry? ReadDirectoryEntry(FileStream file, ref byte[] variable, EntryFilter? wanted)
    {
        Span<byte> header = stackalloc byte[DirectoryEntryLength];
        file.ReadExactly(header);
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != DirectoryEntrySignature)
        {
            throw new InvalidDataException($"No directory entry at offset {file.Position - DirectoryEntryLength}");
        }

        var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
        var extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
        var commentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
        var length = nameLength + extraLength + commentLength;
        if (variable.Length < length)
        {
            ArrayPool<byte>.Shared.Return(variable);
            variable = ArrayPool<byte>.Shared.Rent(length);
        }

        file.ReadExactly(variable, 0, length);
        var name = variable.AsSpan(0, nameLength);
        if (wanted is null)
        {
            return ReadEntry(header, Encoding.UTF8.GetString(name), variable.AsSpan(nameLength, extraLength));
        }

        char[]? rented = null;
        try
        {
            var room = Encoding.UTF8.GetMaxCharCount(nameLength);
            var chars = room <= NameOnStack ? stackalloc char[NameOnStack] : (rented = ArrayPool<char>.Shared.Rent(room));
            var decoded = chars[..Encoding.UTF8.GetChars(name, chars)];
            return wanted(decoded) ? ReadEntry(header, new string(decoded), variable.AsSpan(nameLength, extraLength)) : null;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// The entries whose names are among <paramref name="names"/>, compared without case, found in one pass
    /// over the directory that stops once each is found.
    /// </summary>
    public IReadOnlyDictionary<string, P4kEntry> Find(IReadOnlyCollection<string> names)
    {
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var lookup = wanted.GetAlternateLookup<ReadOnlySpan<char>>();
        var found = new Dictionary<string, P4kEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in ReadDirectory(name => lookup.Contains(name)))
        {
            if (wanted.Remove(entry.Name))
            {
                found[entry.Name] = entry;
                if (wanted.Count == 0)
                {
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>
    /// The decompressed bytes of <paramref name="entry"/>.
    /// </summary>
    /// <exception cref="NotSupportedException">The entry is encrypted, or compressed by a method the reader does not read.</exception>
    /// <exception cref="InvalidDataException">The entry's offset or sizes lie outside the archive or what an array
    /// holds, checked before any seek or allocation.</exception>
    public byte[] Read(P4kEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsEncrypted)
        {
            throw new NotSupportedException($"{entry.Name} is encrypted, which the reader does not read");
        }

        var length = _file.Length;
        CheckRange(entry.LocalHeaderOffset, LocalHeaderLength, length, $"{entry.Name}'s local header");
        Span<byte> local = stackalloc byte[LocalHeaderLength];
        _file.Position = entry.LocalHeaderOffset;
        _file.ReadExactly(local);
        if (BinaryPrimitives.ReadUInt32LittleEndian(local) != LocalHeaderSignature)
        {
            throw new InvalidDataException($"No local header for {entry.Name} at offset {entry.LocalHeaderOffset}");
        }

        // The local header's own name and extra field, which the game pads, come before the data.
        var skip = BinaryPrimitives.ReadUInt16LittleEndian(local[26..]) + BinaryPrimitives.ReadUInt16LittleEndian(local[28..]);
        var dataOffset = entry.LocalHeaderOffset + LocalHeaderLength + skip;
        CheckRange(dataOffset, entry.CompressedSize, length, $"{entry.Name}'s data");
        CheckSize(entry.CompressedSize, entry.Name);
        CheckSize(entry.Size, entry.Name);

        if (entry.Method == 0)
        {
            _file.Position = dataOffset;
            var stored = new byte[entry.CompressedSize];
            _file.ReadExactly(stored);
            return stored;
        }

        // Decompressed straight from the entry's range of the file, so that its compressed bytes are never held whole
        // beside the decompressed ones.
        using var input = new BufferedStream(new FileRange(_file, dataOffset, entry.CompressedSize), 1 << 16);
        using Stream decoder = entry.Method switch
        {
            8 => new DeflateStream(input, CompressionMode.Decompress),
            100 => new ZstandardStream(input, CompressionMode.Decompress),
            _ => throw new NotSupportedException($"{entry.Name} is compressed by method {entry.Method}, which the reader does not read"),
        };
        var data = new byte[entry.Size];
        decoder.ReadExactly(data);
        return data;
    }

    /// <inheritdoc/>
    public void Dispose() => _file.Dispose();

    private static (long Offset, long Length, long Count) ReadEndOfDirectory(FileStream file)
    {
        var searchLength = (int)Math.Min(file.Length, EndSearchLength);
        long recordOffset;
        var pooled = ArrayPool<byte>.Shared.Rent(searchLength);
        try
        {
            var tail = pooled.AsSpan(0, searchLength);
            file.Position = file.Length - searchLength;
            file.ReadExactly(tail);

            var end = LastIndexOf(tail, searchLength - EndOfDirectoryLength);
            if (end < 0)
            {
                throw new InvalidDataException("No end-of-directory record: not a ZIP archive");
            }

            var locator = end - Zip64LocatorLength;
            if (locator < 0 || BinaryPrimitives.ReadUInt32LittleEndian(tail[locator..]) != Zip64LocatorSignature)
            {
                throw new InvalidDataException("No ZIP64 locator before the end-of-directory record: not a ZIP64 archive");
            }

            recordOffset = BinaryPrimitives.ReadInt64LittleEndian(tail[(locator + 8)..]);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pooled);
        }

        Span<byte> record = stackalloc byte[Zip64EndOfDirectoryLength];
        CheckRange(recordOffset, Zip64EndOfDirectoryLength, file.Length, "The ZIP64 end-of-directory record");
        file.Position = recordOffset;
        file.ReadExactly(record);
        if (BinaryPrimitives.ReadUInt32LittleEndian(record) != Zip64EndOfDirectorySignature)
        {
            throw new InvalidDataException("No ZIP64 end-of-directory record where its locator points");
        }

        var count = BinaryPrimitives.ReadInt64LittleEndian(record[32..]);
        var length = BinaryPrimitives.ReadInt64LittleEndian(record[40..]);
        var offset = BinaryPrimitives.ReadInt64LittleEndian(record[48..]);
        CheckRange(offset, length, file.Length, "The directory");
        if (count < 0)
        {
            throw new InvalidDataException($"A directory of {count} entries");
        }

        return (offset, length, count);
    }

    /// <summary>
    /// Checks that <paramref name="length"/> bytes from <paramref name="offset"/> lie within a file of
    /// <paramref name="fileLength"/> bytes, so that a bad value from the archive is a format fault, never a seek or a
    /// read elsewhere.
    /// </summary>
    private static void CheckRange(long offset, long length, long fileLength, string what)
    {
        if (offset < 0 || length < 0 || offset > fileLength || length > fileLength - offset)
        {
            throw new InvalidDataException($"{what}, at {offset} and {length} bytes long, lies outside the archive's {fileLength} bytes");
        }
    }

    /// <summary>Checks that a size from the directory fits one array, before it is allocated.</summary>
    private static void CheckSize(long size, string name)
    {
        if (size < 0 || size > Array.MaxLength)
        {
            throw new InvalidDataException($"{name} has a size of {size} bytes, which no entry the reader reads has");
        }
    }

    /// <summary>The end-of-directory record's signature as it lies in the file.</summary>
    private static ReadOnlySpan<byte> EndOfDirectoryBytes => [0x50, 0x4B, 0x05, 0x06];

    /// <summary>Where the last end-of-directory signature starts at or before <paramref name="start"/>; -1 for none.</summary>
    private static int LastIndexOf(ReadOnlySpan<byte> data, int start) =>
        start < 0 ? -1 : data[..(start + EndOfDirectoryBytes.Length)].LastIndexOf(EndOfDirectoryBytes);

    private static P4kEntry ReadEntry(ReadOnlySpan<byte> header, string name, ReadOnlySpan<byte> extra)
    {
        long compressedSize = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
        long size = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
        long offset = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
        var encrypted = false;

        while (extra.Length >= ExtraFieldHeaderLength)
        {
            // CIG's length counts the field's 4-byte header too, unlike the ZIP format's, so that a field's data is
            // its length less the header. A field shorter than its header, or longer than what is left, is damaged,
            // and a format fault, so that an entry whose encryption field is lost behind it is never read as plain.
            var id = BinaryPrimitives.ReadUInt16LittleEndian(extra);
            int length = BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]);
            if (length < ExtraFieldHeaderLength || length > extra.Length)
            {
                throw new InvalidDataException($"{name} has an extra field 0x{id:X4} of {length} bytes, where {extra.Length} are left");
            }

            var data = extra[ExtraFieldHeaderLength..length];
            if (id == Zip64ExtraField)
            {
                // The ZIP64 field holds, in this order, only the values the header marks as 0xFFFFFFFF.
                size = TakeZip64Value(size, ref data);
                compressedSize = TakeZip64Value(compressedSize, ref data);
                offset = TakeZip64Value(offset, ref data);
            }
            else if (id == EncryptionExtraField && !data.IsEmpty)
            {
                // The first byte of the field's data is 1 for an encrypted entry and 0 for any other.
                encrypted = data[0] != 0;
            }

            extra = extra[length..];
        }

        var method = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
        return new P4kEntry(name, method, compressedSize, size, offset, encrypted);
    }

    /// <summary>
    /// A read-only stream over one range of the archive's file, read at its own positions through the file's handle,
    /// so that the archive's stream is not moved and the range is never copied whole.
    /// </summary>
    private sealed class FileRange(FileStream file, long start, long length) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position
        {
            get => _read;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var left = length - _read;
            if (left <= 0 || buffer.IsEmpty)
            {
                return 0;
            }

            if (buffer.Length > left)
            {
                buffer = buffer[..(int)left];
            }

            var read = RandomAccess.Read(file.SafeFileHandle, buffer, start + _read);
            if (read == 0)
            {
                throw new EndOfStreamException("The archive ends inside an entry's data");
            }

            _read += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static long TakeZip64Value(long value, ref ReadOnlySpan<byte> data)
    {
        if (value != uint.MaxValue || data.Length < 8)
        {
            return value;
        }

        var wide = BinaryPrimitives.ReadInt64LittleEndian(data);
        data = data[8..];
        return wide;
    }
}

/// <summary>Whether an entry of the archive's directory is wanted, by its name as decoded onto the stack.</summary>
public delegate bool EntryFilter(ReadOnlySpan<char> name);
