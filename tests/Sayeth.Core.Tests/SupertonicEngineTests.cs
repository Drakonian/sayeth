using Sayeth.Core.TTS;
using Sayeth.TTS.Supertonic;

namespace Sayeth.Core.Tests;

public class SupertonicEngineTests : IDisposable
{
    private readonly string _tempDir;

    public SupertonicEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"sayeth_supertonic_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(_tempDir);
    }

    private SupertonicEngine CreateEngine() => new(new SupertonicModelManager(_tempDir));

    [Fact]
    public void GetVoices_WithNothingInstalled_ReturnsDefaultPresets()
    {
        using var engine = CreateEngine();

        var voices = engine.GetVoices();

        Assert.Equal(10, voices.Length);
        Assert.Contains("M1", voices);
        Assert.Contains("F1", voices);
    }

    [Fact]
    public void GetVoices_WithInstalledStyles_ReturnsOnlyInstalled()
    {
        var stylesDir = Path.Combine(_tempDir, "supertonic", "voice_styles");
        Directory.CreateDirectory(stylesDir);
        File.WriteAllText(Path.Combine(stylesDir, "M1.json"), "{}");
        File.WriteAllText(Path.Combine(stylesDir, "F3.json"), "{}");

        using var engine = CreateEngine();

        Assert.Equal(new[] { "F3", "M1" }, engine.GetVoices());
    }

    [Fact]
    public void Speak_WithoutModelLoaded_FiresOnError()
    {
        using var engine = CreateEngine();
        Exception? captured = null;
        engine.OnError = ex => captured = ex;

        engine.Speak("Hello", new VoiceProfile { VoiceName = "M1" });

        Assert.IsType<InvalidOperationException>(captured);
    }

    [Fact]
    public void Speak_WithoutModelAndWithoutOnError_DoesNotThrow()
    {
        using var engine = CreateEngine();

        var ex = Record.Exception(() => engine.Speak("Hello", new VoiceProfile { VoiceName = "M1" }));

        Assert.Null(ex);
    }

    [Fact]
    public void Stop_WithoutSpeak_DoesNotThrow()
    {
        using var engine = CreateEngine();

        var ex = Record.Exception(() =>
        {
            engine.Stop();
            engine.Stop();
        });

        Assert.Null(ex);
    }

    [Fact]
    public void IsSpeaking_Initially_IsFalse()
    {
        using var engine = CreateEngine();

        Assert.False(engine.IsSpeaking);
    }

    [Fact]
    public void ModelManager_FreshDirectory_IsNotInstalled()
    {
        var mgr = new SupertonicModelManager(_tempDir);

        Assert.False(mgr.IsInstalled());
        Assert.Empty(mgr.GetInstalledVoiceStyles());
    }

    [Fact]
    public void ModelManager_GetVoiceStylePath_MissingVoice_Throws()
    {
        var mgr = new SupertonicModelManager(_tempDir);

        Assert.Throws<FileNotFoundException>(() => mgr.GetVoiceStylePath("M1"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }
}

public class SupertonicLanguagesTests
{
    [Theory]
    [InlineData("en", "en")]
    [InlineData("uk", "uk")]
    [InlineData("ru", "ru")]
    [InlineData("pl", "pl")]
    [InlineData("EN", "en")]
    public void Map_SupportedLanguage_PassesThrough(string input, string expected)
    {
        Assert.Equal(expected, SupertonicLanguages.Map(input));
    }

    [Theory]
    [InlineData("zh")]   // Chinese is not in Supertonic 3's language list
    [InlineData("no")]   // Norwegian is not either
    [InlineData("xx")]
    [InlineData("")]
    [InlineData(null)]
    public void Map_UnsupportedLanguage_FallsBackToLanguageAgnostic(string? input)
    {
        Assert.Equal("na", SupertonicLanguages.Map(input));
    }
}

public class SupertonicTextProcessorTests
{
    [Fact]
    public void Preprocess_WrapsTextInLanguageTags()
    {
        var result = SupertonicTextProcessor.Preprocess("Hello there.", "en");

        Assert.StartsWith("<en>", result);
        Assert.EndsWith("</en>", result);
    }

    [Fact]
    public void Preprocess_AppendsPeriodWhenNoTrailingPunctuation()
    {
        var result = SupertonicTextProcessor.Preprocess("Hello there", "en");

        Assert.Contains("Hello there.", result);
    }

    [Fact]
    public void Preprocess_KeepsExistingTrailingPunctuation()
    {
        var result = SupertonicTextProcessor.Preprocess("Hello there!", "en");

        Assert.Contains("Hello there!", result);
        Assert.DoesNotContain("Hello there!.", result);
    }

    [Fact]
    public void Preprocess_NormalizesDashesAndCollapsesWhitespace()
    {
        var result = SupertonicTextProcessor.Preprocess("Wait — what   is this", "en");

        Assert.Contains("Wait - what is this.", result);
    }

    [Fact]
    public void Preprocess_RemovesEmojis()
    {
        var result = SupertonicTextProcessor.Preprocess("Hello 😀 world", "en");

        Assert.DoesNotContain("😀", result);
        Assert.Contains("Hello", result);
        Assert.Contains("world", result);
    }

    [Fact]
    public void Preprocess_CyrillicTextSurvives()
    {
        var result = SupertonicTextProcessor.Preprocess("Вітаю, шукачу пригод!", "uk");

        Assert.Contains("Вітаю, шукачу пригод!", result);
        Assert.StartsWith("<uk>", result);
    }

    [Fact]
    public void Preprocess_InvalidLanguage_Throws()
    {
        Assert.Throws<ArgumentException>(() => SupertonicTextProcessor.Preprocess("Hello", "xx"));
    }

    [Fact]
    public void ChunkText_ShortText_SingleChunk()
    {
        var chunks = SupertonicTextProcessor.ChunkText("Hello there.");

        Assert.Single(chunks);
        Assert.Equal("Hello there.", chunks[0]);
    }

    [Fact]
    public void ChunkText_LongText_SplitsAtSentenceBoundaries()
    {
        var sentence = "This is a fairly long sentence that talks about nothing in particular at all.";
        var text = string.Join(" ", Enumerable.Repeat(sentence, 10));

        var chunks = SupertonicTextProcessor.ChunkText(text, maxLen: 300);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Length <= 300));
        Assert.All(chunks, c => Assert.EndsWith(".", c));
    }

    [Fact]
    public void ChunkText_EmptyText_ReturnsOriginal()
    {
        var chunks = SupertonicTextProcessor.ChunkText("");

        Assert.Single(chunks);
    }
}
