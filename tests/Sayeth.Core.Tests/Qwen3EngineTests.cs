using Sayeth.Core.TTS;
using Sayeth.TTS.Audio;
using Sayeth.TTS.Qwen3;

namespace Sayeth.Core.Tests;

public class Qwen3EngineTests : IDisposable
{
    private readonly string _tempDir;

    public Qwen3EngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"sayeth_qwen3_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(_tempDir);
    }

    private Qwen3Engine CreateEngine() => new(new Qwen3ModelManager(_tempDir), Qwen3Model.Small);

    [Fact]
    public void GetVoices_ReturnsAllPresetSpeakers()
    {
        using var engine = CreateEngine();

        var voices = engine.GetVoices();

        Assert.Equal(9, voices.Length);
        Assert.Contains("Ryan", voices);
        Assert.Contains("Serena", voices);
    }

    [Fact]
    public void Speak_WithoutModelLoaded_FiresOnError()
    {
        using var engine = CreateEngine();
        Exception? captured = null;
        engine.OnError = ex => captured = ex;

        engine.Speak("Hello", new VoiceProfile { VoiceName = "Ryan" });

        Assert.IsType<InvalidOperationException>(captured);
    }

    [Fact]
    public void Speak_WithoutModelAndWithoutOnError_DoesNotThrow()
    {
        using var engine = CreateEngine();

        var ex = Record.Exception(() => engine.Speak("Hello", new VoiceProfile { VoiceName = "Ryan" }));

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
    public void FreshEngine_IsNotAvailableAndNotSpeaking()
    {
        using var engine = CreateEngine();

        Assert.False(engine.IsAvailable);
        Assert.False(engine.IsSpeaking);
        Assert.Null(engine.DeviceDescription);
    }

    [Fact]
    public void ModelManager_FreshDirectory_IsNotDownloaded()
    {
        var mgr = new Qwen3ModelManager(_tempDir);

        Assert.False(mgr.IsDownloaded(Qwen3Model.Small));
        Assert.False(mgr.IsDownloaded(Qwen3Model.Large));
    }

    [Fact]
    public void ModelManager_TruncatedFile_IsNotDownloaded()
    {
        var mgr = new Qwen3ModelManager(_tempDir);
        Directory.CreateDirectory(mgr.ModelsDir);
        File.WriteAllBytes(mgr.GetPath(Qwen3Model.Small.Talker), [1, 2, 3]);
        File.WriteAllBytes(mgr.GetPath(Qwen3Model.Codec), [1, 2, 3]);

        Assert.False(mgr.IsDownloaded(Qwen3Model.Small));
    }

    [Fact]
    public void ModelManager_RemainingBytes_CountsPartialDownloadsAsFetched()
    {
        var mgr = new Qwen3ModelManager(_tempDir);
        Directory.CreateDirectory(mgr.ModelsDir);
        File.WriteAllBytes(mgr.GetPath(Qwen3Model.Codec) + ".part", new byte[1000]);

        Assert.Equal(Qwen3Model.Small.DownloadBytes - 1000, mgr.RemainingDownloadBytes(Qwen3Model.Small));
    }

    [Fact]
    public void FreshEngine_HasNoDeviceSummary()
    {
        using var engine = CreateEngine();

        Assert.Null(engine.DeviceSummary);
    }

    [Theory]
    [InlineData("ggml_vulkan: Device memory allocation of size 896 failed")]
    [InlineData("Qwen3-TTS ran out of memory: ")]
    [InlineData("[WeightCtx] failed to alloc backend buffer")]
    public void ExplainGpuFailure_RecognizesOutOfVideoMemory(string error)
    {
        var reason = Qwen3Engine.ExplainGpuFailure("GTX 1050 (Vulkan0)", error, Qwen3Model.Small);

        Assert.Equal("GTX 1050 (Vulkan0) doesn't have enough free video memory", reason);
    }

    [Fact]
    public void ExplainGpuFailure_OutOfMemoryOnLargeModel_SuggestsTheSmallOne()
    {
        var reason = Qwen3Engine.ExplainGpuFailure("GTX 1050 (Vulkan0)", "allocation failed", Qwen3Model.Large);

        Assert.Contains("0.6B", reason);
    }

    [Fact]
    public void ExplainGpuFailure_OtherErrors_StayGeneric()
    {
        var reason = Qwen3Engine.ExplainGpuFailure("Arc A380 (Vulkan0)", "vk::DeviceLostError", Qwen3Model.Large);

        Assert.Equal("Arc A380 (Vulkan0) reported an error", reason);
    }

    [Theory]
    [InlineData(24000 * 4, 5.0, true)]    // 4s of audio in 5s
    [InlineData(24000 * 4, 2.0, false)]   // twice real time
    [InlineData(24000 * 1, 3.0, false)]   // too short to judge sustained speed
    public void IsSlowerThanRealTime_JudgesSustainedSpeed(long samples, double seconds, bool expected)
    {
        Assert.Equal(expected, Qwen3Engine.IsSlowerThanRealTime(samples, TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void Qwen3Exception_CarriesTheFailingDevice()
    {
        var ex = new Qwen3Exception("failed", "Vulkan0");

        Assert.Equal("Vulkan0", ex.Device);
    }

    [Fact]
    public void ModelManager_ModelsLiveUnderTheBaseDir()
    {
        var mgr = new Qwen3ModelManager(_tempDir);

        Assert.StartsWith(Path.Combine(_tempDir, "qwen3"), mgr.GetPath(Qwen3Model.Small.Talker));
        Assert.EndsWith(Qwen3Model.Small.Talker.Name, mgr.GetPath(Qwen3Model.Small.Talker));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }
}

public class Qwen3VoicesTests
{
    [Theory]
    [InlineData("Ryan", "ryan")]
    [InlineData("uncle_fu", "uncle_fu")]
    [InlineData("  Serena ", "serena")]
    [InlineData("M1", "ryan")]     // a Supertonic voice left in the config
    [InlineData("", "ryan")]
    [InlineData(null, "ryan")]
    public void ToSpeakerId_MapsKnownNamesAndFallsBackForOthers(string? voice, string expected)
    {
        Assert.Equal(expected, Qwen3Voices.ToSpeakerId(voice));
    }

    [Fact]
    public void Genders_PartitionAllVoices()
    {
        Assert.All(Qwen3Voices.All, v => Assert.True(Qwen3Voices.IsMale(v) ^ Qwen3Voices.IsFemale(v)));
        Assert.Equal(Qwen3Voices.All.Length, Qwen3Voices.Male.Length + Qwen3Voices.Female.Length);
    }

    [Theory]
    [InlineData("en", "english")]
    [InlineData("ZH", "chinese")]
    [InlineData("ru", "russian")]
    [InlineData("it", "italian")]
    [InlineData("uk", "auto")]   // not a Qwen3-TTS language
    [InlineData("pl", "auto")]
    [InlineData(null, "auto")]
    public void MapLanguage_MapsSupportedCodesAndAutoDetectsOthers(string? code, string expected)
    {
        Assert.Equal(expected, Qwen3Voices.MapLanguage(code));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, null)]
    [InlineData(-1, null)]
    [InlineData(3, "Speak quickly.")]
    [InlineData(10, "Speak very quickly.")]
    [InlineData(-3, "Speak slowly.")]
    [InlineData(-10, "Speak very slowly.")]
    public void RateInstruction_OnlyForNoticeableSliderOffsets(int rate, string? expected)
    {
        Assert.Equal(expected, Qwen3Voices.RateInstruction(rate));
    }

    [Fact]
    public void ModelFromKey_UnknownKeyFallsBackToSmall()
    {
        Assert.Same(Qwen3Model.Large, Qwen3Model.FromKey("1.7b"));
        Assert.Same(Qwen3Model.Small, Qwen3Model.FromKey("7B"));
        Assert.Same(Qwen3Model.Small, Qwen3Model.FromKey(null));
    }

    [Fact]
    public void Models_ShareTheCodecAndOnlyLargeAcceptsInstructions()
    {
        Assert.Contains(Qwen3Model.Codec, Qwen3Model.Small.Files);
        Assert.Contains(Qwen3Model.Codec, Qwen3Model.Large.Files);
        Assert.False(Qwen3Model.Small.SupportsInstruct);
        Assert.True(Qwen3Model.Large.SupportsInstruct);
    }

    [Theory]
    [InlineData("", 96)]
    [InlineData("Hello there.", 144)]
    public void MaxFrames_ScalesWithTextLength(string text, int expected)
    {
        Assert.Equal(expected, Qwen3Synthesizer.MaxFrames(text));
    }

    [Fact]
    public void MaxFrames_IsCappedAtTheLibraryDefault()
    {
        Assert.Equal(2048, Qwen3Synthesizer.MaxFrames(new string('a', 10_000)));
    }
}

/// <summary>
/// The P/Invoke structs must match qwen.h byte for byte. Expected values are
/// sizeof/offsetof as printed by MSVC x64 for qwentts.cpp at the pinned
/// commit (QT_ABI_VERSION 6); a mismatch means native code would read
/// fields at the wrong offsets.
/// </summary>
public unsafe class Qwen3NativeLayoutTests
{
    private static long Offset<T>(ref T s, void* field) where T : unmanaged =>
        (byte*)field - (byte*)System.Runtime.CompilerServices.Unsafe.AsPointer(ref s);

    [Fact]
    public void InitParams_MatchesCLayout()
    {
        var p = default(Qwen3Native.InitParams);

        Assert.Equal(48, sizeof(Qwen3Native.InitParams));
        Assert.Equal(8, Offset(ref p, &p.TalkerPath));
        Assert.Equal(16, Offset(ref p, &p.CodecPath));
        Assert.Equal(24, Offset(ref p, &p.UseFlashAttention));
        Assert.Equal(25, Offset(ref p, &p.ClampFp16));
        Assert.Equal(28, Offset(ref p, &p.MaxBatch));
        Assert.Equal(32, Offset(ref p, &p.CodecChunkSec));
        Assert.Equal(40, Offset(ref p, &p.Device));
    }

    [Fact]
    public void TtsParams_MatchesCLayout()
    {
        var p = default(Qwen3Native.TtsParams);

        Assert.Equal(176, sizeof(Qwen3Native.TtsParams));
        Assert.Equal(8, Offset(ref p, &p.Text));
        Assert.Equal(16, Offset(ref p, &p.Lang));
        Assert.Equal(24, Offset(ref p, &p.Instruct));
        Assert.Equal(32, Offset(ref p, &p.Speaker));
        Assert.Equal(40, Offset(ref p, &p.RefAudio24k));
        Assert.Equal(48, Offset(ref p, &p.RefNSamples));
        Assert.Equal(56, Offset(ref p, &p.RefText));
        Assert.Equal(64, Offset(ref p, &p.Seed));
        Assert.Equal(72, Offset(ref p, &p.MaxNewTokens));
        Assert.Equal(76, Offset(ref p, &p.Temperature));
        Assert.Equal(80, Offset(ref p, &p.TopK));
        Assert.Equal(84, Offset(ref p, &p.TopP));
        Assert.Equal(88, Offset(ref p, &p.RepetitionPenalty));
        Assert.Equal(92, Offset(ref p, &p.SubtalkerTemperature));
        Assert.Equal(96, Offset(ref p, &p.SubtalkerTopK));
        Assert.Equal(100, Offset(ref p, &p.SubtalkerTopP));
        Assert.Equal(104, Offset(ref p, &p.DumpDir));
        Assert.Equal(112, Offset(ref p, &p.Cancel));
        Assert.Equal(120, Offset(ref p, &p.CancelUserData));
        Assert.Equal(128, Offset(ref p, &p.OnChunk));
        Assert.Equal(136, Offset(ref p, &p.OnChunkUserData));
        Assert.Equal(144, Offset(ref p, &p.RefSpkEmb));
        Assert.Equal(152, Offset(ref p, &p.RefSpkDim));
        Assert.Equal(160, Offset(ref p, &p.RefCodes));
        Assert.Equal(168, Offset(ref p, &p.RefT));
    }

    [Fact]
    public void Audio_MatchesCLayout()
    {
        var a = default(Qwen3Native.Audio);

        Assert.Equal(24, sizeof(Qwen3Native.Audio));
        Assert.Equal(8, Offset(ref a, &a.NSamples));
        Assert.Equal(12, Offset(ref a, &a.SampleRate));
        Assert.Equal(16, Offset(ref a, &a.Channels));
    }
}

public class StreamingWaveProviderTests
{
    [Fact]
    public void Read_WhileOpen_PadsMissingAudioWithSilence()
    {
        var provider = new StreamingWaveProvider(24000);
        provider.Add([1, 2, 3, 4]);
        var buffer = Enumerable.Repeat((byte)0xFF, 8).ToArray();

        var read = provider.Read(buffer, 0, 8);

        Assert.Equal(8, read);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 0, 0, 0, 0 }, buffer);
    }

    [Fact]
    public void Read_SpansChunksAndKeepsTheirOrder()
    {
        var provider = new StreamingWaveProvider(24000);
        provider.Add([1, 2]);
        provider.Add([3, 4, 5, 6]);
        provider.Complete();
        var first = new byte[3];
        var rest = new byte[8];

        Assert.Equal(3, provider.Read(first, 0, 3));
        Assert.Equal(3, provider.Read(rest, 0, 8));

        Assert.Equal(new byte[] { 1, 2, 3 }, first);
        Assert.Equal(new byte[] { 4, 5, 6 }, rest[..3]);
    }

    [Fact]
    public void Read_AfterCompleteAndDrained_ReturnsZeroToEndPlayback()
    {
        var provider = new StreamingWaveProvider(24000);
        provider.Add([1, 2]);
        provider.Complete();
        var buffer = new byte[4];

        Assert.Equal(2, provider.Read(buffer, 0, 4));
        Assert.Equal(0, provider.Read(buffer, 0, 4));
    }

    [Fact]
    public void Read_CompletedWithoutAudio_EndsImmediately()
    {
        var provider = new StreamingWaveProvider(24000);
        provider.Complete();

        Assert.Equal(0, provider.Read(new byte[4], 0, 4));
    }

    [Fact]
    public void WaveFormat_Is16BitMonoAtTheStreamRate()
    {
        var provider = new StreamingWaveProvider(24000);

        Assert.Equal(24000, provider.WaveFormat.SampleRate);
        Assert.Equal(16, provider.WaveFormat.BitsPerSample);
        Assert.Equal(1, provider.WaveFormat.Channels);
    }
}
