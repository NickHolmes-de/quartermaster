using System.Buffers;
using System.Text;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// The game's English text, <c>Data\Localization\english\global.ini</c>: <c>key=value</c> lines, by which a
/// locale such as <c>@Stanton1b</c> becomes the name the game shows (docs/bindings.md "The Table"). The file's
/// UTF-8 is kept and indexed by where each key and value lie in it, so that no line becomes a string, and a value
/// is decoded only when it is asked for. The places' extraction and the default bindings' tool both read it.
/// </summary>
public sealed class GlobalIni
{
    private readonly byte[] _utf8;
    private readonly Dictionary<Line, Range>.AlternateLookup<ReadOnlySpan<char>> _values;

    private GlobalIni(byte[] utf8, Dictionary<Line, Range> values)
    {
        _utf8 = utf8;
        _values = values.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    /// <summary>
    /// The text of the file, in UTF-8, which is kept. A key may carry a suffix after a comma (<c>ASD_01,P=01</c>),
    /// which is not part of it. Keys are compared without case, trimmed of white space, and the first of two lines
    /// with one key wins, as in the game. The lines end as <see cref="MemoryExtensions.EnumerateLines(ReadOnlySpan{char})"/>
    /// ends them.
    /// </summary>
    public static GlobalIni Parse(byte[] utf8)
    {
        ArgumentNullException.ThrowIfNull(utf8);
        var values = new Dictionary<Line, Range>(new KeyComparer(utf8));

        // The game's file starts with a byte-order mark.
        var start = 0;
        while (utf8.AsSpan(start).StartsWith(ByteOrderMark))
        {
            start += ByteOrderMark.Length;
        }

        while (start <= utf8.Length)
        {
            var (length, next) = NextLine(utf8.AsSpan(start));
            var line = utf8.AsSpan(start, length);
            var equals = line.IndexOf((byte)'=');
            if (equals > 0)
            {
                var key = line[..equals];
                var comma = key.IndexOf((byte)',');
                values.TryAdd(new Line(start, comma >= 0 ? comma : equals), new Range(start + equals + 1, start + length));
            }

            if (next < 0)
            {
                break;
            }

            start += next;
        }

        return new GlobalIni(utf8, values);
    }

    /// <summary>
    /// The text a locale names, <c>@Stanton1b</c> giving <c>microTech</c>; null when it is no locale, or one the
    /// file lacks or leaves empty.
    /// </summary>
    public string? Resolve(string locale) =>
        locale.StartsWith('@') && Value(locale.AsSpan(1)) is { Length: > 0 } text ? text : null;

    /// <summary>
    /// A name a locale names, as <see cref="Resolve"/> gives it, but null for one of the game's placeholders, such as
    /// <c>&lt;= PLACEHOLDER =&gt;</c>, so that no placeholder is ever a name (docs/universe-store.md "The Rules for Every
    /// Table").
    /// </summary>
    public string? ResolveName(string locale) =>
        Resolve(locale) is { } text && !Placeholder(text) ? text : null;

    /// <summary>Whether a locale names one of the game's placeholders, such as <c>&lt;= PLACEHOLDER =&gt;</c>.</summary>
    public bool IsPlaceholder(string locale) => Resolve(locale) is { } text && Placeholder(text);

    private static bool Placeholder(string text) =>
        text.StartsWith("<=", StringComparison.Ordinal) && text.EndsWith("=>", StringComparison.Ordinal);

    /// <summary>The value of <paramref name="key"/>, trimmed, decoded only now; null when the file lacks it.</summary>
    public string? Value(ReadOnlySpan<char> key) =>
        _values.TryGetValue(key, out var value) ? Encoding.UTF8.GetString(_utf8.AsSpan(value)).Trim() : null;

    private static ReadOnlySpan<byte> ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>The bytes that may start a line's end: CR, LF, FF, and the lead bytes of NEL, LS and PS.</summary>
    private static readonly SearchValues<byte> LineEndStarts = SearchValues.Create([(byte)'\r', (byte)'\n', (byte)'\f', 0xC2, 0xE2]);

    /// <summary>
    /// The length of the line <paramref name="text"/> starts with, and where the next starts, or -1 when it is the
    /// last: a line ends at CR, LF, CR LF, FF, NEL, LS or PS, as <c>EnumerateLines</c> ends it.
    /// </summary>
    private static (int Length, int Next) NextLine(ReadOnlySpan<byte> text)
    {
        var from = 0;
        while (true)
        {
            var found = text[from..].IndexOfAny(LineEndStarts);
            if (found < 0)
            {
                return (text.Length, -1);
            }

            var at = from + found;
            var end = text[at] switch
            {
                (byte)'\r' => at + 1 < text.Length && text[at + 1] == '\n' ? 2 : 1,
                (byte)'\n' or (byte)'\f' => 1,
                0xC2 => text[at..].StartsWith((ReadOnlySpan<byte>)[0xC2, 0x85]) ? 2 : 0,
                _ => text[at..].StartsWith((ReadOnlySpan<byte>)[0xE2, 0x80, 0xA8]) || text[at..].StartsWith((ReadOnlySpan<byte>)[0xE2, 0x80, 0xA9]) ? 3 : 0,
            };
            if (end > 0)
            {
                return (at, at + end);
            }

            from = at + 1;
        }
    }

    /// <summary>A key's bytes in the file, before any trimming.</summary>
    private readonly record struct Line(int Start, int Length);

    /// <summary>
    /// Compares keys as their text trimmed and without case, as <see cref="StringComparer.OrdinalIgnoreCase"/> compares
    /// strings, decoding each onto the stack, so that the index holds no string and a lookup by a span makes none.
    /// </summary>
    private sealed class KeyComparer(byte[] utf8) : IEqualityComparer<Line>, IAlternateEqualityComparer<ReadOnlySpan<char>, Line>
    {
        private const int OnStack = 256;

        public bool Equals(Line x, Line y)
        {
            char[]? rented = null;
            try
            {
                var room = x.Length + y.Length;
                var chars = room <= OnStack ? stackalloc char[OnStack] : (rented = ArrayPool<char>.Shared.Rent(room));
                var left = Decode(x, chars);
                var right = Decode(y, chars[left..]);
                return chars[..left].Trim().Equals(chars.Slice(left, right).Trim(), StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Return(rented);
            }
        }

        public int GetHashCode(Line obj)
        {
            char[]? rented = null;
            try
            {
                var chars = obj.Length <= OnStack ? stackalloc char[OnStack] : (rented = ArrayPool<char>.Shared.Rent(obj.Length));
                return string.GetHashCode(chars[..Decode(obj, chars)].Trim(), StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Return(rented);
            }
        }

        public bool Equals(ReadOnlySpan<char> alternate, Line other)
        {
            char[]? rented = null;
            try
            {
                var chars = other.Length <= OnStack ? stackalloc char[OnStack] : (rented = ArrayPool<char>.Shared.Rent(other.Length));
                return alternate.Equals(chars[..Decode(other, chars)].Trim(), StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Return(rented);
            }
        }

        public int GetHashCode(ReadOnlySpan<char> alternate) => string.GetHashCode(alternate, StringComparison.OrdinalIgnoreCase);

        public Line Create(ReadOnlySpan<char> alternate) => throw new NotSupportedException("A key is added only from the file");

        /// <summary>
        /// Decodes a key into <paramref name="chars"/> and gives the characters written. UTF-8 never decodes to more
        /// characters than it has bytes, so a key's length in bytes is room enough.
        /// </summary>
        private int Decode(Line key, Span<char> chars) => Encoding.UTF8.GetChars(utf8.AsSpan(key.Start, key.Length), chars);

        private static void Return(char[]? rented)
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }
}
