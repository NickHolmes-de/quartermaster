using Mags.Protocol;

namespace Mags.Tests.Protocol;

public sealed class HotkeyTests
{
    [Theory]
    [InlineData("o", true, false, false, false, true)]
    [InlineData("o", false, true, false, false, true)]
    [InlineData("o", false, false, false, true, true)]
    [InlineData("o", true, true, false, true, true)]
    [InlineData("o", true, true, false, false, false)]
    [InlineData("o", true, true, true, false, false)]
    [InlineData("f9", true, true, false, false, true)]
    [InlineData("7", true, false, true, false, true)]
    [InlineData("f9", false, false, false, false, true)]
    [InlineData("f24", false, false, true, false, true)]
    [InlineData("o", false, false, true, false, false)]
    [InlineData("o", false, false, false, false, false)]
    [InlineData("f0", false, false, false, false, false)]
    [InlineData("f25", true, false, false, false, false)]
    [InlineData("f01", true, false, false, false, false)]
    [InlineData("space", true, false, false, false, false)]
    [InlineData("O", true, false, false, false, false)]
    public void IsAllowed_ByKeyAndModifiers(string key, bool ctrl, bool alt, bool shift, bool win, bool allowed) =>
        Assert.Equal(allowed, new Hotkey(key, ctrl, alt, shift, win).IsAllowed);

    [Fact]
    public void IsAllowed_NoKey_IsFalse() => Assert.False(new Hotkey(null!, Ctrl: true, Alt: false, Shift: false, Win: false).IsAllowed);

    [Fact]
    public void Text_NamesTheModifiersInOrderThenTheKey() =>
        Assert.Equal("Ctrl+Alt+Shift+Win+O", new Hotkey("o", Ctrl: true, Alt: true, Shift: true, Win: true).Text);
}
