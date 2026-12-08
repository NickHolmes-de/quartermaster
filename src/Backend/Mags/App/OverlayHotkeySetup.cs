using Mags.ConsoleCommands;
using Mags.Game.Bindings;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// The overlay's hotkey (ADR 0047 "The overlay's hotkey", GAME-19, DATA-27): registered on the tray's window, picked on
/// the Overlay page, refused when an action in the game is bound to it or another program holds it, and kept in the
/// settings only once registered. Each time the bindings are read, the one held is checked again, and one now bound in
/// the game is let go, and the player told. Every member is called on the dispatcher.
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
    /// <summary>The combinations the page offers, in order, the first that nothing in the game's bindings uses.</summary>
    internal static readonly IReadOnlyList<Hotkey> Offered =
    [
        new("o", Ctrl: true, Alt: false, Shift: true, Win: false),
        new("m", Ctrl: true, Alt: false, Shift: true, Win: false),
        new("o", Ctrl: false, Alt: true, Shift: true, Win: false),
        new("f12", Ctrl: true, Alt: false, Shift: true, Win: false),
    ];

    private Hotkey? _registered;
    private HotkeyRefusal? _refusal;
    private string? _boundTo;

    // The state last sent, so that one that says nothing new is not sent again.
    private AppMessage.OverlayHotkeyState? _sent;

    /// <summary>The hotkey Windows holds for the app; null when none is.</summary>
    public Hotkey? Registered => _registered;

    /// <summary>
    /// The tray's note while a hotkey kept was let go, since the game now uses it or it could not be registered at the
    /// start, until the player picks or clears one; null otherwise. It names no action, since the tooltip holds nothing
    /// from the game: the page names it.
    /// </summary>
    public string? Note { get; private set; }

    /// <summary>
    /// What makes <paramref name="hotkey"/> unusable, by the mute key's rule with modifiers: not a combination a hotkey
    /// may be, or bound in the game, with the action named and cleaned; null when nothing does.
    /// </summary>
    public static (HotkeyRefusal Refusal, string? BoundTo)? Problem(ActionBindings bindings, Hotkey hotkey)
    {
        ArgumentNullException.ThrowIfNull(hotkey);
        if (!hotkey.IsAllowed)
        {
            return (HotkeyRefusal.NotAllowed, null);
        }

        // The game binds no combination with Win, so one held with it takes no binding of the game's.
        return !hotkey.Win && GameKeys.BoundWith(bindings, hotkey.Key, hotkey.Ctrl, hotkey.Alt, hotkey.Shift) is { } bound
            ? (HotkeyRefusal.BoundInGame, MuteKeyCommand.ActionName(bound))
            : null;
    }

    /// <summary>
    /// The tray's window exists: registers the hotkey <paramref name="settings"/> hold, if any. One that is unusable or
    /// refused is let go from the settings, and the player told; the settings written then, or
    /// <paramref name="settings"/>.
    /// </summary>
    public Settings Start(Settings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.OverlayHotkey is not { } hotkey || hotkey == _registered)
        {
            SendState();
            return settings;
        }

        if (Refused(hotkey) is { } refused)
        {
            return LetGo(settings, refused.Refusal, refused.BoundTo, "it could not be registered");
        }

        _registered = hotkey;
        Note = null;
        (_refusal, _boundTo) = (null, null);
        log.Info("The overlay's hotkey was registered");
        SendState();
        return settings;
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
            _registered = null;
            changed = Write(settings, null);
            log.Info(changed is null
                ? "The overlay's hotkey was let go, but the settings can't be written, so it is registered again at the next start"
                : "The overlay's hotkey was cleared");
        }
        else if (hotkey == _registered)
        {
            // Asking for what is held writes nothing.
        }
        else if (Refused(hotkey) is { } refused)
        {
            (_refusal, _boundTo) = refused;
            log.Info($"The overlay's hotkey picked was not kept, since it is {Said(refused.Refusal)}");
        }
        else if ((changed = Write(settings, hotkey)) is null)
        {
            // The one held before is registered again, so that what Windows holds stays what the file says.
            registrar.Unregister();
            if (_registered is { } before && registrar.Register(before) != HotkeyRegistration.Registered)
            {
                _registered = null;
            }

            _refusal = HotkeyRefusal.NotRegistered;
            log.Warning("The overlay's hotkey was not kept, since the settings can't be written");
        }
        else
        {
            _registered = hotkey;
            log.Info("The overlay's hotkey was changed");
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
        if (_registered is not { } hotkey || Problem(bindings(), hotkey) is not { } problem)
        {
            return null;
        }

        return LetGo(settings, problem.Refusal, problem.BoundTo, "the game now uses it");
    }

    /// <summary>
    /// The settings were read again, as after an edit of the file: a hotkey that differs from the one held is taken up,
    /// as at the start, or the one held let go for none; the settings written then, or <paramref name="read"/>.
    /// </summary>
    public Settings SettingsRead(Settings read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (read.OverlayHotkey == _registered)
        {
            return read;
        }

        if (read.OverlayHotkey is null)
        {
            registrar.Unregister();
            _registered = null;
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
        var free = Offered.FirstOrDefault(hotkey => hotkey != _registered && Problem(now, hotkey) is null);
        var state = new AppMessage.OverlayHotkeyState(_registered, free, _refusal, _boundTo);
        if (state == _sent)
        {
            return;
        }

        _sent = state;
        send(state);
    }

    /// <summary>Why <paramref name="hotkey"/> was not registered, after checking it and trying; null once it is registered.</summary>
    private (HotkeyRefusal Refusal, string? BoundTo)? Refused(Hotkey hotkey)
    {
        if (Problem(bindings(), hotkey) is { } problem)
        {
            return problem;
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
        _registered = null;
        (_refusal, _boundTo) = (refusal, boundTo);
        Note = refusal == HotkeyRefusal.BoundInGame
            ? "Overlay hotkey: cleared, since the game uses it"
            : "Overlay hotkey: cleared, since Windows refused it";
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
        HotkeyRefusal.TakenByAnotherProgram => "held by another program",
        _ => "refused by Windows",
    };
}
