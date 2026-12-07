using Mags.Install;

namespace Mags.Tests.Install;

public sealed class UpdateFeedTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_NoSetting_NoFeed(string? setting) => Assert.IsType<NoFeed>(UpdateFeed.Parse(setting).Value);

    [Fact]
    public void Parse_AnHttpsAddress_WebFeed()
    {
        var feed = Assert.IsType<WebFeed>(UpdateFeed.Parse(" https://feed.example/mags/ ").Value);

        Assert.Equal("https://feed.example/mags/", feed.Address.AbsoluteUri);
    }

    [Theory]
    [InlineData("http://feed.example/mags/")]
    [InlineData("HTTP://feed.example/mags/")]
    [InlineData("file://server/share/feed")]
    [InlineData("ftp://feed.example/")]
    [InlineData("https://")]
    public void Parse_AnAddressNotHttps_RefusedAsNotHttps(string setting)
    {
        var feed = Assert.IsType<RefusedFeed>(UpdateFeed.Parse(setting).Value);

        Assert.Equal(UpdateFeed.NotHttpsNote, feed.Note);
    }

    [Theory]
    [InlineData("https://user:password@feed.example/")]
    [InlineData("https://token@feed.example/")]
    public void Parse_AnAddressWithAUserOrPassword_RefusedAsHoldingAPassword(string setting) =>
        Assert.Equal(UpdateFeed.PasswordNote, Assert.IsType<RefusedFeed>(UpdateFeed.Parse(setting).Value).Note);

    [Theory]
    [InlineData(@"C:\Releases")]
    [InlineData(@"\\server\share\releases")]
    public void Parse_AFullPath_FolderFeed(string setting) =>
        Assert.Equal(setting, Assert.IsType<FolderFeed>(UpdateFeed.Parse(setting).Value).Folder);

    [Theory]
    [InlineData("releases")]
    [InlineData(@"..\releases")]
    [InlineData(@"C:releases")]
    public void Parse_APathNotFull_RefusedAsNotFull(string setting) =>
        Assert.Equal(UpdateFeed.NotFullPathNote, Assert.IsType<RefusedFeed>(UpdateFeed.Parse(setting).Value).Note);
}
