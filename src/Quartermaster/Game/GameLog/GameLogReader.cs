using System.Buffers;
using System.Text.Unicode;
using Microsoft.Win32.SafeHandles;

namespace Quartermaster.Game.GameLog;

/// <summary>
/// Reads the lines <c>Game.log</c> gained since the last read (docs/game-log.md "Tailing"). It keeps the
/// offset it has read to, and the start of a line whose end is not yet written, so that a line the game is still
/// writing is read whole at the next read. A file shorter than the offset, or whose first bytes changed, is a log
/// started afresh, read from its start. A line longer than <see cref="LongestLine"/>, or not valid UTF-8, is
/// dropped. The file is opened read-only, shared with the game, which writes, moves and replaces it, and read by
/// position. Each line is handed on as a span decoded into a reused buffer, so that a line costs no allocation.
/// </summary>
internal sealed class GameLogReader
{
    /// <summary>
    /// Takes one line, without its line end. The span is valid only during the call, since the buffer behind it is
    /// reused for the next line.
    /// </summary>
    public delegate void LineHandler(ReadOnlySpan<char> line);

    /// <summary>The longest line kept whole; a longer one is dropped, since no line worth parsing is near it.</summary>
    public const int LongestLine = 1024 * 1024;

    private const int ChunkSize = 64 * 1024;

    /// <summary>
    /// How much of the file's start is kept, to tell a new log from the one read so far. A log's first line names
    /// its build and the time the game started, so that it differs from one log to the next.
    /// </summary>
    private const int HeadSize = 64;

    private readonly byte[] _chunk = new byte[ChunkSize];
    private readonly byte[] _head = new byte[HeadSize];

    /// <summary>The start of a line whose end is in a later chunk or not yet written; it grows for a long line, and shrinks back after.</summary>
    private byte[] _carry = new byte[ChunkSize];
    private int _carryLength;

    /// <summary>The line decoded; it grows for a long line, and shrinks back after.</summary>
    private char[] _chars = new char[ChunkSize];

    private long _offset;
    private int _headLength;
    private bool _dropping;

    /// <summary>
    /// How many lines were dropped as longer than <see cref="LongestLine"/> or not valid UTF-8 over the reader's life
    /// (GAME-8, GAME-10). Neither <see cref="Reset"/> nor a new log resets it, so that it only grows, and a part that
    /// counts per run takes the difference.
    /// </summary>
    public long Dropped { get; private set; }

    /// <summary>The length of the larger of the carry and the decoding buffer; for tests of their shrinking back.</summary>
    internal int BufferLength => Math.Max(_chars.Length, _carry.Length);

    /// <summary>
    /// Forgets where it had read to, so that the next read starts at the file's start: for a new run of the game. The
    /// count of dropped lines stays.
    /// </summary>
    public void Reset()
    {
        _offset = 0;
        _headLength = 0;
        _carryLength = 0;
        _dropping = false;
    }

    /// <summary>
    /// Calls <paramref name="line"/> with each whole line the file gained, in order, without its line end.
    /// A file that is not there yet gives none.
    /// </summary>
    /// <exception cref="IOException">The file can't be read.</exception>
    public void Read(string path, LineHandler line)
    {
        SafeFileHandle handle;
        try
        {
            handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.SequentialScan);
        }
        catch (FileNotFoundException)
        {
            return;
        }
        catch (DirectoryNotFoundException)
        {
            return;
        }

        using (handle)
        {
            var end = RandomAccess.GetLength(handle);
            if (end < _offset || !SameHead(handle))
            {
                Reset();
            }

            while (_offset < end)
            {
                var count = RandomAccess.Read(handle, _chunk.AsSpan(0, (int)Math.Min(ChunkSize, end - _offset)), _offset);
                if (count == 0)
                {
                    break;
                }

                KeepHead(_chunk.AsSpan(0, count));
                _offset += count;
                Split(_chunk.AsSpan(0, count), line);
            }
        }

        ShrinkBack();
    }

    /// <summary>
    /// Hands on a final line that has no line end, as at the app's stop, since the game wrote it. While tailing, such
    /// a line is kept for the next read instead, since it may still be half written.
    /// </summary>
    public void Flush(LineHandler line)
    {
        if (_carryLength > 0 || _dropping)
        {
            Emit(_carry.AsSpan(0, _carryLength), line);
        }

        ShrinkBack();
    }

    /// <summary>Whether the file still starts with the bytes it started with at the last read.</summary>
    private bool SameHead(SafeFileHandle handle)
    {
        if (_headLength == 0)
        {
            return true;
        }

        Span<byte> now = stackalloc byte[HeadSize];
        now = now[.._headLength];
        return RandomAccess.Read(handle, now, 0) == _headLength && now.SequenceEqual(_head.AsSpan(0, _headLength));
    }

    /// <summary>
    /// Keeps the first bytes of the file as they are read. While fewer than <see cref="HeadSize"/> are kept, the
    /// offset is where the kept bytes end, since the file is read in order from its start.
    /// </summary>
    private void KeepHead(ReadOnlySpan<byte> bytes)
    {
        if (_headLength < HeadSize)
        {
            var take = Math.Min(HeadSize - _headLength, bytes.Length);
            bytes[..take].CopyTo(_head.AsSpan(_headLength));
            _headLength += take;
        }
    }

    /// <summary>
    /// Hands on each line the chunk ends, in one scan of its bytes. A line wholly in the chunk is decoded from it
    /// directly; only a line begun in an earlier chunk, or not ended in this one, goes through the carry.
    /// </summary>
    private void Split(ReadOnlySpan<byte> bytes, LineHandler line)
    {
        while (bytes.Length > 0)
        {
            var newline = bytes.IndexOf((byte)'\n');
            if (newline < 0)
            {
                Carry(bytes);
                return;
            }

            if (_carryLength == 0 && !_dropping)
            {
                Emit(bytes[..newline], line);
            }
            else
            {
                Carry(bytes[..newline]);
                Emit(_carry.AsSpan(0, _carryLength), line);
            }

            bytes = bytes[(newline + 1)..];
        }
    }

    private void Carry(ReadOnlySpan<byte> bytes)
    {
        if (_dropping || _carryLength + bytes.Length > LongestLine)
        {
            _dropping = true;
            _carryLength = 0;
            return;
        }

        var needed = _carryLength + bytes.Length;
        if (needed > _carry.Length)
        {
            var larger = new byte[Math.Min(LongestLine, Math.Max(needed, _carry.Length * 2))];
            _carry.AsSpan(0, _carryLength).CopyTo(larger);
            _carry = larger;
        }

        bytes.CopyTo(_carry.AsSpan(_carryLength));
        _carryLength = needed;
    }

    /// <summary>
    /// Decodes a whole line, validating it in the same pass, and hands it on without its trailing <c>\r</c>s; a
    /// line being dropped, or not valid UTF-8, is counted instead, and an empty one is skipped.
    /// </summary>
    private void Emit(ReadOnlySpan<byte> bytes, LineHandler line)
    {
        if (_dropping)
        {
            Dropped++;
        }
        else
        {
            bytes = bytes.TrimEnd((byte)'\r');

            // UTF-8 never takes fewer bytes than UTF-16 takes chars.
            if (bytes.Length > _chars.Length)
            {
                _chars = new char[Math.Min(LongestLine, Math.Max(bytes.Length, _chars.Length * 2))];
            }

            if (Utf8.ToUtf16(bytes, _chars, out _, out var written, replaceInvalidSequences: false) != OperationStatus.Done)
            {
                Dropped++;
            }
            else if (written > 0)
            {
                line(_chars.AsSpan(0, written));
            }
        }

        _carryLength = 0;
        _dropping = false;
    }

    /// <summary>Gives back the memory a very long line took, keeping what is carried to the next read.</summary>
    private void ShrinkBack()
    {
        if (_chars.Length > ChunkSize)
        {
            _chars = new char[ChunkSize];
        }

        if (_carry.Length > ChunkSize && _carryLength <= ChunkSize)
        {
            var smaller = new byte[ChunkSize];
            _carry.AsSpan(0, _carryLength).CopyTo(smaller);
            _carry = smaller;
        }
    }
}
