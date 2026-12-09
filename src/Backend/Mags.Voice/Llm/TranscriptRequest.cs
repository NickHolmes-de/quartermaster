namespace Mags.Voice.Llm;

/// <summary>One request of an exchange in the transcript: its time and its token counts, as the log gives them.</summary>
public sealed record TranscriptRequest(
    long Milliseconds,
    int InputTokens,
    int CacheReadTokens,
    int CacheWriteTokens,
    int OutputTokens,
    string? StopReason);
