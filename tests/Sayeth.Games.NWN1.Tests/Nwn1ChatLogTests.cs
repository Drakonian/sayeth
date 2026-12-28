using Sayeth.Games.NWN1;

namespace Sayeth.Games.NWN1.Tests;

public sealed class Nwn1ChatLogTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sayeth_nwn_").FullName;
    private string LogFolder => Path.Combine(_dir, "logs");
    private string SettingsFile => Path.Combine(_dir, "settings.tml");

    public void Dispose() => Directory.Delete(_dir, true);

    // The layout the game itself writes, with its schema section, which names the same setting
    private const string GameFile = """
        [game]
        	gore = 1
        	[game.log]
        		[game.log.chat]
        			[game.log.chat.all]
        				enabled = false
        			[game.log.chat.emotes]
        				enabled = false
        			[game.log.chat.text]
        				enabled = false
        [graphics]
        	vsync = true
        ["~~schema"]
        	["~~schema".binds]
        		["~~schema".binds."game.log.chat.all.enabled"]
        			default = false
        	[["~~schema".ini-deprecations]]
        		idx = 0

        """;

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void WithLogOn_ChangesOnlyThatSetting_InTheGamesOwnFile(string lineEnd)
    {
        // Git decides which line ends this source file has, and the text above has the same
        var file = GameFile.ReplaceLineEndings(lineEnd);
        var expected = file.Replace($"all]{lineEnd}\t\t\t\tenabled = false", $"all]{lineEnd}\t\t\t\tenabled = true");
        Assert.NotEqual(file, expected);

        Assert.False(Nwn1ChatLog.IsOn(file));
        Assert.Equal(expected, Nwn1ChatLog.WithLogOn(file));
        Assert.True(Nwn1ChatLog.IsOn(expected));
    }

    [Theory]
    [InlineData("game.log.chat.all.enabled = false", "game.log.chat.all.enabled = true")]
    [InlineData("[game.log.chat]\nall.enabled=false # off\n", "[game.log.chat]\nall.enabled=true # off\n")]
    [InlineData("[ game . log . \"chat\" . all ]\nenabled = false\n", "[ game . log . \"chat\" . all ]\nenabled = true\n")]
    [InlineData("[game.log.chat.all] # log\n[ui]\nscale = 1\n", "[game.log.chat.all] # log\nenabled = true\n[ui]\nscale = 1\n")]
    [InlineData("[ui]\nscale = 1\n", "[ui]\nscale = 1\n[game.log.chat.all]\nenabled = true\n")]
    [InlineData("[ui]\nscale = 1", "[ui]\nscale = 1\n[game.log.chat.all]\nenabled = true\n")]
    [InlineData("[ui]\r\nscale = 1\r\n", "[ui]\r\nscale = 1\r\n[game.log.chat.all]\r\nenabled = true\r\n")]
    [InlineData("[game.log.chat.all]\r\nenabled = false\r\n", "[game.log.chat.all]\r\nenabled = true\r\n")]
    [InlineData("", "[game.log.chat.all]\nenabled = true\n")]
    public void WithLogOn_HandlesEveryWayToWriteTheSetting(string toml, string expected)
    {
        Assert.False(Nwn1ChatLog.IsOn(toml));
        Assert.Equal(expected, Nwn1ChatLog.WithLogOn(toml));
        Assert.True(Nwn1ChatLog.IsOn(expected));
        Assert.Equal(expected, Nwn1ChatLog.WithLogOn(expected));
    }

    [Fact]
    public void WithLogOn_RemovesTheLineOldGuidesRecommended()
    {
        const string toml = "game.log.chat.all = true\n[game.log.chat.all]\nenabled = false\n";

        Assert.False(Nwn1ChatLog.IsOn(toml));
        Assert.Equal("[game.log.chat.all]\nenabled = true\n", Nwn1ChatLog.WithLogOn(toml));
    }

    [Fact]
    public void TurnOn_KeepsEveryOtherByte_AndACopyOfTheOldFile()
    {
        byte[] name = [0xEF, 0xBB, 0xBF, .. "name = \""u8, 0xD0, 0x96, 0xFF, 0x8D, .. "\"\n"u8];
        byte[] before = [.. name, .. "[game.log.chat.all]\nenabled = false\n"u8];
        File.WriteAllBytes(SettingsFile, before);

        Nwn1ChatLog.TurnOn(LogFolder + Path.DirectorySeparatorChar);

        Assert.Equal([.. name, .. "[game.log.chat.all]\nenabled = true\n"u8], File.ReadAllBytes(SettingsFile));
        Assert.Equal(before, File.ReadAllBytes(SettingsFile + ".sayeth-backup"));
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void GetState_ReadsTheFileBesideTheLogFolder()
    {
        Assert.Equal(ChatLogState.NoSettingsFile, Nwn1ChatLog.GetState(LogFolder));

        File.WriteAllText(SettingsFile, GameFile);
        Assert.Equal(ChatLogState.Off, Nwn1ChatLog.GetState(LogFolder));

        Nwn1ChatLog.TurnOn(LogFolder);
        Assert.Equal(ChatLogState.On, Nwn1ChatLog.GetState(LogFolder));
    }
}
