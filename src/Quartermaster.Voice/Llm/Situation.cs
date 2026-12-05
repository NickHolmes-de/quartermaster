namespace Quartermaster.Voice.Llm;

/// <summary>
/// The moment the player is in, which sets how Mags speaks and never what it says (docs/voice-llm-state-note.md "The
/// State Note", docs/crew-member-speech.md "The Tone From the Situation"), in the order the first that holds is chosen.
/// </summary>
public enum Situation
{
    UnderFire,
    JustDied,
    FuelLow,
    JustPaid,
    InPort,
    InFlight,
    OnFoot,
}
