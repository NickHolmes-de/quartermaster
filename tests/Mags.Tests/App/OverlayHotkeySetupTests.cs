using Mags.App;
using Mags.Game.Bindings;
using Mags.Logging;
using Mags.Protocol;
using Mags.Tests.Game.Bindings;

namespace Mags.Tests.App;

public sealed class OverlayHotkeySetupTests : IDisposable
{
    private static readonly Hotkey CtrlShiftO = new("o", Ctrl: true, Alt: false, Shift: true, Win: false);
    private static readonly Hotkey CtrlShiftM = new("m", Ctrl: true, Alt: false, Shift: true, Win: false);
    private static readonly Hotkey AltShiftO = new("o", Ctrl: false, Alt: true, Shift: true, Win: false);
    private static readonly Hotkey F9 = new("f9", Ctrl: false, Alt: false, Shift: false, Win: false);
    private static readonly Hotkey AltO = new("o", Ctrl: false, Alt: true, Shift: false, Win: false);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly SettingsStore _store;
    private readonly FakeRegistrar _registrar = new();
    private readonly List<AppMessage> _sent = [];
    private readonly OverlayHotkeySetup _setup;
    private ActionBindings _bindings;

    public OverlayHotkeySetupTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        _bindings = Bind();
        _setup = new OverlayHotkeySetup(_store, () => _bindings, _registrar, _sent.Add, _log);

        // The overlay is on in most cases here, in the file too, as the hotkey is registered only then.
        _store.Save(new Settings { Overlay = true });
        _setup.Switch(on: true, new Settings { Overlay = true });
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private AppMessage.OverlayHotkeyState LastState => Assert.IsType<AppMessage.OverlayHotkeyState>(_sent[^1]);

    [Fact]
    public void Set_AFreeCombination_RegistersAndKeepsIt()
    {
        var changed = _setup.Set(CtrlShiftO, new Settings { Overlay = true });

        Assert.Equal(CtrlShiftO, changed?.OverlayHotkey);
        Assert.Equal(CtrlShiftO, _store.Load().OverlayHotkey);
        Assert.Equal(CtrlShiftO, _registrar.Held);
        Assert.Equal(CtrlShiftO, _setup.Registered);
        Assert.Equal(new AppMessage.OverlayHotkeyState(CtrlShiftO, AltO, null, null), LastState);
    }

    [Fact]
    public void Set_BoundInGame_RefusesNamingTheActionAndRegistersNothing()
    {
        _bindings = Bind(("v_flightready", "kb1_rctrl+lshift+o"));

        Assert.Null(_setup.Set(CtrlShiftO, new Settings { Overlay = true }));

        Assert.Null(_registrar.Held);
        Assert.Equal(0, _registrar.Registrations);
        Assert.Null(_store.Load().OverlayHotkey);
        Assert.Equal((HotkeyRefusal.BoundInGame, "Flight Ready"), (LastState.Refusal, LastState.BoundTo));
    }

    [Fact]
    public void Set_TheKeyBoundWithOtherModifiers_IsFree()
    {
        // The game binds O with Ctrl alone, and plain O, neither of which Ctrl+Shift+O takes from it.
        _bindings = Bind(("v_flightready", "kb1_lctrl+o"), ("v_view_cycle_fwd", "kb1_o"));

        Assert.NotNull(_setup.Set(CtrlShiftO, new Settings { Overlay = true }));

        Assert.Equal(CtrlShiftO, _registrar.Held);
    }

    [Fact]
    public void Set_AModifierBoundAlone_RefusesNamingTheAction()
    {
        // Ctrl goes down first, and the game acts on it before the combination is whole.
        _bindings = Bind(("v_flightready", "kb1_lctrl"));

        Assert.Null(_setup.Set(CtrlShiftO, new Settings { Overlay = true }));

        Assert.Equal(0, _registrar.Registrations);
        Assert.Equal((HotkeyRefusal.ModifierBoundInGame, "Flight Ready"), (LastState.Refusal, LastState.BoundTo));
    }

    [Fact]
    public void Set_AModifierNotHeldBoundAlone_IsFree()
    {
        _bindings = Bind(("v_flightready", "kb1_lalt"));

        Assert.NotNull(_setup.Set(CtrlShiftO, new Settings { Overlay = true }));
    }

    [Fact]
    public void Set_WithWinAndAModifierBoundAlone_Refuses()
    {
        _bindings = Bind(("v_flightready", "kb1_lctrl"));

        Assert.Null(_setup.Set(new Hotkey("f9", Ctrl: true, Alt: false, Shift: false, Win: true), new Settings { Overlay = true }));

        Assert.Equal(HotkeyRefusal.ModifierBoundInGame, LastState.Refusal);
    }

    [Fact]
    public void Problem_TheGamesDefaults_PassEveryOfferedAndRefuseCtrlShiftO()
    {
        var defaults = ActionBindings.Merge(DefaultActions.All, new Dictionary<ActionId, PlayerRebind>(), _log);

        Assert.All(OverlayHotkeySetup.Offered, hotkey => Assert.Null(OverlayHotkeySetup.Problem(defaults, hotkey)));
        Assert.Equal(HotkeyRefusal.ModifierBoundInGame, OverlayHotkeySetup.Problem(defaults, CtrlShiftO)?.Refusal);
    }

    [Fact]
    public void BindingsRead_AModifierNowBoundAlone_LetsGo()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;
        _bindings = Bind(("v_flightready", "kb1_lctrl"));

        Assert.Null(_setup.BindingsRead(settings)?.OverlayHotkey);

        Assert.Null(_registrar.Held);
        Assert.Equal("Overlay hotkey: cleared, since the game uses one of its modifiers alone", _setup.Note);
    }

    [Fact]
    public void Set_WithWin_IsFreeOfTheGamesBindingsOfTheKey()
    {
        var winO = new Hotkey("o", Ctrl: false, Alt: false, Shift: false, Win: true);
        _bindings = Bind(("v_view_cycle_fwd", "kb1_o"));

        Assert.NotNull(_setup.Set(winO, new Settings { Overlay = true }));

        Assert.Equal(winO, _registrar.Held);
    }

    [Fact]
    public void Set_HeldByAnotherProgram_RefusesAndKeepsTheOneHeld()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;
        _registrar.Answer = HotkeyRegistration.Taken;

        Assert.Null(_setup.Set(AltShiftO, settings));

        Assert.Equal(CtrlShiftO, _registrar.Held);
        Assert.Equal(CtrlShiftO, _store.Load().OverlayHotkey);
        Assert.Equal(CtrlShiftO, LastState.Current);
        Assert.Equal(HotkeyRefusal.TakenByAnotherProgram, LastState.Refusal);
    }

    [Fact]
    public void Set_NotAllowed_RefusesBeforeTrying()
    {
        Assert.Null(_setup.Set(new Hotkey("o", Ctrl: false, Alt: false, Shift: true, Win: false), new Settings { Overlay = true }));

        Assert.Equal(0, _registrar.Registrations);
        Assert.Equal(HotkeyRefusal.NotAllowed, LastState.Refusal);
    }

    [Fact]
    public void Set_TheOneHeld_WritesNothingAndRegistersNothingMore()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;

        _setup.Set(CtrlShiftO, settings);

        Assert.Equal(1, _registrar.Registrations);
        Assert.Equal(CtrlShiftO, LastState.Current);
    }

    [Fact]
    public void Set_Null_LetsGoAndClearsIt()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;

        var cleared = _setup.Set(null, settings);

        Assert.Null(cleared?.OverlayHotkey);
        Assert.Null(_registrar.Held);
        Assert.Null(_store.Load().OverlayHotkey);
        Assert.Equal(new AppMessage.OverlayHotkeyState(null, AltO, null, null), LastState);
    }

    [Fact]
    public void Set_AFunctionKeyAlone_IsAllowed()
    {
        Assert.NotNull(_setup.Set(F9, new Settings { Overlay = true }));

        Assert.Equal(F9, _registrar.Held);
    }

    [Fact]
    public void Start_TheSettingsHotkey_RegistersIt()
    {
        var settings = _setup.Start(new Settings { Overlay = true, OverlayHotkey = CtrlShiftO });

        Assert.Equal(CtrlShiftO, settings.OverlayHotkey);
        Assert.Equal(CtrlShiftO, _registrar.Held);
        Assert.Null(_setup.Note);
    }

    [Fact]
    public void Start_HeldByAnotherProgram_LetsItGoAndSaysSo()
    {
        _store.Save(new Settings { Overlay = true, OverlayHotkey = CtrlShiftO });
        _registrar.Answer = HotkeyRegistration.Taken;

        var settings = _setup.Start(_store.Load());

        Assert.Null(settings.OverlayHotkey);
        Assert.Null(_store.Load().OverlayHotkey);
        Assert.Equal(HotkeyRefusal.TakenByAnotherProgram, LastState.Refusal);
        Assert.NotNull(_setup.Note);
    }

    [Fact]
    public void BindingsRead_TheGameNowUsesIt_LetsGoNamingTheAction()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;

        // The game starts, and the player's own file binds the combination.
        _bindings = Bind(("v_flightready", "kb1_lctrl+rshift+o"));
        var changed = _setup.BindingsRead(settings);

        Assert.Null(changed?.OverlayHotkey);
        Assert.Null(_registrar.Held);
        Assert.Null(_store.Load().OverlayHotkey);
        Assert.Equal((null, HotkeyRefusal.BoundInGame, "Flight Ready"), (LastState.Current, LastState.Refusal, LastState.BoundTo));
        Assert.Equal("Overlay hotkey: cleared, since the game uses it", _setup.Note);
    }

    [Fact]
    public void BindingsRead_StillFree_ChangesNothing()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;

        Assert.Null(_setup.BindingsRead(settings));

        Assert.Equal(CtrlShiftO, _registrar.Held);
    }

    [Fact]
    public void Set_AfterALetGo_ClearsTheNote()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;
        _bindings = Bind(("v_flightready", "kb1_lctrl+lshift+o"));
        settings = _setup.BindingsRead(settings)!;

        _setup.Set(CtrlShiftM, settings);

        Assert.Null(_setup.Note);
        Assert.Null(LastState.Refusal);
    }

    [Fact]
    public void SettingsRead_ANewHotkeyInTheFile_RegistersIt()
    {
        _setup.SettingsRead(new Settings { Overlay = true, OverlayHotkey = CtrlShiftM });

        Assert.Equal(CtrlShiftM, _registrar.Held);
    }

    [Fact]
    public void SettingsRead_ANewHotkeyAnotherProgramHolds_LetsGoOfTheOneHeld()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;
        _registrar.Answer = HotkeyRegistration.Taken;

        var read = _setup.SettingsRead(settings with { OverlayHotkey = CtrlShiftM });

        // Windows holds nothing for the app, as the settings now say.
        Assert.Null(read.OverlayHotkey);
        Assert.Null(_registrar.Held);
        Assert.Null(_setup.Registered);
        Assert.Equal("Overlay hotkey: cleared, since Windows refused it", _setup.Note);
    }

    [Fact]
    public void SettingsRead_NoneAfterARefusedPick_LetsGoAndClearsTheRefusal()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;
        _registrar.Answer = HotkeyRegistration.Taken;
        _setup.Set(AltShiftO, settings);

        _setup.SettingsRead(settings with { OverlayHotkey = null });

        Assert.Null(_registrar.Held);
        Assert.Equal(new AppMessage.OverlayHotkeyState(null, AltO, null, null), LastState);
    }

    [Fact]
    public void Set_SwitchOff_RegistersKeepsAndLetsGoAtOnce()
    {
        _setup.Switch(on: false, new Settings());

        var changed = _setup.Set(CtrlShiftO, new Settings());

        Assert.Equal(CtrlShiftO, changed?.OverlayHotkey);
        Assert.Equal(CtrlShiftO, _store.Load().OverlayHotkey);
        Assert.Equal(1, _registrar.Registrations);
        Assert.Null(_registrar.Held);
        Assert.Null(_setup.Registered);
        Assert.Equal(CtrlShiftO, LastState.Current);
    }

    [Fact]
    public void Set_SwitchOffAndHeldByAnotherProgram_Refuses()
    {
        _setup.Switch(on: false, new Settings());
        _registrar.Answer = HotkeyRegistration.Taken;

        Assert.Null(_setup.Set(CtrlShiftO, new Settings()));

        Assert.Null(_store.Load().OverlayHotkey);
        Assert.Equal(HotkeyRefusal.TakenByAnotherProgram, LastState.Refusal);
    }

    [Fact]
    public void Switch_OffThenOn_LetsGoAndRegistersTheOneKept()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;

        Assert.Null(_setup.Switch(on: false, settings));
        Assert.Null(_registrar.Held);
        Assert.Equal(CtrlShiftO, _setup.Held);

        Assert.Null(_setup.Switch(on: true, settings));
        Assert.Equal(CtrlShiftO, _registrar.Held);
    }

    [Fact]
    public void Switch_OnAndHeldByAnotherProgram_LetsItGoAndSaysSo()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;
        _setup.Switch(on: false, settings);
        _registrar.Answer = HotkeyRegistration.Taken;

        var changed = _setup.Switch(on: true, settings);

        Assert.Null(changed?.OverlayHotkey);
        Assert.Null(_store.Load().OverlayHotkey);
        Assert.Equal("Overlay hotkey: cleared, since Windows refused it", _setup.Note);
    }

    [Fact]
    public void Start_SwitchOff_KeepsTheHotkeyWithoutRegisteringIt()
    {
        var setup = new OverlayHotkeySetup(_store, () => _bindings, _registrar, _sent.Add, _log);

        var settings = setup.Start(new Settings { OverlayHotkey = CtrlShiftO });

        Assert.Equal(CtrlShiftO, settings.OverlayHotkey);
        Assert.Equal(CtrlShiftO, setup.Held);
        Assert.Equal(0, _registrar.Registrations);
    }

    [Fact]
    public void SettingsRead_SwitchedOnWithANewHotkeyAndTheOldOneBound_KeepsTheNewOne()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;
        _setup.Switch(on: false, settings);
        _bindings = Bind(("v_flightready", "kb1_lctrl+lshift+o"));

        var read = _setup.SettingsRead(settings with { Overlay = true, OverlayHotkey = CtrlShiftM });

        Assert.Equal(CtrlShiftM, read.OverlayHotkey);
        Assert.Equal(CtrlShiftM, _registrar.Held);
        Assert.Null(_setup.Note);
    }

    [Fact]
    public void SettingsRead_TheSwitchTurnedOffInTheFile_LetsGoOfTheHotkey()
    {
        var settings = _setup.Set(CtrlShiftO, new Settings { Overlay = true })!;

        _setup.SettingsRead(settings with { Overlay = false });

        Assert.Null(_registrar.Held);
        Assert.Equal(CtrlShiftO, _setup.Held);
    }

    [Fact]
    public void SendState_TheFirstOfferedBound_OffersTheNext()
    {
        _bindings = Bind(("v_flightready", "kb1_lalt+o"));

        _setup.SendState();

        Assert.Equal(new Hotkey("p", Ctrl: false, Alt: true, Shift: false, Win: false), LastState.Free);
    }

    [Fact]
    public void SendState_NothingNew_SendsNothingMore()
    {
        _setup.SendState();
        _setup.SendState();

        Assert.Single(_sent);
    }

    private ActionBindings Bind(params (string Action, string Input)[] rebinds)
    {
        var player = new Dictionary<ActionId, PlayerRebind>();
        foreach (var (action, input) in rebinds)
        {
            var map = BindingSamples.Defaults.Single(d => d.Name == action).ActionMap;
            player[new ActionId(map, action)] = new PlayerRebind(input, string.Empty);
        }

        return ActionBindings.Merge(BindingSamples.Defaults, player, _log);
    }

    /// <summary>A made-up Windows, which holds one hotkey and answers a registration as told.</summary>
    private sealed class FakeRegistrar : IHotkeyRegistrar
    {
        public HotkeyRegistration Answer { get; set; } = HotkeyRegistration.Registered;

        public Hotkey? Held { get; private set; }

        public int Registrations { get; private set; }

        public HotkeyRegistration Register(Hotkey hotkey)
        {
            Registrations++;
            if (Answer == HotkeyRegistration.Registered)
            {
                Held = hotkey;
            }

            return Answer;
        }

        public void Unregister() => Held = null;
    }
}
