namespace Quartermaster.Voice.Speaking;

/// <summary>
/// Takes a sentence's samples as the voice makes them, over the voice's own memory, so that none is copied: the span
/// is valid only during the call. False stops the sentence.
/// </summary>
public delegate bool SampleSink(ReadOnlySpan<float> samples);
