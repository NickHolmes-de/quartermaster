using Mags.ConsoleCommands;
using Mags.Game.Bindings;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// The overlay's hotkey (ADR 0052, GAME-19, DATA-27): registered on the tray's window only while the overlay's switch
/// is on (docs/overlay.md "The Switch"), picked on Key Bindings, refused when an action in the game is bound to it or to a
/// modifier it holds, alone, or another program holds it, and kept in the settings only once registered. A pick while the switch is off is
/// registered, kept and let go at once, so that it is checked as any pick is. Each time the bindings are read, the one
/// held is checked again, and one now bound in the game is let go, and the player told. Every member is called on the
/// dispatcher.
/// </summary>
/// <param name="bindings">The player's bindings while the game runs, and the defaults while it does not.</param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class OverlayHotkeySetup(
    SettingsStore store,
    Func<ActionBindings> bindings,
    IHotkeyRegistrar registrar,
    Action<AppMessage> send,
    AppLog log)
{
    /// <summary>
    /// The combinations the page offers, in order, the first that nothing in the game's bindings uses. They are held
    /// with Alt alone, since the game's defaults bind Ctrl and Shift alone, and Alt with none of these keys.
    /// </summary>
    internal static readonly IReadOnlyList<Hotkey> Offered =
    [
        new("o", Ctrl: false, Alt: true, Shift: false, Win: false),
        new("p", Ctrl: false, Alt: true, Shift: false, Win: false),
        new("f12", Ctrl: false, Alt: true, Shift: false, Win: false),
        new("f11", Ctrl: false, Alt: true, Shift: false, Win: false),
    ];

    // The combination kept, which Windows holds for the app while the switch is on.
    private Hotkey? _held;
    private bool _on;
    private HotkeyRefusal? _refusal;
    private string? _boundTo;

    // The state last sent, so that one that says nothing new is not sent again.
    private AppMessage.OverlayHotkeyState? _sent;

    /// <summary>The hotkey kept, as the settings hold it; null when none is.</summary>
    public Hotkey? Held => _held;

    /// <summary>The hotkey Windows holds for the app: the one kept while the switch is on; null otherwise.</summary>
    public Hotkey? Registered => _on ? _held : null;

    /// <summary>
    /// The tray's note while a hotkey kept was let go, since the game now uses it or it could not be registered at the
    /// start, until the player picks or clears one; null otherwise. It names no action, since the tooltip holds nothing
    /// from the game: the page names it.
    /// </summary>
    public string? Note { get; private set; }

    /// <summary>
    /// What makes <paramref name="hotkey"/> unusable: not a combination a hotkey may be, bound in the game by the mute
    /// key's rule with modifiers, or held with a modifier the game binds alone, with the action named and cleaned; null
    /// when nothing does.
    /// </summary>
    public static (HotkeyRefusal Refusal, string? BoundTo)? Problem(ActionBindings bindings, Hotkey hotkey)
    {
        ArgumentNullException.ThrowIfNull(hotkey);
        if (!hotkey.IsAllowed)
        {
            return (HotkeyRefusal.NotAllowed, null);
        }

        // The game binds no combination with Win, so one held with it takes no binding of the game's.
        if (!hotkey.Win && GameKeys.BoundWith(bindings, hotkey.Key, hotkey.Ctrl, hotkey.Alt, hotkey.Shift) is { } bound)
        {
            return (HotkeyRefusal.BoundInGame, MuteKeyCommand.ActionName(bound));
        }

        // A modifier goes down before the key, and the game sees it, so one it binds alone acts as the combination is
        // pressed, with Win or without.
        return GameKeys.BoundToModifier(bindings, hotkey.Ctrl, hotkey.Alt, hotkey.Shift) is { } modifier
            ? (HotkeyRefusal.ModifierBoundInGame, MuteKeyCommand.ActionName(modifier))
            : null;
    }

    /// <summary>
    /// The tray's window exists: takes the overlay's switch and the hotkey <paramref name="settings"/> hold, if any,
    /// registered while the switch is on, and only checked against the bindings while it is off. One that is unusable
    /// or refused is let go from the settings, and the player told; the settings written then, or
    /// <paramref name="settings"/>.
    /// </summary>
    public Settings Start(Settings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Overlay && !_on && settings.OverlayHotkey != _held)
        {
            // Switched on with another hotkey, as in one edit of the file: only the new one is registered, below, so
            // that the old one, refused, can't clear the new one from the settings.
            _on = true;
        }
        else if (settings.Overlay != _on)
        {
            // The switch changed with the hotkey kept: it is registered or let go as the switch says.
            settings = Switch(settings.Overlay, settings) ?? settings;
        }

        if (settings.OverlayHotkey is not { } hotkey || hotkey == _held)
        {
            SendState();
            return settings;
        }

        if (Refused(hotkey, register: _on) is { } refused)
        {
            return LetGo(settings, refused.Refusal, refused.BoundTo, "it could not be registered");
        }

        _held = hotkey;
        Note = null;
        (_refusal, _boundTo) = (null, null);
        log.Info(_on ? "The overlay's hotkey was registered" : "The overlay's hotkey was kept, not registered while the overlay is off");
        SendState();
        return settings;
    }

    /// <summary>
    /// The overlay's switch was turned <paramref name="on"/>: the hotkey kept is registered, or let go from the settings
    /// when Windows refuses it, and the player told; or let go from Windows, and kept, as the switch turns off. The
    /// settings written then, or null when none were.
    /// </summary>
    public Settings? Switch(bool on, Settings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (on == _on)
        {
            return null;
        }

        _on = on;
        if (_held is not { } hotkey)
        {
            return null;
        }

        if (!on)
        {
            registrar.Unregister();
            log.Info("The overlay's hotkey was let go by Windows, since the overlay is off; it is kept");
            return null;
        }

        if (Refused(hotkey, register: true) is { } refused)
        {
            return LetGo(settings, refused.Refusal, refused.BoundTo, "it could not be registered");
        }

        log.Info("The overlay's hotkey was registered, since the overlay is on");
        SendState();
        return null;
    }

    /// <summary>
    /// Keeps <paramref name="hotkey"/>, the page's pick, once it is registered, or lets the one held go for null; the
    /// settings that hold it then, or null when it was refused or the settings can't be written. The window is sent the
    /// state either way.
    /// </summary>
    public Settings? Set(Hotkey? hotkey, Settings settings)
    {
        // Sent whatever was sent before, so that the page's field goes back to the hotkey held after a refusal.
        _sent = null;
        Note = null;
        (_refusal, _boundTo) = (null, null);
        Settings? changed = null;
        if (hotkey is null)
        {
            registrar.Unregister();
            _held = null;
            changed = Write(settings, null);
            log.Info(changed is null
                ? "The overlay's hotkey was let go, but the settings can't be written, so it is taken again at the next start"
                : "The overlay's hotkey was cleared");
        }
        else if (hotkey == _held)
        {
            // Asking for what is held writes nothing.
        }
        else if (Refused(hotkey, register: true) is { } refused)
        {
            (_refusal, _boundTo) = refused;
            log.Info($"The overlay's hotkey picked was not kept, since it is {Said(refused.Refusal)}");
        }
        else if ((changed = Write(settings, hotkey)) is null)
        {
            // The one held before is registered again, so that what Windows holds stays what the file says.
            registrar.Unregister();
            if (_on && _held is { } before && registrar.Register(before) != HotkeyRegistration.Registered)
            {
                _held = null;
            }

            _refusal = HotkeyRefusal.NotRegistered;
            log.Warning("The overlay's hotkey was not kept, since the settings can't be written");
        }
        else
        {
            _held = hotkey;
            if (!_on)
            {
                // Checked by registering it, as any pick is, and let go again while the overlay is off.
                registrar.Unregister();
            }

            log.Info(_on ? "The overlay's hotkey was changed" : "The overlay's hotkey was changed, and is not registered while the overlay is off");
        }

        SendState();
        return changed;
    }

    /// <summary>
    /// The bindings may have changed, as the game started with the player's own file (GAME-19): a hotkey held that is
    /// now bound in the game is let go, from Windows and the settings, and the player told, naming the action; the
    /// settings written then, or null when it is still free.
    /// </summary>
    public Settings? BindingsRead(Settings settings)
    {
        if (_held is not { } hotkey || Problem(bindings(), hotkey) is not { } problem)
        {
            return null;
        }

        return LetGo(settings, problem.Refusal, problem.BoundTo, "the game now uses it");
    }

    /// <summary>
    /// The settings were read again, as after an edit of the file: the switch is taken up, and a hotkey that differs
    /// from the one held is taken up, as at the start, or the one held let go for none; the settings written then, or
    /// <paramref name="read"/>.
    /// </summary>
    public Settings SettingsRead(Settings read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (read.OverlayHotkey == _held)
        {
            return Switch(read.Overlay, read) ?? read;
        }

        if (read.OverlayHotkey is null)
        {
            registrar.Unregister();
            _held = null;
            _on = read.Overlay;
            Note = null;
            (_refusal, _boundTo) = (null, null);
            SendState();
            return read;
        }

        return Start(read);
    }

    /// <summary>A window connected: the state is sent to it next whatever was sent before.</summary>
    public void Connected() => _sent = null;

    /// <summary>Sends the window the hotkey held, a free one and the last refusal, unless they are what was last sent.</summary>
    public void SendState()
    {
        var now = bindings();
        var free = Offered.FirstOrDefault(hotkey => hotkey != _held && Problem(now, hotkey) is null);
        var state = new AppMessage.OverlayHotkeyState(_held, free, _refusal, _boundTo);
        if (state == _sent)
        {
            return;
        }

        _sent = state;
        send(state);
    }

    /// <summary>
    /// Why <paramref name="hotkey"/> was not taken, after checking it against the bindings and, when
    /// <paramref name="register"/>, trying to register it; null once it is registered, or checked alone.
    /// </summary>
    private (HotkeyRefusal Refusal, string? BoundTo)? Refused(Hotkey hotkey, bool register)
    {
        if (Problem(bindings(), hotkey) is { } problem)
        {
            return problem;
        }

        if (!register)
        {
            return null;
        }

        return registrar.Register(hotkey) switch
        {
            HotkeyRegistration.Registered => null,
            HotkeyRegistration.Taken => (HotkeyRefusal.TakenByAnotherProgram, null),
            _ => (HotkeyRefusal.NotRegistered, null),
        };
    }

    /// <summary>
    /// Lets the settings' hotkey go, and any Windows holds for the app, so that none toggles the overlay while the
    /// settings say there is none, and tells the player through the page and the tray's note.
    /// </summary>
    private Settings LetGo(Settings settings, HotkeyRefusal refusal, string? boundTo, string why)
    {
        registrar.Unregister();
        _held = null;
        (_refusal, _boundTo) = (refusal, boundTo);
        Note = refusal switch
        {
            HotkeyRefusal.BoundInGame => "Overlay hotkey: cleared, since the game uses it",
            HotkeyRefusal.ModifierBoundInGame => "Overlay hotkey: cleared, since the game uses one of its modifiers alone",
            _ => "Overlay hotkey: cleared, since Windows refused it",
        };
        _sent = null;
        log.Info($"The overlay's hotkey was let go, since {why}: it is {Said(refusal)}");
        var changed = Write(settings, null);
        SendState();
        return changed ?? settings with { OverlayHotkey = null };
    }

    /// <summary>The settings with <paramref name="hotkey"/> written, as they were when they hold it; null when they can't be written.</summary>
    private Settings? Write(Settings settings, Hotkey? hotkey) =>
        settings.OverlayHotkey == hotkey ? settings : store.Update(current => current with { OverlayHotkey = hotkey });

    private static string Said(HotkeyRefusal refusal) => refusal switch
    {
        HotkeyRefusal.NotAllowed => "not a combination a hotkey may be",
        HotkeyRefusal.BoundInGame => "bound in the game",
        HotkeyRefusal.ModifierBoundInGame => "held with a modifier the game binds alone",
        HotkeyRefusal.TakenByAnotherProgram => "held by another program",
        _ => "refused by Windows",
    };
}
