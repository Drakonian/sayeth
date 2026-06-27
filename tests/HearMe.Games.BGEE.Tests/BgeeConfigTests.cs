using HearMe.Games.BGEE;

namespace HearMe.Games.BGEE.Tests;

public class BgeeConfigTests
{
    [Fact]
    public void DefaultValues()
    {
        var config = new BgeeConfig();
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
}
