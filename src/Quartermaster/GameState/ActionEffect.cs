namespace Quartermaster.GameState;

/// <summary>
/// What sending one game action implies for one signal: it sets <see cref="State"/>, or toggles the signal
/// when that is null.
/// </summary>
internal sealed record ActionEffect(string Action, string Signal, string? State = null);
