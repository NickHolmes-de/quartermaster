using Quartermaster.Voice.Buttons;

namespace Quartermaster.Tests.Voice;

public sealed class ButtonMatcherTests
{
    private static readonly PushToTalkButton RightCtrl = PushToTalkButton.Key(0x1D, extended: true);
    private const string TriggerPath = @"\\?\HID#VID_BEEF&PID_CAFE#2";
    private static readonly PushToTalkButton Trigger = PushToTalkButton.Controller(0xBEEF, 0xCAFE, TriggerPath, 5);

    [Fact]
    public void Key_ThePickedKey_GivesItsPressAndRelease()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(RightCtrl, null));

        Assert.Equal([new ButtonEvent(PushToTalkMode.Private, ButtonEventKind.Pressed)], matcher.Key(0x1D, extended: true, down: true));
        Assert.Equal([new ButtonEvent(PushToTalkMode.Private, ButtonEventKind.Released)], matcher.Key(0x1D, extended: true, down: false));
    }

    [Fact]
    public void Key_AnotherKey_GivesNothing()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(RightCtrl, null));

        // Left Ctrl has the same scan code without E0.
        Assert.Empty(matcher.Key(0x1D, extended: false, down: true));
        Assert.Empty(matcher.Key(0x1E, extended: false, down: true));
    }

    [Fact]
    public void Key_RepeatedWhileHeld_GivesOnePress()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(null, RightCtrl));

        Assert.Single(matcher.Key(0x1D, extended: true, down: true));
        Assert.Empty(matcher.Key(0x1D, extended: true, down: true));
    }

    [Fact]
    public void Report_ThePickedButtonsDevice_GivesItsPressAndRelease()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(null, Trigger));
        matcher.Devices([new ControllerDevice(7, 0xBEEF, 0xCAFE, TriggerPath)]);

        Assert.True(matcher.Watches(7));
        Assert.Equal([new ButtonEvent(PushToTalkMode.Shared, ButtonEventKind.Pressed)], matcher.Report(7, [2, 5]));
        Assert.Empty(matcher.Report(7, [2, 5, 6]));
        Assert.Equal([new ButtonEvent(PushToTalkMode.Shared, ButtonEventKind.Released)], matcher.Report(7, [2]));
    }

    [Fact]
    public void Watches_AnotherDevice_IsFalse()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(null, Trigger));
        matcher.Devices([new ControllerDevice(7, 0xBEEF, 0xCAFE, TriggerPath), new ControllerDevice(8, 0x1111, 0x2222, "other")]);

        Assert.False(matcher.Watches(8));
        Assert.Empty(matcher.Report(8, [5]));
    }

    [Fact]
    public void Devices_TwoOfTheModel_TakesTheOneWithThePath()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(null, Trigger));

        matcher.Devices([new ControllerDevice(7, 0xBEEF, 0xCAFE, "first"), new ControllerDevice(8, 0xBEEF, 0xCAFE, TriggerPath)]);

        Assert.False(matcher.Watches(7));
        Assert.True(matcher.Watches(8));
    }

    [Fact]
    public void Devices_ThePathGone_TakesTheFirstOfTheModel()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(null, Trigger));

        matcher.Devices([new ControllerDevice(7, 0xBEEF, 0xCAFE, "another port")]);

        Assert.True(matcher.Watches(7));
    }

    [Fact]
    public void Devices_TheDeviceGoesWhileHeld_ReleasesItAndSaysItIsMissingUntilItIsBack()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(null, Trigger));
        var device = new ControllerDevice(7, 0xBEEF, 0xCAFE, TriggerPath);
        Assert.Empty(matcher.Devices([device]));
        matcher.Report(7, [5]);

        Assert.Equal(
            [new ButtonEvent(PushToTalkMode.Shared, ButtonEventKind.Released), new ButtonEvent(PushToTalkMode.Shared, ButtonEventKind.DeviceMissing)],
            matcher.Devices([]));
        Assert.Empty(matcher.Devices([]));
        Assert.Equal([new ButtonEvent(PushToTalkMode.Shared, ButtonEventKind.DeviceBack)], matcher.Devices([device with { Handle = 9 }]));
        Assert.True(matcher.Watches(9));
    }

    [Fact]
    public void Devices_MissingAtTheStart_SaysSo()
    {
        var matcher = new ButtonMatcher(new PushToTalkButtons(null, Trigger));

        Assert.Equal([new ButtonEvent(PushToTalkMode.Shared, ButtonEventKind.DeviceMissing)], matcher.Devices([]));
    }

    [Fact]
    public void SameButtonAs_TheSameKeyOrControllerButton_IsTrue()
    {
        Assert.True(RightCtrl.SameButtonAs(PushToTalkButton.Key(0x1D, extended: true)));
        Assert.False(RightCtrl.SameButtonAs(PushToTalkButton.Key(0x1D, extended: false)));
        Assert.True(Trigger.SameButtonAs(PushToTalkButton.Controller(0xBEEF, 0xCAFE, TriggerPath, 5)));
        Assert.False(Trigger.SameButtonAs(PushToTalkButton.Controller(0xBEEF, 0xCAFE, TriggerPath, 6)));
        Assert.False(Trigger.SameButtonAs(RightCtrl));
    }

    [Fact]
    public void Clash_TheOtherModesButton_IsRefused()
    {
        var buttons = new PushToTalkButtons(RightCtrl, Trigger);

        Assert.Equal(new OtherModesButton(PushToTalkMode.Private), buttons.Clash(PushToTalkMode.Shared, RightCtrl, "f13")?.Value);
        Assert.Equal(new OtherModesButton(PushToTalkMode.Shared), buttons.Clash(PushToTalkMode.Private, Trigger, "f13")?.Value);
        Assert.Null(buttons.Clash(PushToTalkMode.Private, RightCtrl, "f13"));
    }

    /// <summary>The pick refuses the mute key; <see cref="PushToTalkButtons.Holding"/> is the same rule the other way round (#227).</summary>
    [Fact]
    public void Clash_TheMuteKey_IsRefused_AndHoldingNamesTheModeWhoseButtonItIs()
    {
        var f13 = PushToTalkButton.Key(0x64, extended: false);
        var buttons = new PushToTalkButtons(null, f13);

        Assert.IsType<TheMuteKey>(new PushToTalkButtons(null, null).Clash(PushToTalkMode.Private, f13, "f13")?.Value);
        Assert.Null(new PushToTalkButtons(null, null).Clash(PushToTalkMode.Private, f13, "f14"));
        Assert.Equal(PushToTalkMode.Shared, buttons.Holding("f13"));
        Assert.Null(buttons.Holding("f14"));
        Assert.Null(new PushToTalkButtons(Trigger, null).Holding("f13"));
    }
}
