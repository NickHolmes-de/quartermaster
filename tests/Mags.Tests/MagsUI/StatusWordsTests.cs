using Mags.Protocol;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class StatusWordsTests
{
    [Fact]
    public void Game_AChannelAndBuildWithAControlCharacter_AreCleaned()
    {
        var text = StatusWords.Game(new AppActivity.Recording($"L{(char)0x1B}IVE", $"4.10{(char)0x1B}"));

        Assert.Equal("Running on L?IVE, build 4.10?.", text);
    }
}
