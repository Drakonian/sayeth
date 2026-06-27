using HearMe.Games.BGEE;

namespace HearMe.Games.BGEE.Tests;

public class BgeeConfigTests
{
    [Fact]
    public void DefaultValues()
    {
        var config = new BgeeConfig();
        Assert.Null(config.GamePath);
        Assert.Null(config.LogDirectoryPath);
        Assert.Equal("hearme_dialog.log", config.LogFileName);
        Assert.False(config.ReadPlayerChoices);
        Assert.False(config.ReadJournalEntries);
        Assert.Equal("PlayerName", config.PlayerName);
        Assert.Equal("Baldur's Gate: Enhanced Edition", config.GameName);
    }

    [Fact]
    public void GameName_IsConfigurable_ForBg2ee()
    {
        var config = new BgeeConfig { GameName = "Baldur's Gate II: Enhanced Edition" };
        Assert.Equal("Baldur's Gate II: Enhanced Edition", config.GameName);
    }

    [Fact]
    public void GetLogFilePath_UsesCustomDirectory()
    {
        var config = new BgeeConfig { LogDirectoryPath = @"C:\Custom" };
        Assert.Equal(@"C:\Custom\hearme_dialog.log", config.GetLogFilePath());
    }

    [Fact]
    public void GetLogFilePath_FallsBackToDefault()
    {
        var config = new BgeeConfig();
        var path = config.GetLogFilePath();
        Assert.Contains("Baldur's Gate - Enhanced Edition", path);
        Assert.EndsWith("hearme_dialog.log", path);
    }

    [Fact]
    public void GetDefaultLogDirectory_ContainsExpectedPath()
    {
        var dir = BgeeConfig.GetDefaultLogDirectory();
        Assert.Contains("Baldur's Gate - Enhanced Edition", dir);
    }
}
