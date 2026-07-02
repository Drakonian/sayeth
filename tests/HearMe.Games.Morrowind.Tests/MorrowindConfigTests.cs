using HearMe.Core.TTS;
using HearMe.Games.Morrowind;

namespace HearMe.Games.Morrowind.Tests;

public class MorrowindConfigTests
{
    [Fact]
    public void DefaultValues()
    {
        var config = new MorrowindConfig();
        Assert.Equal("The Elder Scrolls III: Morrowind", config.GameName);
        Assert.Equal(VoiceType.Male, config.DialogueVoice);
    }
}
