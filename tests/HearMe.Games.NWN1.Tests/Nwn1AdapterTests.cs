using System.Text;
using HearMe.Core.GameAdapter;
using HearMe.Core.TextPipeline;
using HearMe.Core.TTS;
using HearMe.Games.NWN1;

namespace HearMe.Games.NWN1.Tests;

public class Nwn1AdapterTests
{
    /// <summary>
    /// Verifies that when a dialog line produces segments,
    /// those segments are also processed through the text pipeline.
    /// Regression test for bug #2: segments bypassed pipeline processing.
    /// </summary>
    [Fact]
    public void OnNewLogLine_SegmentsAreProcessedThroughPipeline()
    {
        var replacements = new Dictionary<string, string> { { @"\bAribeth\b", "Ah-ri-beth" } };
        var pipeline = new TextPipeline(
            new HtmlStripper(),
            new PhoneticReplacer(replacements),
            new WhitespaceNormalizer()
        );

        var voiceMap = new Dictionary<string, VoiceType> { ["Narrator"] = VoiceType.Male };
        var config = new Nwn1Config { LogDirectoryPath = Path.GetTempPath() };
        var adapter = new Nwn1Adapter(config, pipeline, voiceMap);

        ITextEvent? captured = null;
        var logFile = Path.Combine(Path.GetTempPath(), config.LogFileName);
        File.WriteAllText(logFile, "");

        try
        {
            adapter.Start(e => captured = e);
            File.AppendAllText(logFile,
                "Narrator: \"Hello\" Aribeth smiles \"goodbye\"\n");
            Thread.Sleep(1500);

            Assert.NotNull(captured);
            Assert.Contains("Ah-ri-beth", captured.Text);
            Assert.NotNull(captured.Segments);
            var narrationSegment = captured.Segments.First(s => s.VoiceType == VoiceType.Narrator);
            Assert.Contains("Ah-ri-beth", narrationSegment.Text);
        }
        finally
        {
            adapter.Stop();
            adapter.Dispose();
            try { File.Delete(logFile); } catch { }
        }
    }

    [Fact]
    public void OnNewLogLine_HtmlStrippedSegments_CollapsedWhenOnlyOneRemains()
    {
        var pipeline = new TextPipeline(new HtmlStripper(), new WhitespaceNormalizer());
        var config = new Nwn1Config { LogDirectoryPath = Path.GetTempPath() };
        var adapter = new Nwn1Adapter(config, pipeline);

        ITextEvent? captured = null;
        var logFile = Path.Combine(Path.GetTempPath(), config.LogFileName);
        File.WriteAllText(logFile, "");

        try
        {
            adapter.Start(e => captured = e);
            File.AppendAllText(logFile, "Guard: \"Hello adventurer\"\n");
            Thread.Sleep(1500);

            Assert.NotNull(captured);
            Assert.Null(captured.Segments);
        }
        finally
        {
            adapter.Stop();
            adapter.Dispose();
            try { File.Delete(logFile); } catch { }
        }
    }

    // --- #1: IsValidUtf8 / encoding detection ---

    [Fact]
    public void IsValidUtf8_PureAscii_ReturnsTrue()
    {
        var bytes = "Hello World"u8.ToArray();
        Assert.True(Nwn1Adapter.IsValidUtf8(bytes));
    }

    [Fact]
    public void IsValidUtf8_ValidUtf8Cyrillic_ReturnsTrue()
    {
        var bytes = Encoding.UTF8.GetBytes("Привет мир");
        Assert.True(Nwn1Adapter.IsValidUtf8(bytes));
    }

    [Fact]
    public void IsValidUtf8_Windows1251Cyrillic_ReturnsFalse()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding("windows-1251").GetBytes("Привет мир");
        Assert.False(Nwn1Adapter.IsValidUtf8(bytes));
    }

    [Fact]
    public void IsValidUtf8_EmptyInput_ReturnsTrue()
    {
        Assert.True(Nwn1Adapter.IsValidUtf8(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void IsValidUtf8_InvalidLeadByte_ReturnsFalse()
    {
        // 0xFF is never valid in UTF-8
        byte[] bytes = [0x48, 0x65, 0xFF, 0x6C];
        Assert.False(Nwn1Adapter.IsValidUtf8(bytes));
    }

    [Fact]
    public void IsValidUtf8_TruncatedMultibyte_ReturnsTrue()
    {
        // Incomplete multibyte at end is inconclusive — treated as valid
        var fullUtf8 = Encoding.UTF8.GetBytes("Я");  // 2 bytes: 0xD0 0xAF
        byte[] truncated = [fullUtf8[0]]; // only lead byte
        Assert.True(Nwn1Adapter.IsValidUtf8(truncated));
    }

    [Fact]
    public void IsValidUtf8_MixedAsciiAndUtf8_ReturnsTrue()
    {
        var bytes = Encoding.UTF8.GetBytes("Hello Привет World");
        Assert.True(Nwn1Adapter.IsValidUtf8(bytes));
    }

    [Fact]
    public void EncodingDetection_Utf8File_DetectsUtf8()
    {
        var logFile = Path.Combine(Path.GetTempPath(), $"gv_enc_test_{Guid.NewGuid()}.txt");
        try
        {
            File.WriteAllText(logFile, "Guard: Hello adventurer\n", Encoding.UTF8);

            var config = new Nwn1Config { LogDirectoryPath = Path.GetTempPath(), LogFileName = Path.GetFileName(logFile) };
            using var adapter = new Nwn1Adapter(config);

            ITextEvent? captured = null;
            adapter.Start(e => captured = e);
            // Reset the file and write new content to trigger watcher
            File.AppendAllText(logFile, "Nasher: Welcome to the city\n", Encoding.UTF8);
            Thread.Sleep(1500);

            Assert.NotNull(captured);
            Assert.Equal("Welcome to the city", captured.Text);

            // Dispose before deleting the temp file: a live poll timer hitting a
            // delete-pending file crashes the test host
            adapter.Dispose();
        }
        finally
        {
            try { File.Delete(logFile); } catch { }
        }
    }

    [Fact]
    public void EncodingDetection_Windows1251File_DetectsCyrillic()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var win1251 = Encoding.GetEncoding("windows-1251");
        var logFile = Path.Combine(Path.GetTempPath(), $"gv_enc_test_{Guid.NewGuid()}.txt");
        try
        {
            // Write initial content in Windows-1251 so auto-detect picks it up
            File.WriteAllBytes(logFile, win1251.GetBytes("Арибет: Добро пожаловать\n"));

            var config = new Nwn1Config { LogDirectoryPath = Path.GetTempPath(), LogFileName = Path.GetFileName(logFile) };
            using var adapter = new Nwn1Adapter(config);

            ITextEvent? captured = null;
            adapter.Start(e => captured = e);
            // Append more content in the same encoding
            File.AppendAllText(logFile, "Нашер: Город в опасности\n", win1251);
            Thread.Sleep(1500);

            Assert.NotNull(captured);
            Assert.Contains("Город в опасности", captured.Text);

            adapter.Dispose();
        }
        finally
        {
            try { File.Delete(logFile); } catch { }
        }
    }

    [Fact]
    public void EncodingDetection_ExplicitEncoding_Honored()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var win1251 = Encoding.GetEncoding("windows-1251");
        var logFile = Path.Combine(Path.GetTempPath(), $"gv_enc_test_{Guid.NewGuid()}.txt");
        try
        {
            File.WriteAllBytes(logFile, win1251.GetBytes("Арибет: Привет\n"));

            // Explicitly set encoding instead of auto
            var config = new Nwn1Config
            {
                LogDirectoryPath = Path.GetTempPath(),
                LogFileName = Path.GetFileName(logFile),
                LogEncoding = "windows-1251"
            };
            using var adapter = new Nwn1Adapter(config);

            ITextEvent? captured = null;
            adapter.Start(e => captured = e);
            File.AppendAllText(logFile, "Нашер: Тест\n", win1251);
            Thread.Sleep(1500);

            Assert.NotNull(captured);
            Assert.Contains("Тест", captured.Text);

            adapter.Dispose();
        }
        finally
        {
            try { File.Delete(logFile); } catch { }
        }
    }

    // --- #2: LoadVoiceMap ---

    [Fact]
    public void LoadVoiceMap_ParsesJsonCorrectly()
    {
        var jsonFile = Path.Combine(Path.GetTempPath(), $"gv_voicemap_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(jsonFile, """
            {
                "Aribeth": "Female",
                "Nasher": "Male",
                "Narrator": "Narrator"
            }
            """);

            var map = Nwn1Adapter.LoadVoiceMap(jsonFile);

            Assert.Equal(3, map.Count);
            Assert.Equal(VoiceType.Female, map["Aribeth"]);
            Assert.Equal(VoiceType.Male, map["Nasher"]);
            Assert.Equal(VoiceType.Narrator, map["Narrator"]);
        }
        finally
        {
            File.Delete(jsonFile);
        }
    }

    [Fact]
    public void LoadVoiceMap_CaseInsensitiveLookup()
    {
        var jsonFile = Path.Combine(Path.GetTempPath(), $"gv_voicemap_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(jsonFile, """{ "Aribeth": "Female" }""");
            var map = Nwn1Adapter.LoadVoiceMap(jsonFile);

            Assert.Equal(VoiceType.Female, map["aribeth"]);
            Assert.Equal(VoiceType.Female, map["ARIBETH"]);
        }
        finally
        {
            File.Delete(jsonFile);
        }
    }

    [Fact]
    public void LoadVoiceMap_SkipsInvalidVoiceTypes()
    {
        var jsonFile = Path.Combine(Path.GetTempPath(), $"gv_voicemap_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(jsonFile, """
            {
                "Aribeth": "Female",
                "Unknown": "InvalidType",
                "Nasher": "Male"
            }
            """);
            var map = Nwn1Adapter.LoadVoiceMap(jsonFile);

            // "InvalidType" should be skipped
            Assert.Equal(2, map.Count);
            Assert.False(map.ContainsKey("Unknown"));
        }
        finally
        {
            File.Delete(jsonFile);
        }
    }

    [Fact]
    public void LoadVoiceMap_EmptyJson_ReturnsEmptyMap()
    {
        var jsonFile = Path.Combine(Path.GetTempPath(), $"gv_voicemap_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(jsonFile, "{}");
            var map = Nwn1Adapter.LoadVoiceMap(jsonFile);
            Assert.Empty(map);
        }
        finally
        {
            File.Delete(jsonFile);
        }
    }

    [Fact]
    public void LoadVoiceMap_CyrillicNames()
    {
        var jsonFile = Path.Combine(Path.GetTempPath(), $"gv_voicemap_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(jsonFile, """
            {
                "Арибет": "Female",
                "Нашер": "Male"
            }
            """);
            var map = Nwn1Adapter.LoadVoiceMap(jsonFile);

            Assert.Equal(VoiceType.Female, map["Арибет"]);
            Assert.Equal(VoiceType.Male, map["Нашер"]);
        }
        finally
        {
            File.Delete(jsonFile);
        }
    }

    // --- #3: Nwn1Config ---

    [Fact]
    public void GetLogFilePath_UsesCustomDirectory()
    {
        var config = new Nwn1Config { LogDirectoryPath = @"C:\Custom\Path" };
        Assert.Equal(@"C:\Custom\Path\nwclientLog1.txt", config.GetLogFilePath());
    }

    [Fact]
    public void GetLogFilePath_UsesCustomFileName()
    {
        var config = new Nwn1Config
        {
            LogDirectoryPath = @"C:\Logs",
            LogFileName = "custom.log"
        };
        Assert.Equal(@"C:\Logs\custom.log", config.GetLogFilePath());
    }

    [Fact]
    public void GetLogFilePath_FallsBackToDefault()
    {
        var config = new Nwn1Config();
        var path = config.GetLogFilePath();

        Assert.EndsWith("nwclientLog1.txt", path);
        Assert.Contains("Neverwinter Nights", path);
        Assert.Contains("logs", path);
    }

    [Fact]
    public void GetDefaultLogDirectory_ContainsExpectedPath()
    {
        var dir = Nwn1Config.GetDefaultLogDirectory();

        Assert.Contains("Neverwinter Nights", dir);
        Assert.EndsWith("logs", dir);
    }

    [Fact]
    public void Nwn1Config_DefaultValues()
    {
        var config = new Nwn1Config();

        Assert.Equal("en", config.Language);
        Assert.Null(config.LogDirectoryPath);
        Assert.Equal("nwclientLog1.txt", config.LogFileName);
        Assert.Equal("auto", config.LogEncoding);
        Assert.False(config.ReadPlayerChoices);
        Assert.False(config.ReadSystemMessages);
        Assert.Contains("[Server]", config.IgnoredPrefixes);
        Assert.Contains("[Error]", config.IgnoredPrefixes);
    }
}
