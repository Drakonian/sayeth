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

    [Fact]
    public void ConfigManager_RoundTrip_Language()
    {
        var config = new GameVoiceConfig { Language = "ru" };
        var path = Path.Combine(Path.GetTempPath(), $"gamevoice_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(config, path);
            var loaded = ConfigManager.Load(path);
            Assert.Equal("ru", loaded.Language);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_DefaultLanguage_IsEnglish()
    {
        var config = new GameVoiceConfig();
        Assert.Equal("en", config.Language);
    }

    [Fact]
    public void ConfigManager_RoundTrip_AdapterSettings()
    {
        var config = new GameVoiceConfig();
        config.AdapterSettings["piperModel"] = "en_US-lessac-medium";
        config.AdapterSettings["customKey"] = "customValue";

        var path = Path.Combine(Path.GetTempPath(), $"gamevoice_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(config, path);
            var loaded = ConfigManager.Load(path);
            Assert.Equal(2, loaded.AdapterSettings.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_RoundTrip_MultipleVoiceProfiles()
    {
        var config = new GameVoiceConfig
        {
            VoiceProfiles = new Dictionary<VoiceType, VoiceProfile>
            {
                [VoiceType.Male] = new VoiceProfile { VoiceName = "David", Rate = 2, Volume = 80 },
                [VoiceType.Female] = new VoiceProfile { VoiceName = "Zira", Rate = -1, Volume = 90 },
                [VoiceType.Narrator] = new VoiceProfile { VoiceName = "Mark", Rate = 0, Volume = 100 }
            }
        };

        var path = Path.Combine(Path.GetTempPath(), $"gamevoice_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(config, path);
            var loaded = ConfigManager.Load(path);

            Assert.Equal(3, loaded.VoiceProfiles.Count);
            Assert.Equal("David", loaded.VoiceProfiles[VoiceType.Male].VoiceName);
            Assert.Equal("Zira", loaded.VoiceProfiles[VoiceType.Female].VoiceName);
            Assert.Equal(-1, loaded.VoiceProfiles[VoiceType.Female].Rate);
            Assert.Equal(90, loaded.VoiceProfiles[VoiceType.Female].Volume);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_Save_CreatesDirectory()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"gamevoice_test_{Guid.NewGuid()}", "subdir");
        var path = Path.Combine(dir, "config.json");
        try
        {
            ConfigManager.Save(new GameVoiceConfig(), path);
            Assert.True(File.Exists(path));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(dir)!, true); } catch { }
        }
    }

    [Fact]
    public void ConfigManager_RoundTrip_PiperEngine()
    {
        var config = new GameVoiceConfig { TtsEngine = "Piper" };
        var path = Path.Combine(Path.GetTempPath(), $"gamevoice_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(config, path);
            var loaded = ConfigManager.Load(path);
            Assert.Equal("Piper", loaded.TtsEngine);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
