namespace Quartermaster.Game.Input;

/// <summary>The game's answer to <c>TriggerGameAction</c>.</summary>
/// <param name="Name">The status's name, such as <c>MAP_INACTIVE</c>, for the log.</param>
public sealed record TriggerAnswer(TriggerStatus Status, string Name)
{
    /// <summary>Whether the game took the action: <c>OK</c>, or <c>FILTERED</c>, taken but blocked now.</summary>
    public bool Taken => Status is TriggerStatus.Ok or TriggerStatus.Filtered;
}
