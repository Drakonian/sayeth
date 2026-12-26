using System.Diagnostics;
using Sayeth.Core.TTS;
using Sayeth.TTS.Audio;

namespace Sayeth.TTS.Qwen3;

/// <summary>
/// Qwen3-TTS (CustomVoice) running in-process through qwentts.cpp. Audio is
/// streamed: playback starts while the rest of the line is still being
/// generated. Interruption and IsSpeaking come from <see cref="WaveOutPlaybackHost"/>.
/// </summary>
public sealed class Qwen3Engine : ITtsEngine, IDisposable
{
    private readonly Qwen3ModelManager _manager;
    private readonly WaveOutPlaybackHost _playback = new();
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private Qwen3Synthesizer? _synthesizer;
    private volatile bool _disposed;
    private int _slowNoticeShown;

    public Qwen3Engine(Qwen3ModelManager manager, Qwen3Model model)
    {
        _manager = manager;
        Model = model;
    }

    public string Name => "Qwen3";
    public Qwen3Model Model { get; }
    public bool IsAvailable => _synthesizer != null;
    public bool IsSpeaking => _playback.IsSpeaking;
    public Action<Exception>? OnError { get; set; }
    public Action<string>? OnProgress { get; set; }

    /// <summary>
    /// Invoked once the download is complete, right before the model takes
    /// device memory: the moment for the caller to free a previous model.
    /// </summary>
    public Action? OnBeforeLoad { get; init; }

    /// <summary>Sayeth language code; languages Qwen3-TTS lacks use its auto-detection.</summary>
    public string Language { get; set; } = "en";

    /// <summary>GGML device to run on (CUDA0, Vulkan0, CPU...); null picks the best available.</summary>
    public string? Device { get; init; }

    /// <summary>The device the model loaded on, e.g. "NVIDIA GeForce RTX 4090 (Vulkan0)"; null before loading.</summary>
    public string? DeviceDescription => _synthesizer?.DeviceDescription;

    /// <summary>
    /// Where the model runs, for players, e.g. "NVIDIA GeForce RTX 4090 (Vulkan0)",
    /// "the CPU (no supported GPU found)" or, after a fallback, "the CPU — &lt;why the GPU failed&gt;";
    /// null before loading.
    /// </summary>
    public string? DeviceSummary { get; private set; }

    public string[] GetVoices() => Qwen3Voices.All;

    /// <summary>Downloads the model on first use, then loads it onto the device.</summary>
    public async Task EnsureModelLoaded(CancellationToken ct = default)
    {
        if (_synthesizer != null) return;

        await _loadLock.WaitAsync(ct);
        try
        {
            if (_synthesizer != null || _disposed) return;

            if (!Qwen3ModelManager.IsNativeRuntimeAvailable(out var error))
                throw new InvalidOperationException(error);

            if (!_manager.IsDownloaded(Model))
            {
                OnProgress?.Invoke($"Downloading Qwen3-TTS {Model.Key} model (~{Model.DownloadBytes / 1e9:F1}GB on first run)...");
                await _manager.EnsureDownloaded(Model, OnProgress, ct);
            }

            OnBeforeLoad?.Invoke();
            OnProgress?.Invoke($"Loading Qwen3-TTS {Model.Key}...");
            var (synthesizer, summary) = await Task.Run(() => LoadOnBestDevice(ct), ct);
            if (_disposed)
            {
                synthesizer.Dispose();
                return;
            }
            _synthesizer = synthesizer;
            DeviceSummary = summary;
            OnProgress?.Invoke($"Qwen3-TTS {Model.Key} ready on {summary}.");
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <summary>
    /// A GPU can pass ggml's capability checks and still fail to hold the
    /// model (too little free video memory) or fail on its first synthesis
    /// (a driver bug). The CPU always works, so fall back to it and say why,
    /// rather than leave the player with an engine that never loads.
    /// </summary>
    private (Qwen3Synthesizer, string Summary) LoadOnBestDevice(CancellationToken ct)
    {
        try
        {
            var synthesizer = LoadAndWarmUp(Device, ct);
            var summary = synthesizer.OnGpu ? synthesizer.DeviceDescription
                : Device == null ? "the CPU (no supported GPU found)"
                : "the CPU";
            return (synthesizer, summary);
        }
        catch (Qwen3Exception ex) when (ex.Device is { } failed && !Qwen3Synthesizer.IsCpu(failed))
        {
            var reason = ExplainGpuFailure(Qwen3Synthesizer.Describe(failed), ex.Message, Model);
            Trace.WriteLine($"[qwentts] GPU load failed, using the CPU: {ex.Message}");
            OnProgress?.Invoke($"Qwen3-TTS can't use the GPU ({reason}); switching to the CPU...");
            return (LoadAndWarmUp("CPU", ct), $"the CPU — {reason}");
        }
    }

    internal static string ExplainGpuFailure(string gpu, string error, Qwen3Model model)
    {
        var outOfMemory = error.Contains("memory", StringComparison.OrdinalIgnoreCase)
            || error.Contains("alloc", StringComparison.OrdinalIgnoreCase);
        if (!outOfMemory) return $"{gpu} reported an error";
        return model == Qwen3Model.Large
            ? $"{gpu} doesn't have enough free video memory for the 1.7B model; the 0.6B model needs less"
            : $"{gpu} doesn't have enough free video memory";
    }

    private static readonly (string Text, int MaxFrames)[] WarmUpLines =
    [
        ("Hello.", 8),
        ("Welcome, traveller. The roads beyond the city walls have grown dangerous since the war began, " +
         "and few who leave at night return by morning. Stay a while and rest before you go.", 48)
    ];

    private Qwen3Synthesizer LoadAndWarmUp(string? device, CancellationToken ct)
    {
        var synthesizer = new Qwen3Synthesizer(
            _manager.GetPath(Model.Talker), _manager.GetPath(Qwen3Model.Codec), device);
        try
        {
            // The first synthesis on a device pays one-time costs — on Vulkan
            // the driver compiles the shader pipelines, ~10s for an app whose
            // shader cache is cold — so pay them here rather than on the
            // player's first line. Prompt processing picks kernel variants by
            // prompt length, hence a short and a typical-length line. The
            // streamed codec decode steps through chunk widths of 1, 2, 4 and
            // 8 frames (reached by frame 15), and a 4-frame warm-up still
            // left seconds of compilation for the first full line; ~48 frames
            // reaches steady state, short of synthesizing a whole sentence.
            // The CPU backend compiles nothing, so there the short line suffices.
            OnProgress?.Invoke($"Preparing Qwen3-TTS {Model.Key} on {synthesizer.DeviceDescription}...");
            foreach (var (text, frames) in synthesizer.OnGpu ? WarmUpLines : WarmUpLines[..1])
                synthesizer.Synthesize(new Qwen3Request(text, "ryan", "english", null), _ => { }, ct, frames);
            return synthesizer;
        }
        catch (Exception ex)
        {
            synthesizer.Dispose();
            if (ex is OperationCanceledException or Qwen3Exception) throw;
            throw new Qwen3Exception(ex.Message, synthesizer.Device, ex);
        }
    }

    public void Speak(string text, VoiceProfile profile)
    {
        if (string.IsNullOrWhiteSpace(text) || _disposed) return;

        var synthesizer = _synthesizer;
        if (synthesizer == null)
        {
            OnError?.Invoke(new InvalidOperationException(
                "Qwen3-TTS model not loaded — call EnsureModelLoaded first"));
            return;
        }

        Stop();

        var request = new Qwen3Request(
            text,
            Qwen3Voices.ToSpeakerId(profile.VoiceName),
            Qwen3Voices.MapLanguage(Language),
            Model.SupportsInstruct ? Qwen3Voices.RateInstruction(profile.Rate) : null);
        var volume = profile.Volume;

        // The library polls the token once per audio frame, so an interrupted
        // line stops generating within ~80 ms and frees the device for the next
        var token = _playback.BeginUtterance();
        Task.Run(() =>
        {
            var stream = _playback.OpenStream(Qwen3Synthesizer.SampleRate, volume, token);
            long samples = 0;
            var clock = Stopwatch.StartNew();
            try
            {
                synthesizer.Synthesize(request, chunk =>
                {
                    samples += chunk.Length;
                    stream.Write(chunk);
                }, token);
                NoticeIfSlowerThanRealTime(synthesizer, samples, clock.Elapsed);
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) when (_disposed) { }
            catch (Exception ex) { OnError?.Invoke(ex); }
            finally
            {
                // Also on failure: a stream left open would read as silence forever
                stream.Complete();
                _playback.EndUtterance(token);
            }
        });
    }

    /// <summary>
    /// Slower-than-real-time synthesis makes every line wait until it is
    /// fully generated (see PcmStreamWriter), which looks like lag or a
    /// hang; tell the player once, with what would be faster.
    /// </summary>
    private void NoticeIfSlowerThanRealTime(Qwen3Synthesizer synthesizer, long samples, TimeSpan elapsed)
    {
        if (!IsSlowerThanRealTime(samples, elapsed) || Interlocked.Exchange(ref _slowNoticeShown, 1) == 1) return;

        var device = synthesizer.OnGpu ? synthesizer.DeviceDescription : "this PC's CPU";
        var faster = Model == Qwen3Model.Large
            ? "The 0.6B model, Kokoro or Supertonic respond faster."
            : "Kokoro or Supertonic respond faster on this PC.";
        OnProgress?.Invoke($"Qwen3-TTS {Model.Key} is slower than real time on {device}, so each line starts only once it is fully generated. {faster}");
    }

    // Lines under two seconds are dominated by prompt processing and say
    // little about sustained speed
    internal static bool IsSlowerThanRealTime(long samples, TimeSpan elapsed)
    {
        var audioSeconds = samples / (double)Qwen3Synthesizer.SampleRate;
        return audioSeconds >= 2 && audioSeconds < elapsed.TotalSeconds;
    }

    public void Stop() => _playback.Stop();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // Cancel before freeing: the synthesizer's Dispose waits for an
        // in-flight synthesis, which stops at the next frame once cancelled
        Stop();
        _synthesizer?.Dispose();
        _synthesizer = null;
        _playback.Dispose();
    }
}
