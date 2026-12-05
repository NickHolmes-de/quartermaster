namespace Quartermaster.Game.Input;

/// <summary>The statuses of <c>TriggerGameActionStatus</c> the app tells apart.</summary>
public enum TriggerStatus
{
    /// <summary>Any other: unspecified, or one not yet seen, such as <c>RATE_LIMITED</c>.</summary>
    Other,

    Ok,

    Filtered,

    MapInactive,

    Failed,
}
