using HearMe.Core.TTS;
using NAudio.Wave;

namespace HearMe.TTS.Supertonic;

public class SupertonicEngine : ITtsEngine, IDisposable
{
    private readonly SupertonicModelManager _modelManager;
    private readonly Dictionary<string, SupertonicStyle> _styleCache = new();
    private SupertonicSynthesizer? _synthesizer;
    private WaveOutEvent? _waveOut;
    private RawSourceWaveStream? _currentWaveStream;
    private MemoryStream? _currentStream;
    private readonly object _playLock = new();
    private readonly object _ctsLock = new();
    private CancellationTokenSource? _inferCts;
    private Task? _inferTask;
    private volatile bool _synthesizing;
    private bool _disposed;

    public string Name => "Supertonic";
    public bool IsAvailable => true;
    // _synthesizing covers the inference phase before NAudio playback starts;
    // without it callers see IsSpeaking == false mid-utterance and a queued
    // follow-up Speak would cancel the in-flight inference
    public bool IsSpeaking => _synthesizing || _waveOut?.PlaybackState == PlaybackState.Playing;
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

        CancellationTokenSource cts;
        lock (_ctsLock)
        {
            cts = new CancellationTokenSource();
            _inferCts = cts;
            _synthesizing = true;
        }

        _inferTask = Task.Run(() =>
        {
            try
            {
                var wav = synth.Synthesize(text, lang, style, totalSteps, speed, ct: cts.Token);
                if (!cts.Token.IsCancellationRequested)
                    PlayWav(wav, synth.SampleRate, volume);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { OnError?.Invoke(ex); }
            finally
            {
                // Only clear the flag if this is still the current utterance;
                // a newer Speak may have set it for its own inference
                lock (_ctsLock)
                {
                    if (ReferenceEquals(_inferCts, cts))
                        _synthesizing = false;
                }
            }
        }, cts.Token);
    }

    public void Stop()
    {
        lock (_ctsLock)
        {
            try { _inferCts?.Cancel(); } catch { }
            _inferCts?.Dispose();
            _inferCts = null;
            _synthesizing = false;
        }

        lock (_playLock)
        {
            if (_waveOut != null)
            {
                try
                {
                    _waveOut.PlaybackStopped -= OnPlaybackStopped;
                    _waveOut.Stop();
                    _waveOut.Dispose();
                }
                catch { /* already stopped/disposed */ }
                _waveOut = null;
            }
            CleanupAudioResources();
        }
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

    private void PlayWav(float[] samples, int sampleRate, int volume)
    {
        // float [-1, 1] -> 16-bit PCM
        var pcm = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            var s = (short)(Math.Clamp(samples[i], -1f, 1f) * 32767);
            pcm[i * 2] = (byte)(s & 0xFF);
            pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        lock (_playLock)
        {
            if (_disposed) return;

            if (_waveOut != null)
            {
                _waveOut.PlaybackStopped -= OnPlaybackStopped;
                try { _waveOut.Stop(); } catch { }
                _waveOut.Dispose();
                _waveOut = null;
            }
            CleanupAudioResources();

            _currentStream = new MemoryStream(pcm);
            _currentWaveStream = new RawSourceWaveStream(_currentStream, new WaveFormat(sampleRate, 16, 1));
            _waveOut = new WaveOutEvent();
            _waveOut.Volume = Math.Clamp(volume / 100f, 0f, 1f);
            _waveOut.Init(_currentWaveStream);
            _waveOut.PlaybackStopped += OnPlaybackStopped;
            _waveOut.Play();
        }
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        lock (_playLock)
        {
            CleanupAudioResources();
        }
    }

    private void CleanupAudioResources()
    {
        try { _currentWaveStream?.Dispose(); } catch { }
        try { _currentStream?.Dispose(); } catch { }
        _currentWaveStream = null;
        _currentStream = null;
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
        }
        GC.SuppressFinalize(this);
    }
}
