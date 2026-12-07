namespace Quartermaster.Voice.Recognition;

/// <summary>
/// Why the speech can't be loaded, each the <see cref="VoiceStatus"/> that keeps push-to-talk from starting: a pinned
/// DLL not beside the executable, the model not in the app's folder, a file that is not the one pinned (DEV-13), or the
/// library or the model failing to load, as when the Visual C++ runtime is missing. A new reason is a compile error
/// until the status has a text for it.
/// </summary>
public union SpeechProblem(SpeechLibraryMissing, SpeechModelMissing, SpeechFileFailedCheck, SpeechModelFailed)
{
    /// <summary>The status that names it on the tray's voice line.</summary>
    public VoiceStatus Status => this switch
    {
        SpeechLibraryMissing missing => missing,
        SpeechModelMissing missing => missing,
        SpeechFileFailedCheck failed => failed,
        SpeechModelFailed failed => failed,
    };
}
