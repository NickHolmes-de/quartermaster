using Mags.Logging;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// The transcript of each exchange (docs/app-files.md "The Transcript", DATA-30): written only by a build published
/// with <c>scripts/publish.ps1 -Transcript</c>, which defines <c>TRANSCRIPT</c>. Any other build compiles no call that
/// makes the file, and offers no setting for it.
/// </summary>
internal static class Transcript
{
    /// <summary>Whether this build writes the transcript.</summary>
    public const bool Written =
#if TRANSCRIPT
        true;
#else
        false;
#endif

    /// <summary>What takes each exchange's line: <c>transcript.jsonl</c> in the app's folder, or nothing.</summary>
    public static Action<TranscriptLine>? For(AppLog log)
    {
#if TRANSCRIPT
        return new TranscriptFile(Path.Combine(AppFolder.Path, TranscriptFile.Name), log).Append;
#else
        _ = log;
        return null;
#endif
    }
}
