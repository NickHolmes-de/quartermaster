using Quartermaster.Logging;

namespace Quartermaster.Game.Bindings;

/// <summary>
/// One action of the table, with the keyboard binding the player uses for it.
/// </summary>
/// <param name="Action">The action, from the table of defaults.</param>
/// <param name="Binding">The key and modifiers the player uses; null when the action has no keyboard binding.</param>
/// <param name="ActivationMode">How the game expects it pressed: the player's choice, else the default; empty when neither names one.</param>
/// <param name="IsRebound">Whether the player's file binds it on the keyboard, a cleared binding included.</param>
public sealed record BoundAction(DefaultAction Action, KeyBinding? Binding, string ActivationMode, bool IsRebound);

/// <summary>
/// The player's keyboard bindings merged over the game's defaults, for every action of the table
/// (docs/bindings.md "The Merge"). It never changes once made.
/// </summary>
public sealed class ActionBindings
{
    private readonly Dictionary<ActionId, BoundAction> _byId;

    private ActionBindings(List<BoundAction> all)
    {
        All = all;
        _byId = new Dictionary<ActionId, BoundAction>(all.Count);
        foreach (var bound in all)
        {
            _byId.TryAdd(new ActionId(bound.Action.ActionMap, bound.Action.Name), bound);
        }
    }

    /// <summary>Every action of the table, in its order.</summary>
    public IReadOnlyList<BoundAction> All { get; }

    /// <summary>
    /// Each action takes the player's keyboard binding where the player's file has one, and the default
    /// otherwise. A binding text that can't be read is logged and leaves the action unbound. A binding of
    /// an action the table lacks is ignored, since the app offers only the table's actions.
    /// </summary>
    public static ActionBindings Merge(
        IReadOnlyList<DefaultAction> defaults,
        IReadOnlyDictionary<ActionId, PlayerRebind> rebinds,
        AppLog log)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(rebinds);
        ArgumentNullException.ThrowIfNull(log);
        var all = new List<BoundAction>(defaults.Count);
        foreach (var action in defaults)
        {
            if (rebinds.TryGetValue(new ActionId(action.ActionMap, action.Name), out var rebind))
            {
                var mode = rebind.ActivationMode.Length > 0 ? rebind.ActivationMode : action.ActivationMode;
                all.Add(new BoundAction(action, Parse(rebind.Input, action, log), mode, IsRebound: true));
            }
            else
            {
                all.Add(new BoundAction(action, Parse(action.Binding, action, log), action.ActivationMode, IsRebound: false));
            }
        }

        return new ActionBindings(all);
    }

    /// <summary>The action of that map and name; null when the table has none.</summary>
    public BoundAction? Find(string actionMap, string name) =>
        _byId.GetValueOrDefault(new ActionId(actionMap, name));

    private static KeyBinding? Parse(string text, DefaultAction action, AppLog log)
    {
        try
        {
            return KeyBinding.Parse(text);
        }
        catch (FormatException e)
        {
            log.Warning($"The binding of {action.ActionMap}/{action.Name} can't be read, so it is unbound: {AppLog.Describe(e)}");
            return null;
        }
    }
}
