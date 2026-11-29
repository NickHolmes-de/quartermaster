using Quartermaster.Game.Bindings;

namespace Quartermaster.Tests.Game.Bindings;

public class KeyBindingTests
{
    [Theory]
    [InlineData("kb1_n", "n", (int)(ModifierKeys.None))]
    [InlineData("kb1_lalt+n", "n", (int)(ModifierKeys.LeftAlt))]
    [InlineData("kb1_u+lshift", "u", (int)(ModifierKeys.LeftShift))]
    [InlineData("kb1_f6+lalt", "f6", (int)(ModifierKeys.LeftAlt))]
    [InlineData("kb1_lshift+lctrl+m", "m", (int)(ModifierKeys.LeftShift | ModifierKeys.LeftCtrl))]
    [InlineData("kb1_rctrl+np_5", "np_5", (int)(ModifierKeys.RightCtrl))]
    [InlineData("kb1_ralt+K", "k", (int)(ModifierKeys.RightAlt))]
    [InlineData("kb1_lalt+mwheel_up", "mwheel_up", (int)(ModifierKeys.LeftAlt))]
    public void Parse_AKeyboardBinding_GivesItsKeyAndModifiers(string text, string key, int modifiers)
    {
        Assert.Equal(new KeyBinding(key, (ModifierKeys)modifiers), KeyBinding.Parse(text));
    }

    [Theory]
    [InlineData("kb1_n", "n")]
    [InlineData("kb1_u+lshift", "lshift+u")]
    [InlineData("kb1_lalt+rctrl+lshift+n", "lshift+rctrl+lalt+n")]
    public void Text_WritesTheModifiersShiftCtrlAltThenTheKey(string text, string written)
    {
        Assert.Equal(written, KeyBinding.Parse(text)!.Text);
    }

    [Theory]
    [InlineData("kb1_lshift", "lshift", (int)(ModifierKeys.None))]
    [InlineData("kb1_lshift+lctrl", "lctrl", (int)(ModifierKeys.LeftShift))]
    public void Parse_ModifiersOnly_IsBoundToTheLastOne(string text, string key, int modifiers)
    {
        Assert.Equal(new KeyBinding(key, (ModifierKeys)modifiers), KeyBinding.Parse(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("kb1_ ")]
    [InlineData("kb1_")]
    [InlineData("js1_button7")]
    [InlineData("mo1_mouse2")]
    [InlineData("kbd_n")]
    public void Parse_NoKeyboardBinding_GivesNull(string text)
    {
        Assert.Null(KeyBinding.Parse(text));
    }

    [Fact]
    public void Parse_TwoKeys_Throws()
    {
        Assert.Throws<FormatException>(() => KeyBinding.Parse("kb1_a+b"));
    }
}
