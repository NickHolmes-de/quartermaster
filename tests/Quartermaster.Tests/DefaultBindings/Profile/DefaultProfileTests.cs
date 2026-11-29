using Quartermaster.DefaultBindings.Profile;

namespace Quartermaster.Tests.DefaultBindings.Profile;

public class DefaultProfileTests
{
    private readonly IReadOnlyList<ProfileAction> _actions = DefaultProfile.Read(Samples.Profile, Samples.Labels);

    [Fact]
    public void Read_TheSample_GivesEveryActionInTheProfilesOrder()
    {
        Assert.Equal(
            ["v_emergency_exit", "v_toggle_mining_mode", "v_toggle_landing_system", "v_pitch", "prone_rollleft", "ui_textfield_enter", "ui_textfield_quote"],
            _actions.Select(a => a.Name));
    }

    [Fact]
    public void Read_AKeyboardAttribute_GivesTheBindingWithTheDevice()
    {
        Assert.Equal(
            new ProfileAction("spaceship_movement", "v_toggle_landing_system", "kb1_n", "tap", "Flight - Movement", "Landing System (Toggle)"),
            Action("v_toggle_landing_system"));
    }

    [Fact]
    public void Read_ABindingWithAModifier_KeepsItAsTheProfileWritesIt()
    {
        Assert.Equal("kb1_u+lshift", Action("v_emergency_exit").Binding);
    }

    [Theory]
    [InlineData("v_toggle_mining_mode")]
    [InlineData("v_pitch")]
    public void Read_AnActionWithNoKeyboardBinding_GivesAnEmptyBinding(string name)
    {
        Assert.Equal("", Action(name).Binding);
    }

    [Fact]
    public void Read_AKeyboardElement_GivesItsInputAndActivationMode()
    {
        var action = Action("prone_rollleft");

        Assert.Equal(("kb1_q", "double_tap"), (action.Binding, action.ActivationMode));
    }

    [Fact]
    public void Read_SeveralKeyboardInputs_GivesTheFirst()
    {
        Assert.Equal("kb1_enter", Action("ui_textfield_enter").Binding);
    }

    [Fact]
    public void Read_AnActionMapWithNoLabel_TakesItsNameAsTheCategory()
    {
        Assert.Equal("ui_textfield", Action("ui_textfield_enter").Category);
    }

    [Theory]
    [InlineData("ui_textfield_enter")]
    [InlineData("ui_textfield_quote")]
    public void Read_AnActionWithNoLabelInTheText_GivesAnEmptyDisplayName(string name)
    {
        Assert.Equal("", Action(name).DisplayName);
    }

    private ProfileAction Action(string name) => _actions.Single(a => a.Name == name);
}
