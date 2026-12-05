namespace Quartermaster.Game.Bindings;

/// <summary>
/// The modifier keys held with a binding's key, as the game names them (<c>lshift</c>, <c>ralt</c>).
/// </summary>
[Flags]
public enum ModifierKeys
{
    None = 0,
    LeftShift = 1,
    RightShift = 2,
    LeftCtrl = 4,
    RightCtrl = 8,
    LeftAlt = 16,
    RightAlt = 32,
}
