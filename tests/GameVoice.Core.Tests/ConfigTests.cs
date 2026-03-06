using GameVoice.Core.Config;
using GameVoice.Core.TTS;

namespace GameVoice.Core.Tests;

public class ConfigTests
{
    [Fact]
    public void ConfigManager_RoundTrip()
    {
        var config = new GameVoiceConfig
        {
            TtsEngine = "SAPI",
            DefaultSpeakMode = SpeakMode.Queue,
            VoiceProfiles = new Dictionary<VoiceType, VoiceProfile>
            {
                [VoiceType.Narrator] = new VoiceProfile
                {
                    VoiceName = "Microsoft David",
                    Rate = 2,
                    Volume = 80
                }
            },
            PhoneticReplacements = new Dictionary<string, string>
            {
                { @"\bNasher\b", "Nash-er" }
            }
        };

        var path = Path.Combine(Path.GetTempPath(), $"gamevoice_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(config, path);
            var loaded = ConfigManager.Load(path);

            Assert.Equal("SAPI", loaded.TtsEngine);
            Assert.Equal(SpeakMode.Queue, loaded.DefaultSpeakMode);
            Assert.Single(loaded.VoiceProfiles);
            Assert.Equal("Microsoft David", loaded.VoiceProfiles[VoiceType.Narrator].VoiceName);
            Assert.Equal(2, loaded.VoiceProfiles[VoiceType.Narrator].Rate);
            Assert.Single(loaded.PhoneticReplacements);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_LoadMissing_ReturnsDefault()
    {
        var config = ConfigManager.Load("nonexistent_file.json");
        Assert.Equal("SAPI", config.TtsEngine);
        Assert.Equal(SpeakMode.Interrupt, config.DefaultSpeakMode);
    }
}
