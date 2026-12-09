using Mags.App;
using Mags.Game.Input;
using Mags.Protocol;

namespace Mags.Tests.App;

public sealed class HotkeyPressesTests
{
    private const ushort LeftCtrl = 0x1D;
    private const ushort Alt = 0x38;
    private const ushort LeftShift = 0x2A;
    private const ushort RightShift = 0x36;
    private const ushort LeftWin = 0x5B;

    private static readonly Hotkey CtrlShiftO = new("o", Ctrl: true, Alt: false, Shift: true, Win: false);
    private static readonly ScanCode O = GameKeys.Of("o")!.Value;
    private static readonly ScanCode P = GameKeys.Of("p")!.Value;

    private readonly HotkeyPresses _presses = new();

    public HotkeyPressesTests() => _presses.Set(CtrlShiftO);

    private bool Down(ScanCode key) => _presses.Key(key.Code, key.IsExtended, down: true);

    private bool Up(ScanCode key) => _presses.Key(key.Code, key.IsExtended, down: false);

    private void Hold(ushort code, bool extended = false) => _presses.Key(code, extended, down: true);

    private void Release(ushort code, bool extended = false) => _presses.Key(code, extended, down: false);

    [Fact]
    public void Key_Combination_IsAPress()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);

        Assert.True(Down(O));
    }

    [Fact]
    public void Key_ModifiersOnTheRightSide_IsAPress()
    {
        Hold(LeftCtrl, extended: true);
        Hold(RightShift);

        Assert.True(Down(O));
    }

    [Fact]
    public void Key_ADifferentKey_IsNoPress()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);

        Assert.False(Down(P));
    }

    [Fact]
    public void Key_AModifierMissing_IsNoPress()
    {
        Hold(LeftCtrl);

        Assert.False(Down(O));
    }

    [Fact]
    public void Key_AModifierReleased_IsNoPress()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);
        Release(LeftShift);

        Assert.False(Down(O));
    }

    [Theory]
    [InlineData(Alt, false)]
    [InlineData(Alt, true)]
    [InlineData(LeftWin, true)]
    public void Key_AModifierExtra_IsNoPress(ushort extra, bool extended)
    {
        Hold(LeftCtrl);
        Hold(LeftShift);
        Hold(extra, extended);

        Assert.False(Down(O));
    }

    [Fact]
    public void Key_FakeShiftWithE0_CountsAsNoShift()
    {
        Hold(LeftCtrl);
        Hold(LeftShift, extended: true);

        Assert.False(Down(O));
    }

    [Fact]
    public void Key_RepeatedWhileHeld_IsOnePress()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);

        Assert.True(Down(O));
        Assert.False(Down(O));
        Assert.False(Down(O));
    }

    [Fact]
    public void Key_ReleasedAndPressedAgain_IsASecondPress()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);
        Down(O);
        Up(O);

        Assert.True(Down(O));
    }

    [Fact]
    public void Key_HeldWithOtherModifiersThenTheRightOnes_IsNoPressUntilPressedAgain()
    {
        Hold(LeftCtrl);
        Assert.False(Down(O));
        Hold(LeftShift);

        // The key's repeat is no press, as with MOD_NOREPEAT, until it is let go and pressed again.
        Assert.False(Down(O));
        Up(O);
        Assert.True(Down(O));
    }

    [Fact]
    public void Hotkey_ThenRawInputDown_ActsOnce()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);

        Assert.True(_presses.Hotkey());
        Assert.False(Down(O));
    }

    [Fact]
    public void RawInputDown_ThenHotkey_ActsOnce()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);

        Assert.True(Down(O));
        Assert.False(_presses.Hotkey());
    }

    [Fact]
    public void Hotkey_AfterTheKeyUp_IsASecondPress()
    {
        Assert.True(_presses.Hotkey());
        Up(O);

        Assert.True(_presses.Hotkey());
    }

    [Fact]
    public void Hotkey_AfterAHotkeyWithoutTheKeyUp_IsASecondPress()
    {
        // Raw Input saw neither press, as with no reader running or an elevated window in front, and MOD_NOREPEAT sends
        // no WM_HOTKEY for a repeat.
        Assert.True(_presses.Hotkey());

        Assert.True(_presses.Hotkey());
    }

    [Fact]
    public void Key_AfterAHotkeyWithoutTheKeyUp_IsNoPress()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);
        _presses.Hotkey();

        Assert.False(Down(O));
    }

    [Fact]
    public void Set_TheSameCombination_KeepsItsKeyHeld()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);
        Down(O);
        _presses.Set(CtrlShiftO);

        Assert.False(_presses.Hotkey());
    }

    [Fact]
    public void Set_None_MatchesNothing()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);
        _presses.Set(null);

        Assert.False(Down(O));
        Assert.False(_presses.Hotkey());
    }

    [Fact]
    public void Cleared_MatchesNothing()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);
        _presses.Clear();

        Assert.False(Down(O));
        Assert.False(_presses.Hotkey());
    }

    [Fact]
    public void Set_AnotherCombination_MatchesItAlone()
    {
        _presses.Set(new Hotkey("p", Ctrl: true, Alt: false, Shift: false, Win: false));
        Hold(LeftCtrl);

        Assert.False(Down(O));
        Assert.True(Down(P));
    }

    [Fact]
    public void Set_KeepsTheModifiersHeld()
    {
        Hold(LeftCtrl);
        Hold(LeftShift);
        _presses.Set(new Hotkey("p", Ctrl: true, Alt: false, Shift: true, Win: false));

        Assert.True(Down(P));
    }
}
