using System.Globalization;
using System.Text;
using Quartermaster.Game.Telemetry;
using Quartermaster.Reports;

namespace Quartermaster.ConsoleCommands.Telemetry;

/// <summary>
/// Sums up the frames of a stream, path by path: its type, in how many frames it was present, how often it
/// changed, and the values it took (docs/telemetry-recording.md "Watching the Stream"). A change is a value that
/// differs from the frame before, a path appearing again, or one going missing, since protobuf leaves out
/// a field at its default value. Its first appearance is no change.
/// </summary>
internal sealed class FrameTally
{
    /// <summary>The most distinct values kept per path.</summary>
    public const int MaxValues = 16;

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>The frames added.</summary>
    public long Frames { get; private set; }

    /// <summary>The bytes of the frames added.</summary>
    public long Bytes { get; private set; }

    /// <summary>The longest frame, in bytes.</summary>
    public int LargestFrame { get; private set; }

    /// <summary>When the first frame was added, from the clock given to <see cref="Add"/>.</summary>
    public TimeSpan? FirstFrameAt { get; private set; }

    /// <summary>When the last frame was added.</summary>
    public TimeSpan? LastFrameAt { get; private set; }

    /// <summary>The frames a second, from the first frame to the last; null before the second frame.</summary>
    public double? FramesPerSecond =>
        Frames > 1 && LastFrameAt - FirstFrameAt is { TotalSeconds: > 0 } span ? (Frames - 1) / span.TotalSeconds : null;

    /// <summary>The paths seen, in ordinal order.</summary>
    public IEnumerable<string> Paths => _entries.Keys.Order(StringComparer.Ordinal);

    /// <summary>
    /// Adds one frame's values, and gives each path that appeared, changed or went missing in it, with its
    /// new value, or null for one that went missing.
    /// </summary>
    /// <param name="at">When the frame arrived, on any clock, for the rate.</param>
    public List<(string Path, FieldKind Kind, string? Value)> Add(IReadOnlyList<FieldValue> values, int frameBytes, TimeSpan at = default)
    {
        FirstFrameAt ??= at;
        LastFrameAt = at;
        var frame = Frames++;
        Bytes += frameBytes;
        LargestFrame = Math.Max(LargestFrame, frameBytes);
        var changed = new List<(string, FieldKind, string?)>();
        foreach (var value in values)
        {
            if (!_entries.TryGetValue(value.Path, out var entry))
            {
                entry = new Entry(value.Type, value.Kind);
                _entries.Add(value.Path, entry);
                changed.Add((value.Path, value.Kind, value.Value));
            }
            else if (entry.LastFrame == frame)
            {
                // The same path twice in one frame: only the first counts.
                continue;
            }
            else if (entry.LastFrame < frame - 1 || entry.Last != value.Value)
            {
                entry.Changes++;
                changed.Add((value.Path, value.Kind, value.Value));
            }

            entry.See(value.Value, value.Number, frame);
        }

        foreach (var (path, entry) in _entries)
        {
            if (entry.LastFrame == frame - 1)
            {
                entry.Changes++;
                changed.Add((path, entry.Kind, null));
            }
        }

        return changed;
    }

    /// <summary>
    /// The summary, one line per path: path, type, frames present, changes, values. The paths, types and values come
    /// from the game, so each is cleaned for the terminal (ADR 0008).
    /// </summary>
    /// <param name="withText">Whether a string's values are shown, which may be personal data; else only their count.</param>
    public string Summary(bool withText)
    {
        var rows = Paths.Select(path => (Path: ConsoleText.Clean(path), Type: ConsoleText.Clean(_entries[path].Type), Entry: _entries[path])).ToList();
        var pathWidth = Math.Max(4, rows.Count == 0 ? 0 : rows.Max(row => row.Path.Length));
        var typeWidth = Math.Max(4, rows.Count == 0 ? 0 : rows.Max(row => row.Type.Length));
        var text = new StringBuilder();
        var invariant = CultureInfo.InvariantCulture;
        text.AppendLine(invariant, $"{"path".PadRight(pathWidth)}  {"type".PadRight(typeWidth)}  {"present",9}  {"changes",7}  values");
        foreach (var (path, type, entry) in rows)
        {
            text.AppendLine(invariant, $"{path.PadRight(pathWidth)}  {type.PadRight(typeWidth)}  {entry.Present,9}  {entry.Changes,7}  {entry.Values(withText)}");
        }

        return text.ToString();
    }

    private sealed class Entry(string type, FieldKind kind)
    {
        private readonly List<string> _values = [];
        private bool _moreValues;
        private double _min = double.PositiveInfinity;
        private double _max = double.NegativeInfinity;

        public string Type { get; } = type;

        public FieldKind Kind { get; } = kind;

        public long Present { get; private set; }

        public long Changes { get; set; }

        public long LastFrame { get; private set; } = -2;

        public string? Last { get; private set; }

        /// <param name="value">The value as text.</param>
        /// <param name="number">A number's value as <see cref="FrameFields"/> read it; without it, the text is parsed.</param>
        public void See(string value, double? number, long frame)
        {
            Present++;
            LastFrame = frame;
            Last = value;
            if (Kind == FieldKind.Number && (number ?? Parsed(value)) is { } seen)
            {
                _min = Math.Min(_min, seen);
                _max = Math.Max(_max, seen);
            }
            else if (!_values.Contains(value))
            {
                if (_values.Count < MaxValues)
                {
                    _values.Add(value);
                }
                else
                {
                    _moreValues = true;
                }
            }
        }

        private static double? Parsed(string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

        public string Values(bool withText)
        {
            var invariant = CultureInfo.InvariantCulture;
            return Kind switch
            {
                FieldKind.Message => "",
                FieldKind.Number when _min > _max => "",
                FieldKind.Number when _min == _max => _min.ToString("R", invariant),
                FieldKind.Number => $"{_min.ToString("R", invariant)} .. {_max.ToString("R", invariant)}",
                FieldKind.Text when !withText => string.Create(invariant, $"{_values.Count}{(_moreValues ? "+" : "")} distinct"),
                _ => string.Join(", ", _values.Select(ConsoleText.Clean)) + (_moreValues ? ", ..." : ""),
            };
        }
    }
}
