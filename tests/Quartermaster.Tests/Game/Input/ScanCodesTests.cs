using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;

namespace Quartermaster.Tests.Game.Input;

public class ScanCodesTests
{
    [Theory]
    [InlineData("escape", 0x01, false)]
    [InlineData("1", 0x02, false)]
    [InlineData("0", 0x0B, false)]
    [InlineData("q", 0x10, false)]
    [InlineData("p", 0x19, false)]
    [InlineData("a", 0x1E, false)]
    [InlineData("l", 0x26, false)]
    [InlineData("z", 0x2C, false)]
    [InlineData("m", 0x32, false)]
    [InlineData("f10", 0x44, false)]
    [InlineData("f12", 0x58, false)]
    [InlineData("np_0", 0x52, false)]
    [InlineData("np_enter", 0x1C, true)]
    [InlineData("np_divide", 0x35, true)]
    [InlineData("ralt", 0x38, true)]
    [InlineData("pgdn", 0x51, true)]
    public void TryGet_AKey_GivesItsScanCode(string name, int code, bool extended)
    {
        Assert.True(ScanCodes.TryGet(name, out var scanCode));
        Assert.Equal(new ScanCode(name, (ushort)code, extended), scanCode);
    }

    [Theory]
    [InlineData("kb1_mouse2")]
    [InlineData("kb1_mwheel_up")]
    [InlineData("kb1_lalt+maxis_z")]
    public void Of_AMouseInput_GivesNone(string binding)
    {
        Assert.Null(ScanCodes.Of(KeyBinding.Parse(binding)!));
    }

    [Fact]
    public void Of_EveryKeyboardKeyOfTheDefaults_HasAScanCode()
    {
        // Mouse inputs, head tracking, "]" and Pause can't be sent. The profile binds the last two only to
        // hidden actions (toggle_trackview, debug_pause).
        string[] notKeys = ["mouse", "mwheel_", "maxis_", "hmd_", "]", "pause"];
        var unsendable = DefaultActions.All
            .Select(action => KeyBinding.Parse(action.Binding))
            .OfType<KeyBinding>()
            .Where(binding => !notKeys.Any(prefix => binding.Key.StartsWith(prefix, StringComparison.Ordinal)))
            .Where(binding => ScanCodes.Of(binding) is null)
            .Select(binding => binding.Key)
            .Distinct();

        Assert.Empty(unsendable);
    }
}
