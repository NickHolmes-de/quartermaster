namespace Quartermaster.Voice.Audio;

/// <summary>Samples the microphone delivered: 16 kHz mono 16-bit, only for as long as the call lasts.</summary>
public delegate void SamplesHandler(ReadOnlySpan<short> samples);
