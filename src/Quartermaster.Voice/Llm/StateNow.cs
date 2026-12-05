namespace Quartermaster.Voice.Llm;

/// <summary>
/// The state now, as one read gives it as an exchange starts: the state note's items, and the situation, null with no
/// stream or no game running.
/// </summary>
public sealed record StateNow(IReadOnlyList<StateNoteItem> Items, Situation? Situation = null)
{
    /// <summary>Nothing out of its band, and no situation.</summary>
    public static StateNow None { get; } = new([]);
}
