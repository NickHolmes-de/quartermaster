using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace Quartermaster.Game.GameLog;

/// <summary>
/// Reads the lines <c>Game.log</c> gained since the last read (docs/game-log.md "Tailing"). It keeps the
/// offset it has read to, and the start of a line whose end is not yet written, so that a line the game is still
/// writing is read whole at the next read. A file shorter than the offset, or whose first bytes changed, is a log
/// started afresh, read from its start. A line longer than <see cref="LongestLine"/>, or not valid UTF-8, is
/// dropped. The file is opened read-only, shared with the game, which writes, moves and replaces it.
/// </summary>
internal sealed class GameLogReader
{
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
    private readonly ArrayBufferWriter<byte> _carry = new();
    private long _offset;
    private int _headLength;
    private bool _dropping;

    /// <summary>
    /// How many lines were dropped as longer than <see cref="LongestLine"/> or not valid UTF-8 since the last
    /// <see cref="Reset"/> (GAME-8, GAME-10).
    /// </summary>
    public long Dropped { get; private set; }

    /// <summary>
    /// Forgets what was read, so that the next read starts at the file's start: for a new run of the game.
    /// </summary>
    public void Reset()
    {
        Dropped = 0;
        _offset = 0;
        _headLength = 0;
        _carry.ResetWrittenCount();
        _dropping = false;
    }

    /// <summary>
    /// Calls <paramref name="line"/> with each whole line the file gained, in order, without its line end.
    /// A file that is not there yet gives none.
    /// </summary>
    /// <exception cref="IOException">The file can't be read.</exception>
    public void Read(string path, Action<string> line)
    {
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1, FileOptions.SequentialScan);
        }
        catch (FileNotFoundException)
        {
            return;
        }
        catch (DirectoryNotFoundException)
        {
            return;
        }

        using (stream)
        {
            var end = stream.Length;
            if (end < _offset || !SameHead(stream))
            {
                Reset();
            }

            stream.Seek(_offset, SeekOrigin.Begin);
            while (_offset < end)
            {
                var count = stream.Read(_chunk, 0, (int)Math.Min(ChunkSize, end - _offset));
                if (count == 0)
                {
                    break;
                }

                KeepHead(_chunk.AsSpan(0, count));
                _offset += count;
                Split(_chunk.AsSpan(0, count), line);
            }
        }
    }

    /// <summary>Whether the file still starts with the bytes it started with at the last read.</summary>
    private bool SameHead(FileStream stream)
    {
        if (_headLength == 0)
        {
            return true;
        }

        Span<byte> now = stackalloc byte[HeadSize];
        now = now[.._headLength];
        stream.Seek(0, SeekOrigin.Begin);
        stream.ReadExactly(now);
        return now.SequenceEqual(_head.AsSpan(0, _headLength));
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

    private void Split(ReadOnlySpan<byte> bytes, Action<string> line)
    {
        while (bytes.Length > 0)
        {
            var newline = bytes.IndexOf((byte)'\n');
            if (newline < 0)
            {
                Carry(bytes);
                return;
            }

            Carry(bytes[..newline]);
            Emit(line);
            bytes = bytes[(newline + 1)..];
        }
    }

    private void Carry(ReadOnlySpan<byte> bytes)
    {
        if (_dropping || _carry.WrittenCount + bytes.Length > LongestLine)
        {
            _dropping = true;
            _carry.ResetWrittenCount();
            return;
        }

        _carry.Write(bytes);
    }

    private void Emit(Action<string> line)
    {
        if (!_dropping && Utf8.IsValid(_carry.WrittenSpan))
        {
            var text = Encoding.UTF8.GetString(_carry.WrittenSpan).TrimEnd('\r');
            if (text.Length > 0)
            {
                line(text);
            }
        }
        else
        {
            Dropped++;
        }

        _carry.ResetWrittenCount();
        _dropping = false;
    }
}
