using System.Text;
using Quartermaster.DefaultBindings.Profile;

namespace Quartermaster.Tests.DefaultBindings.Profile;

public class LabelsTests
{
    [Theory]
    [InlineData("@ui_CIToggleLandingSystem", "Landing System (Toggle)")]
    [InlineData("@ui_CIPitch", "Pitch")]
    [InlineData("@UI_CIPITCH", "Pitch")]
    [InlineData("@ui_NotInTheText", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData(" Plain text ", "Plain text")]
    public void Resolve_AReference_GivesItsText(string? reference, string text)
    {
        Assert.Equal(text, Samples.Labels.Resolve(reference));
    }

    [Fact]
    public void Resolve_AKeyOnTwoLines_GivesTheFirst()
    {
        Assert.Equal("Emergency Exit Seat", Samples.Labels.Resolve("@ui_CIEmergencyExit"));
    }

    [Fact]
    public void Parse_ATextWithAByteOrderMarkAndCarriageReturns_ReadsTheFirstKey()
    {
        var labels = Labels.Parse(Encoding.UTF8.GetBytes("\uFEFFui_A=First \r\nui_B=Second\r\n"));

        Assert.Equal(("First", "Second"), (labels.Resolve("@ui_A"), labels.Resolve("@ui_B")));
    }
}
