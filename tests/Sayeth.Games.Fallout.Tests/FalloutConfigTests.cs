using Sayeth.Core.TTS;
using Sayeth.Games.Fallout;

namespace Sayeth.Games.Fallout.Tests;

public class FalloutConfigTests
{
    [Fact]
    public void Defaults_TargetHiResPatchBuild()
    {
        var config = new FalloutConfig();

        Assert.Equal("Fallout", config.GameName);
        Assert.Contains("falloutwHR", config.ProcessNames);
        Assert.Contains("falloutw", config.ProcessNames);
        Assert.Equal([FalloutBuild.HiResPatch, FalloutBuild.Original, FalloutBuild.Fallout2], config.Builds);
        // Absolute 0x58DAF8 at image base 0x400000
        Assert.Equal(0x18DAF8, FalloutBuild.HiResPatch.ReplyBufferRva);
        Assert.Equal(0x3505F1DCu, FalloutBuild.HiResPatch.Timestamp);
        Assert.Equal(VoiceType.Male, config.DialogueVoice);
    }

    [Fact]
    public void ProcessNames_TryHiResBeforeVanilla()
    {
        var config = new FalloutConfig();

        Assert.Equal("falloutwHR", config.ProcessNames[0]);
    }
}
