using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;

namespace Quartermaster.Tests.Game.Input;

public class InputSequenceTests
{
    [Fact]
    public void For_ATap_PutsTheKeyDownBriefly()
    {
        Assert.Equal("n down, wait 50 ms, n up", Describe("kb1_n", new Tap()));
    }

    [Fact]
    public void For_ATapWithAModifier_HoldsTheModifierAroundTheKey()
    {
        Assert.Equal(
            "lalt down, wait 20 ms, n down, wait 50 ms, n up, lalt up",
            Describe("kb1_lalt+n", new Tap()));
    }

    [Fact]
    public void For_SeveralModifiers_PutsThemDownShiftCtrlAltAndUpInReverse()
    {
        Assert.Equal(
            "lshift down, lctrl down, ralt down, wait 20 ms, m down, wait 50 ms, m up, ralt up, lctrl up, lshift up",
            Describe("kb1_ralt+lctrl+m+lshift", new Tap()));
    }

    [Fact]
    public void For_ADoubleTap_TapsTwiceWithTheModifiersHeldThroughout()
    {
        Assert.Equal(
            "rctrl down, wait 20 ms, f6 down, wait 50 ms, f6 up, wait 50 ms, f6 down, wait 50 ms, f6 up, rctrl up",
            Describe("kb1_rctrl+f6", new DoubleTap()));
    }

    [Fact]
    public void For_AHoldForASetTime_HoldsTheKeyThatLong()
    {
        Assert.Equal(
            "np_5 down, wait 350 ms, np_5 up",
            Describe("kb1_np_5", new HoldFor(TimeSpan.FromMilliseconds(350))));
    }

    [Fact]
    public void For_AHold_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => InputSequence.For(Key("kb1_n"), new Hold()));
    }

    [Fact]
    public void DownAndUp_AHold_PutTheKeyDownWithItsModifiersAndLetGoInReverse()
    {
        var key = Key("kb1_u+lshift");

        Assert.Equal("lshift down, wait 20 ms, u down", string.Join(", ", InputSequence.Down(key)));
        Assert.Equal("u up, lshift up", string.Join(", ", InputSequence.Up(key)));
    }

    [Fact]
    public void For_AnExtendedKey_SendsItsCodeWithTheExtendedFlag()
    {
        var steps = InputSequence.For(Key("kb1_rctrl+up"), new Tap());

        Assert.All(steps.Where(step => step.Kind != InputStepKind.Wait), step => Assert.True(step.Key.IsExtended));
        Assert.Equal([0x1D, 0x48], steps.Where(step => step.Kind == InputStepKind.Down).Select(step => (int)step.Key.Code));
    }

    private static string Describe(string binding, Press press) => string.Join(", ", InputSequence.For(Key(binding), press));

    private static SendableKey Key(string binding) => ScanCodes.Of(KeyBinding.Parse(binding)!)!;
}
