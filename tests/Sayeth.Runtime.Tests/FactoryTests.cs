using Sayeth.Games.BGEE;
using Sayeth.Games.Fallout;
using Sayeth.Games.Morrowind;
using Sayeth.Games.NWN1;
using Sayeth.Games.Shadowrun;
using Sayeth.Runtime;
using Sayeth.TTS.Kokoro;

namespace Sayeth.Runtime.Tests;

public class TtsEngineFactoryTests
{
    [Theory]
    [InlineData("SAPI")]
    [InlineData("Piper")]
    [InlineData("Kokoro")]
    [InlineData("Supertonic")]
    [InlineData("Qwen3")]
    public void EngineNames_ContainsAllKnownEngines(string name)
    {
        Assert.Contains(name, TtsEngineFactory.EngineNames);
    }

    [Fact]
    public void PickDefaultVoices_Sapi_PrefersDavidAndZira()
    {
        string[] voices = ["Microsoft Zira Desktop", "Microsoft David Desktop", "Microsoft Mark"];

        var (male, female) = TtsEngineFactory.PickDefaultVoices("SAPI", voices);

        Assert.Equal("Microsoft David Desktop", male);
        Assert.Equal("Microsoft Zira Desktop", female);
    }

    [Fact]
    public void PickDefaultVoices_Sapi_FallsBackToMarkThenFirst()
    {
        var (male, _) = TtsEngineFactory.PickDefaultVoices("SAPI", ["Voice A", "Microsoft Mark"]);
        Assert.Equal("Microsoft Mark", male);

        var (fallback, _) = TtsEngineFactory.PickDefaultVoices("SAPI", ["Voice A", "Voice B"]);
        Assert.Equal("Voice A", fallback);
    }

    [Fact]
    public void PickDefaultVoices_Kokoro_UsesNamingConvention()
    {
        string[] voices = ["bf_emma", "af_heart", "am_adam"];

        var (male, female) = TtsEngineFactory.PickDefaultVoices("Kokoro", voices);

        Assert.Equal("am_adam", male);
        Assert.Equal("af_heart", female);
    }

    [Fact]
    public void PickDefaultVoices_Supertonic_UsesNamingConvention()
    {
        string[] voices = ["F1", "M1", "F2"];

        var (male, female) = TtsEngineFactory.PickDefaultVoices("Supertonic", voices);

        Assert.Equal("M1", male);
        Assert.Equal("F1", female);
    }

    [Fact]
    public void PickDefaultVoices_Qwen3_UsesSpeakerGenders()
    {
        var (male, female) = TtsEngineFactory.PickDefaultVoices("Qwen3", TtsEngineFactory.GetVoices("Qwen3"));

        Assert.Equal("Ryan", male);
        Assert.Equal("Serena", female);
    }

    [Fact]
    public void PickDefaultVoices_Piper_UsesFirstModelForBoth()
    {
        var (male, female) = TtsEngineFactory.PickDefaultVoices("Piper", ["en_US-lessac-medium", "en_GB-alba-medium"]);

        Assert.Equal("en_US-lessac-medium", male);
        Assert.Equal("en_US-lessac-medium", female);
    }

    [Fact]
    public void PickDefaultVoices_EmptyList_ReturnsEmptyNames()
    {
        var (male, female) = TtsEngineFactory.PickDefaultVoices("SAPI", []);

        Assert.Equal("", male);
        Assert.Equal("", female);
    }

    [Fact]
    public async Task CreateAsync_Piper_NotInstalled_Throws()
    {
        var emptyDir = Path.Combine(Path.GetTempPath(), "sayeth-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                TtsEngineFactory.CreateAsync(new EngineSettings
                {
                    EngineName = "Piper",
                    BaseDir = emptyDir
                }));
        }
        finally
        {
            if (Directory.Exists(emptyDir)) Directory.Delete(emptyDir, recursive: true);
        }
    }
}

public class GameAdapterFactoryTests
{
    [Fact]
    public void DisplayName_IsTheFullTitle_AndUnknownKeysShowAsTheyAre()
    {
        Assert.Equal("Baldur's Gate II: Enhanced Edition", GameAdapterFactory.DisplayName("BG2:EE"));
        Assert.Equal("Unknown", GameAdapterFactory.DisplayName("Unknown"));
    }

    private static readonly string EmptyDictDir =
        Path.Combine(Path.GetTempPath(), "sayeth-no-dictionaries");

    private static GameSettings Settings(string gameKey) => new()
    {
        GameKey = gameKey,
        DictionariesDir = EmptyDictDir
    };

    [Fact]
    public void Create_Nwn1_ReturnsNwn1Adapter()
    {
        using var adapter = (IDisposable)GameAdapterFactory.Create(Settings("NWN1"));
        Assert.IsType<Nwn1Adapter>(adapter);
    }

    [Fact]
    public void Create_EnhancedEditions_ShareAdapterButDifferInName()
    {
        using var bg1 = (BgeeAdapter)GameAdapterFactory.Create(Settings("BG:EE"));
        using var bg2 = (BgeeAdapter)GameAdapterFactory.Create(Settings("BG2:EE"));
        using var iwd = (BgeeAdapter)GameAdapterFactory.Create(Settings("IWD:EE"));
        using var pst = (BgeeAdapter)GameAdapterFactory.Create(Settings("PST:EE"));

        Assert.Equal("Baldur's Gate: Enhanced Edition", bg1.GameName);
        Assert.Equal("Baldur's Gate II: Enhanced Edition", bg2.GameName);
        Assert.Equal("Icewind Dale: Enhanced Edition", iwd.GameName);
        Assert.Equal("Planescape: Torment: Enhanced Edition", pst.GameName);
    }

    [Fact]
    public void Create_Morrowind_ReturnsMorrowindAdapter()
    {
        using var adapter = (IDisposable)GameAdapterFactory.Create(Settings("Morrowind"));
        Assert.IsType<MorrowindAdapter>(adapter);
    }

    [Fact]
    public void Create_BothFallouts_ShareAdapterButDifferInName()
    {
        using var first = (FalloutAdapter)GameAdapterFactory.Create(Settings("Fallout1"));
        using var second = (FalloutAdapter)GameAdapterFactory.Create(Settings("Fallout2"));

        Assert.Equal("Fallout", first.GameName);
        Assert.Equal("Fallout 2", second.GameName);
    }

    [Fact]
    public void Create_Dragonfall_ReturnsShadowrunAdapter()
    {
        using var adapter = (ShadowrunAdapter)GameAdapterFactory.Create(Settings("Dragonfall"));
        Assert.Equal("Shadowrun: Dragonfall - Director's Cut", adapter.GameName);
    }
}

public class KokoroModelManagerTests
{
    [Fact]
    public void FindModel_AcceptsOnlyACompleteFile_IncludingLegacyLocations()
    {
        var root = Directory.CreateTempSubdirectory("sayeth_kokoro_").FullName;
        try
        {
            var legacy = Directory.CreateDirectory(Path.Combine(root, "legacy")).FullName;
            var manager = new KokoroModelManager(root, [legacy]);
            Assert.Null(manager.FindModel());

            var file = Path.Combine(legacy, "kokoro.onnx");
            File.WriteAllText(file, "truncated");
            Assert.Null(manager.FindModel());

            using (var stream = File.OpenWrite(file)) stream.SetLength(KokoroModelManager.ModelBytes);
            Assert.Equal(file, manager.FindModel());
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}

public class PiperCatalogTests
{
    [Fact]
    public void RequiredModelKeys_CoversEveryRole_AndIgnoresOtherEnginesVoices()
    {
        var keys = PiperCatalog.RequiredModelKeys(
            ["m1", "m2", "m1", "hero", "Microsoft David", null], ["m1", "m2", "hero", "unused"], "fallback");

        Assert.Equal(["hero", "m1", "m2"], keys.Order());
    }

    [Fact]
    public void RequiredModelKeys_NothingInstalled_UsesFallback() =>
        Assert.Equal(["fallback"], PiperCatalog.RequiredModelKeys(["m1", ""], [], "fallback"));

    [Fact]
    public void ToModelKey_StripsInstalledMarker()
    {
        Assert.Equal("en_US-lessac-medium", PiperCatalog.ToModelKey("✓ en_US-lessac-medium"));
        Assert.Equal("en_US-lessac-medium", PiperCatalog.ToModelKey("en_US-lessac-medium"));
    }
}
