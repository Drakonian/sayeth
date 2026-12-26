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
        Assert.Equal([FalloutBuild.HiResPatch, FalloutBuild.Original], config.Builds);
        // Absolute 0x58DAF8 at image base 0x400000
        Assert.Equal(0x18DAF8, FalloutBuild.HiResPatch.ReplyBufferRva);
        Assert.Equal(0x3505F1DCu, FalloutBuild.HiResPatch.Timestamp);
        Assert.Equal(VoiceType.Male, config.DialogueVoice);
    }

    [Fact]
    public void ProcessNames_TryHiResBeforeVanilla()
    {
        var config = new Fallout1Config();

        Assert.Equal("falloutwHR", config.ProcessNames[0]);
    }
}
