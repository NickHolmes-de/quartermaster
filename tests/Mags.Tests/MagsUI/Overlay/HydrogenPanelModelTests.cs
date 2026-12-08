using Mags.Protocol;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class HydrogenPanelModelTests
{
    [Theory]
    [InlineData(23, "Hydrogen: 23 min at this burn")]
    [InlineData(2, "Hydrogen: 2 min at this burn")]
    [InlineData(1, "Hydrogen: under 2 min at this burn")]
    [InlineData(0, "Hydrogen: under 2 min at this burn")]
    public void Show_AReading_SaysItsMinutes(int minutes, string text)
    {
        var model = new HydrogenPanelModel();

        model.Show(new AppMessage.HydrogenReading(minutes));

        Assert.Equal(text, model.Reading);
        Assert.True(model.Showing);
    }

    [Fact]
    public void Show_TheReadingGoing_StopsShowingAndRaisesTheChangeOnce()
    {
        var model = new HydrogenPanelModel();
        var raised = 0;
        model.ShowingChanged += () => raised++;

        model.Show(new AppMessage.HydrogenReading(10));
        model.Show(new AppMessage.HydrogenReading(9));
        model.Show(null);

        Assert.False(model.Showing);
        Assert.Equal(2, raised);
        Assert.Equal("Hydrogen: no reading at this burn", model.Reading);
    }
}
