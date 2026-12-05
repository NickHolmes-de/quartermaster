namespace Quartermaster.Game.Input;

/// <summary>How a press of the chat's mute key went.</summary>
public enum ChatMuteOutcome
{
    Sent,

    /// <summary>The key is bound to an action in the game, so it was not sent.</summary>
    BoundInGame,

    /// <summary>The key is not one the app can send, or Windows refused it.</summary>
    Refused,
}
