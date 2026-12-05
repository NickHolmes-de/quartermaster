namespace Quartermaster.Game.GameLog;

/// <summary>What <see cref="GameLogParser.Parse(ReadOnlySpan{char}, out GameLogEvent)"/> made of a line.</summary>
public enum ParsedLine
{
    /// <summary>A line worth parsing, with its event.</summary>
    Event,

    /// <summary>A line with a time, or the shape of one, that matches nothing.</summary>
    Unrecognised,

    /// <summary>A line without a time, as in a dump or the second line of a message.</summary>
    NoTime,
}
