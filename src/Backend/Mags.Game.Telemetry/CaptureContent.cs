using System.Globalization;

namespace Mags.Game.Telemetry;

/// <summary>A capture read back: when the watch started, and its changes in order.</summary>
public sealed record CaptureContent(DateTimeOffset Started, IReadOnlyList<CaptureRecord> Records, int BadLines)
{
    /// <summary>
    /// Reads a capture's lines. A line that is not a change counts as bad and is skipped, so that a capture
    /// cut off by a crash still reads. Throws when the header or the start is missing.
    /// </summary>
    public static CaptureContent Read(IEnumerable<string> lines)
    {
        DateTimeOffset? started = null;
        var headed = false;
        var records = new List<CaptureRecord>();
        var bad = 0;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith('#'))
            {
                if (line is Capture.Header or Capture.OldHeader)
                {
                    headed = true;
                }
                else if (line.StartsWith(Capture.StartedPrefix, StringComparison.Ordinal)
                    && DateTimeOffset.TryParse(line.AsSpan(Capture.StartedPrefix.Length), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
                {
                    started = time;
                }

                continue;
            }

            if (Record(line) is { } record)
            {
                records.Add(record);
            }
            else
            {
                bad++;
            }
        }

        if (!headed)
        {
            throw new InvalidDataException("The file is not a telemetry capture: its header is missing.");
        }

        return started is { } at
            ? new CaptureContent(at, records, bad)
            : throw new InvalidDataException("The capture has no start time.");
    }

    /// <summary>
    /// A line of a change, split into ranges and parsed from spans, so that only the path and the value are made
    /// strings; null for a line that is not one: two or three parts, a path, and a time of 0 or more.
    /// </summary>
    private static CaptureRecord? Record(string line)
    {
        // A fourth range holds the rest of a line with more parts than a change has.
        Span<Range> parts = stackalloc Range[4];
        var count = line.AsSpan().Split(parts, '\t');
        if (count is not (2 or 3)
            || line.AsSpan(parts[1]).IsEmpty
            || !double.TryParse(line.AsSpan(parts[0]), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            || !double.IsFinite(seconds)
            || seconds < 0)
        {
            return null;
        }

        return new CaptureRecord(TimeSpan.FromSeconds(seconds), line[parts[1]], count == 3 ? line[parts[2]] : null);
    }
}
