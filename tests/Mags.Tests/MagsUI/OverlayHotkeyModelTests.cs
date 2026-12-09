using Avalonia.Input;
using Mags.Protocol;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class OverlayHotkeyModelTests
{
    private static readonly Hotkey CtrlShiftO = new("o", Ctrl: true, Alt: false, Shift: true, Win: false);

    private readonly OverlayHotkeyModel _model = new();
    private readonly List<Hotkey?> _requested = [];

    public OverlayHotkeyModelTests() => _model.HotkeyRequested += _requested.Add;

    [Fact]
    public void KeyPressed_NotPicking_IsNotTheFields()
    {
        _model.Show(new AppMessage.OverlayHotkeyState(null, CtrlShiftO, null, null));

        Assert.False(_model.KeyPressed(PhysicalKey.O, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Empty(_requested);
    }

    [Fact]
    public void KeyPressed_ALetterWithCtrlAndShift_AsksForIt()
    {
        StartPick();

        Assert.True(_model.KeyPressed(PhysicalKey.ControlLeft, KeyModifiers.Control));
        Assert.True(_model.KeyPressed(PhysicalKey.O, KeyModifiers.Control | KeyModifiers.Shift));

        Assert.Equal([CtrlShiftO], _requested);
        Assert.False(_model.Picking);
    }

    [Fact]
    public void KeyPressed_AFunctionKeyAlone_AsksForIt()
    {
        StartPick();

        _model.KeyPressed(PhysicalKey.F9, KeyModifiers.None);

        Assert.Equal([new Hotkey("f9", Ctrl: false, Alt: false, Shift: false, Win: false)], _requested);
    }

    [Fact]
    public void KeyPressed_ALetterAlone_SaysWhyAndKeepsPicking()
    {
        StartPick();

        Assert.True(_model.KeyPressed(PhysicalKey.O, KeyModifiers.Shift));

        Assert.Empty(_requested);
        Assert.True(_model.Picking);
        Assert.StartsWith("A letter or a digit needs", _model.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void KeyPressed_ALetterWithCtrlAndAlt_IsRefusedAsAltGr()
    {
        StartPick();

        _model.KeyPressed(PhysicalKey.O, KeyModifiers.Control | KeyModifiers.Alt);

        Assert.Empty(_requested);
        Assert.True(_model.Picking);
        Assert.Contains("AltGr", _model.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void FieldLeft_WhilePicking_StopsThePick()
    {
        StartPick();
        _model.KeyPressed(PhysicalKey.O, KeyModifiers.None);

        _model.FieldLeft();

        Assert.False(_model.Picking);
        Assert.Equal("", _model.Note);
        Assert.False(_model.KeyPressed(PhysicalKey.O, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Empty(_requested);
    }

    [Fact]
    public void KeyPressed_AKeyNoHotkeyMayBe_SaysWhich()
    {
        StartPick();

        _model.KeyPressed(PhysicalKey.Space, KeyModifiers.Control);

        Assert.Empty(_requested);
        Assert.StartsWith("Use a letter, a digit or F1 to F24", _model.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void KeyPressed_Escape_StopsThePick()
    {
        StartPick();

        _model.KeyPressed(PhysicalKey.Escape, KeyModifiers.None);

        Assert.False(_model.Picking);
        Assert.Empty(_requested);
        Assert.Equal("None", _model.FieldText);
    }

    [Theory]
    [InlineData(PhysicalKey.A, "a")]
    [InlineData(PhysicalKey.Z, "z")]
    [InlineData(PhysicalKey.Digit0, "0")]
    [InlineData(PhysicalKey.Digit9, "9")]
    [InlineData(PhysicalKey.F1, "f1")]
    [InlineData(PhysicalKey.F24, "f24")]
    [InlineData(PhysicalKey.NumPad1, null)]
    [InlineData(PhysicalKey.Enter, null)]
    [InlineData(PhysicalKey.Space, null)]
    public void NameOf_TheKeysAHotkeyMayBe(PhysicalKey key, string? name) => Assert.Equal(name, OverlayHotkeyModel.NameOf(key));

    [Fact]
    public void Show_TheOneHeld_ShowsItAndOffersNoOther()
    {
        _model.Show(new AppMessage.OverlayHotkeyState(CtrlShiftO, new Hotkey("m", true, false, true, false), null, null));

        Assert.Equal("Ctrl+Shift+O", _model.FieldText);
        Assert.Equal("", _model.FreeText);
        Assert.True(_model.IsSet);
    }

    [Fact]
    public void Show_NoneHeld_OffersTheFreeOne()
    {
        _model.Show(new AppMessage.OverlayHotkeyState(null, CtrlShiftO, null, null));

        Assert.Equal("Use Ctrl+Shift+O", _model.FreeText);
        _model.UseFree.Execute(null);
        Assert.Equal([CtrlShiftO], _requested);
    }

    [Fact]
    public void Show_BoundInGame_NamesTheAction()
    {
        _model.Show(new AppMessage.OverlayHotkeyState(null, null, HotkeyRefusal.BoundInGame, "Flight Ready"));

        Assert.StartsWith("The game uses that combination for Flight Ready", _model.RefusalText, StringComparison.Ordinal);
    }

    [Fact]
    public void Show_ModifierBoundInGame_NamesTheAction()
    {
        _model.Show(new AppMessage.OverlayHotkeyState(null, null, HotkeyRefusal.ModifierBoundInGame, "Prone"));

        Assert.StartsWith("The game uses a modifier of that combination on its own for Prone", _model.RefusalText, StringComparison.Ordinal);
    }

    [Fact]
    public void Show_TakenByAnotherProgram_SaysSo()
    {
        _model.Show(new AppMessage.OverlayHotkeyState(null, null, HotkeyRefusal.TakenByAnotherProgram, null));

        Assert.StartsWith("Another program uses that combination", _model.RefusalText, StringComparison.Ordinal);
    }

    [Fact]
    public void Clear_AsksForNone()
    {
        _model.Show(new AppMessage.OverlayHotkeyState(CtrlShiftO, null, null, null));

        _model.Clear.Execute(null);

        Assert.Equal([null], _requested);
    }

    [Fact]
    public void Pick_BeforeTheAppHasSaid_DoesNotPick()
    {
        _model.Pick.Execute(null);

        Assert.False(_model.Picking);
    }

    private void StartPick()
    {
        _model.Show(new AppMessage.OverlayHotkeyState(null, CtrlShiftO, null, null));
        _model.Pick.Execute(null);
        Assert.True(_model.Picking);
    }
}
