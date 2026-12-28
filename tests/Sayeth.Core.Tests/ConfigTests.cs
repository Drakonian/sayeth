using Sayeth.Core.Config;
using Sayeth.Core.TTS;

namespace Sayeth.Core.Tests;

public class ConfigTests
{
    [Fact]
    public void ConfigManager_RoundTrip()
    {
        var config = new SayethConfig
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

        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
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
        var config = new SayethConfig { Language = "ru" };
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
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
    public void ConfigManager_RoundTrip_SkipKey()
    {
        var key = new KeyCombo(0xE04F, KeyModifiers.Ctrl | KeyModifiers.Shift);
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(new SayethConfig { SkipKey = key }, path);
            Assert.Equal(key, ConfigManager.Load(path).SkipKey);

            File.WriteAllText(path, "{}");
            Assert.Equal(KeyCombo.ScrollLock, ConfigManager.Load(path).SkipKey);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_DefaultLanguage_IsEnglish()
    {
        var config = new SayethConfig();
        Assert.Equal("en", config.Language);
    }

    [Fact]
    public void ConfigManager_RoundTrip_AdapterSettings()
    {
        var config = new SayethConfig();
        config.AdapterSettings["piperModel"] = "en_US-lessac-medium";
        config.AdapterSettings["customKey"] = "customValue";

        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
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
        var config = new SayethConfig
        {
            VoiceProfiles = new Dictionary<VoiceType, VoiceProfile>
            {
                [VoiceType.Male] = new VoiceProfile { VoiceName = "David", Rate = 2, Volume = 80 },
                [VoiceType.Female] = new VoiceProfile { VoiceName = "Zira", Rate = -1, Volume = 90 },
                [VoiceType.Narrator] = new VoiceProfile { VoiceName = "Mark", Rate = 0, Volume = 100 }
            }
        };

        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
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
        var dir = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}", "subdir");
        var path = Path.Combine(dir, "config.json");
        try
        {
            ConfigManager.Save(new SayethConfig(), path);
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
        var config = new SayethConfig { TtsEngine = "Piper" };
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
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

    [Fact]
    public void ConfigManager_RoundTrip_AdapterSettings_ValuesPreserved()
    {
        var config = new SayethConfig();
        config.AdapterSettings["piperModel"] = "en_US-lessac-medium";
        config.AdapterSettings["customKey"] = "customValue";

        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(config, path);
            var loaded = ConfigManager.Load(path);

            Assert.Equal("en_US-lessac-medium", loaded.AdapterSettings["piperModel"]);
            Assert.Equal("customValue", loaded.AdapterSettings["customKey"]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_Load_LegacyBoolInAdapterSettings()
    {
        // Simulates an old config.json that had object? values (bool, not string)
        var json = """
        {
            "ttsEngine": "Piper",
            "adapterSettings": {
                "piperModel": "en_US-lessac-medium",
                "legacyBool": false,
                "someNumber": 42
            }
        }
        """;
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, json);
            var loaded = ConfigManager.Load(path);

            Assert.Equal("en_US-lessac-medium", loaded.AdapterSettings["piperModel"]);
            Assert.Equal("False", loaded.AdapterSettings["legacyBool"]);
            Assert.Equal("42", loaded.AdapterSettings["someNumber"]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_RoundTrip_VoiceProfile_AllFields()
    {
        var config = new SayethConfig
        {
            VoiceProfiles = new Dictionary<VoiceType, VoiceProfile>
            {
                [VoiceType.Male] = new VoiceProfile { VoiceName = "David", Rate = 3, Volume = 80 }
            }
        };

        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(config, path);
            var loaded = ConfigManager.Load(path);

            var profile = loaded.VoiceProfiles[VoiceType.Male];
            Assert.Equal("David", profile.VoiceName);
            Assert.Equal(3, profile.Rate);
            Assert.Equal(80, profile.Volume);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_Load_LegacyPitchField_Ignored()
    {
        // Old configs contain a "pitch" field that no longer exists on VoiceProfile
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, """
            { "voiceProfiles": { "Male": { "voiceName": "David", "rate": 3, "volume": 80, "pitch": 5 } } }
            """);
            var loaded = ConfigManager.Load(path);

            var profile = loaded.VoiceProfiles[VoiceType.Male];
            Assert.Equal("David", profile.VoiceName);
            Assert.Equal(3, profile.Rate);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_RoundTrip_PreservesDictionaryKeyCasing()
    {
        // Dictionary keys are data — the camelCase naming policy must not rewrite them
        var config = new SayethConfig
        {
            AdapterSettings = new Dictionary<string, string> { ["MyCustomKey"] = "value" },
            PhoneticReplacements = new Dictionary<string, string> { [@"\bAribeth\b"] = "Ah-ri-beth" }
        };

        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            ConfigManager.Save(config, path);
            var loaded = ConfigManager.Load(path);

            Assert.True(loaded.AdapterSettings.ContainsKey("MyCustomKey"));
            Assert.True(loaded.PhoneticReplacements.ContainsKey(@"\bAribeth\b"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // --- #5: Corrupt / invalid JSON config ---

    [Fact]
    public void ConfigManager_Load_CorruptJson_ReturnsDefaultAndBacksUp()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, "this is not json {{{");

            // A corrupt config must not throw — the app would fail to launch
            var config = ConfigManager.Load(path);
            Assert.Equal("SAPI", config.TtsEngine);

            // The bad file is preserved for inspection
            Assert.True(File.Exists(path + ".corrupt.bak"));
        }
        finally
        {
            File.Delete(path);
            try { File.Delete(path + ".corrupt.bak"); } catch { }
        }
    }

    [Fact]
    public void ConfigManager_Load_EmptyFile_ReturnsDefault()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, "");
            var config = ConfigManager.Load(path);
            Assert.Equal("SAPI", config.TtsEngine);
        }
        finally
        {
            File.Delete(path);
            try { File.Delete(path + ".corrupt.bak"); } catch { }
        }
    }

    [Fact]
    public void ConfigManager_Load_NullJson_ReturnsDefault()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, "null");
            var config = ConfigManager.Load(path);
            // "null" deserializes to null, fallback returns new SayethConfig
            Assert.NotNull(config);
            Assert.Equal("SAPI", config.TtsEngine);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_Load_PartialJson_LoadsAvailableFields()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, """{ "ttsEngine": "Piper" }""");
            var config = ConfigManager.Load(path);

            Assert.Equal("Piper", config.TtsEngine);
            // Other fields should have defaults
            Assert.Equal("en", config.Language);
            Assert.Equal(SpeakMode.Interrupt, config.DefaultSpeakMode);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigManager_Load_UnknownFields_Ignored()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, """
            {
                "ttsEngine": "SAPI",
                "unknownField": "should be ignored",
                "anotherUnknown": 42
            }
            """);
            var config = ConfigManager.Load(path);
            Assert.Equal("SAPI", config.TtsEngine);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
