using HearMe.Core.TTS;
using HearMe.TTS.Audio;

namespace HearMe.TTS.Supertonic;

public class SupertonicEngine : ITtsEngine, IDisposable
{
    private readonly SupertonicModelManager _modelManager;
    private readonly WaveOutPlaybackHost _playback = new();
    private readonly Dictionary<string, SupertonicStyle> _styleCache = new();
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private SupertonicSynthesizer? _synthesizer;
    private Task? _inferTask;
    private bool _disposed;

    public string Name => "Supertonic";
    public bool IsAvailable => true;
    public bool IsSpeaking => _playback.IsSpeaking;
    public Action<Exception>? OnError { get; set; }
    public Action<string>? OnProgress { get; set; }

    /// <summary>HearMe language code used for synthesis; unsupported codes fall back to language-agnostic mode.</summary>
    public string Language { get; set; } = "en";

    /// <summary>Denoising steps: 5 (fastest) to 12 (best quality). Supertonic's default is 8.</summary>
    public int TotalSteps { get; set; } = 8;

    public SupertonicEngine(SupertonicModelManager modelManager)
    {
        _modelManager = modelManager;
    }

    public string[] GetVoices()
    {
        var installed = _modelManager.GetInstalledVoiceStyles();
        return installed.Length > 0 ? installed : SupertonicModelManager.DefaultVoices;
    }

    public async Task EnsureModelLoaded(CancellationToken ct = default)
    {
        if (_synthesizer != null) return;

        // Serialize concurrent callers: without this, two first-use calls both
        // start the ~400MB download and both construct a synthesizer
        await _loadLock.WaitAsync(ct);
        try
        {
            if (_synthesizer != null) return;

            if (!_modelManager.IsInstalled())
            {
                OnProgress?.Invoke("Downloading Supertonic model (~400MB on first run)...");
                await _modelManager.EnsureDownloaded(OnProgress, ct);
            }

            OnProgress?.Invoke("Loading Supertonic model...");
            var synth = await Task.Run(() => new SupertonicSynthesizer(_modelManager.OnnxDir), ct);
            if (_disposed) { synth.Dispose(); return; }
            _synthesizer = synth;
            OnProgress?.Invoke("Supertonic model loaded.");
        }
        finally
        {
            _loadLock.Release();
        }
    }

    public void Speak(string text, VoiceProfile profile)
    {
        if (string.IsNullOrWhiteSpace(text) || _disposed) return;

        var synth = _synthesizer;
        if (synth == null)
        {
            OnError?.Invoke(new InvalidOperationException(
                "Supertonic model not loaded — call EnsureModelLoaded first"));
            return;
        }

        SupertonicStyle style;
        try
        {
            style = GetStyle(!string.IsNullOrEmpty(profile.VoiceName) ? profile.VoiceName : "M1");
        }
        catch (Exception ex)
        {
            OnError?.Invoke(ex);
            return;
        }

        Stop();

        var lang = SupertonicLanguages.Map(Language);
        var speed = RateToSpeed(profile.Rate);
        var volume = profile.Volume;
        var totalSteps = Math.Clamp(TotalSteps, 5, 12);

        var token = _playback.BeginUtterance();
        _inferTask = Task.Run(() =>
        {
            try
            {
                var wav = synth.Synthesize(text, lang, style, totalSteps, speed, ct: token);
                _playback.PlayPcmFloat(wav, synth.SampleRate, volume, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { OnError?.Invoke(ex); }
            finally
            {
                _playback.EndUtterance(token);
            }
        });
    }

    public void Stop()
    {
        _playback.Stop();
    }

    private SupertonicStyle GetStyle(string voiceName)
    {
        lock (_styleCache)
        {
            if (_styleCache.TryGetValue(voiceName, out var cached))
                return cached;
            var style = SupertonicStyle.Load(_modelManager.GetVoiceStylePath(voiceName));
            _styleCache[voiceName] = style;
            return style;
        }
    }

    // Rate (-10..10) -> Supertonic speed (0.7..2.0), where 1.05 is the model's
    // natural default; the positive side has more headroom so the scale is
    // piecewise linear around rate 0
    private static float RateToSpeed(int rate)
    {
        var speed = rate >= 0
            ? 1.05f + rate * 0.095f
            : 1.05f + rate * 0.035f;
        return Math.Clamp(speed, 0.7f, 2.0f);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Stop();
            // Disposing an InferenceSession while Run() is executing can crash
            // natively, so give the cancelled inference a moment to unwind
            try { _inferTask?.Wait(TimeSpan.FromSeconds(3)); } catch { }
            _synthesizer?.Dispose();
            _synthesizer = null;
            _playback.Dispose();
        }
        GC.SuppressFinalize(this);
    }
}
