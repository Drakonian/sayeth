using Sayeth.Core.TTS;
using Sayeth.Games.Fallout1;

namespace Sayeth.Games.Fallout1.Tests;

public class Fallout1ConfigTests
{
    [Fact]
    public void Defaults_TargetHiResPatchBuild()
    {
        var config = new Fallout1Config();

        Assert.Equal("Fallout", config.GameName);
        Assert.Contains("falloutwHR", config.ProcessNames);
        Assert.Contains("falloutw", config.ProcessNames);
        // Steam + Hi-Res Patch 4.1.8 reply buffer RVA (absolute 0x58DAF8 at base 0x400000)
        Assert.Equal(0x18DAF8, config.ReplyBufferRva);
        Assert.Equal(0x3505F1DCu, config.BuildTimestamp);
        Assert.Equal(VoiceType.Male, config.DialogueVoice);
    }

    [Fact]
    public void ProcessNames_TryHiResBeforeVanilla()
    {
        var config = new Fallout1Config();

        Assert.Equal("falloutwHR", config.ProcessNames[0]);
    }
}
