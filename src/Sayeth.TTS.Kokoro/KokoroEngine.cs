using System.Text;
using Sayeth.Core.TTS;
using KokoroSharp;
using KokoroSharp.Core;
using KokoroSharp.Processing;

namespace Sayeth.TTS.Kokoro;

public class KokoroEngine : ITtsEngine, IDisposable
{
    // Guards _currentHandle and _isSpeaking: KokoroSharp fires the completion
    // callbacks on its playback thread while Speak/Stop run on caller threads
    private readonly object _stateLock = new();
    private readonly KokoroModelManager _modelManager;
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private KokoroTTS? _tts;
    private bool _disposed;
    private bool _isSpeaking;
    private SynthesisHandle? _currentHandle;

    public KokoroEngine(KokoroModelManager modelManager)
    {
        _modelManager = modelManager;
    }

    public string Name => "Kokoro";
    public bool IsAvailable => true;

    public bool IsSpeaking
    {
        get { lock (_stateLock) return _isSpeaking; }
    }

    public Action<Exception>? OnError { get; set; }
    public Action<string>? OnProgress { get; set; }

    public string[] GetVoices()
    {
        return KokoroVoiceManager.Voices.Select(v => v.Name).ToArray();
    }

    public async Task EnsureModelLoaded(CancellationToken ct = default)
    {
        if (_tts != null) return;

        // Serialize concurrent callers: without this, two first-use calls both
        // start the ~320MB download and both construct a KokoroTTS
        await _loadLock.WaitAsync(ct);
        try
        {
            if (_tts != null) return;

            var modelPath = await _modelManager.EnsureDownloaded(OnProgress, ct);
            OnProgress?.Invoke("Loading Kokoro model...");
            var tts = await Task.Run(() => KokoroTTS.LoadModel(modelPath), ct);
            if (_disposed) { tts.Dispose(); return; }
            _tts = tts;
            OnProgress?.Invoke("Kokoro model loaded.");
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <summary>
    /// eSpeak can't find its data by a path with a letter outside ASCII, such
    /// as one in the Windows user name, and every line would be silent. So it
    /// gets a relative path. KokoroSharp starts it in the current folder, which
    /// can change at any time, so this is needed before every line.
    /// </summary>
    internal static void PrepareESpeak(string appFolder)
    {
        if (Ascii.IsValid(appFolder)) return;
        Environment.CurrentDirectory = appFolder;
        Tokenizer.eSpeakNGPath = "espeak";
    }

    public void Speak(string text, VoiceProfile profile)
    {
        if (string.IsNullOrWhiteSpace(text) || _disposed) return;
        var tts = _tts;
        if (tts == null)
        {
            OnError?.Invoke(new InvalidOperationException("Kokoro model not loaded — call EnsureModelLoaded first"));
            return;
        }

        var voiceName = !string.IsNullOrEmpty(profile.VoiceName) ? profile.VoiceName : "af_heart";
        // Kokoro's parameter is a speed factor (higher = faster), not a
        // Piper-style length scale — using the length-scale formula here
        // inverted the slider
        var speed = (float)RateScale.ToSpeedMultiplier(profile.Rate);
        var volume = Math.Clamp(profile.Volume / 100f, 0f, 1f);

        KokoroVoice voice;
        try
        {
            voice = KokoroVoiceManager.GetVoice(voiceName);
        }
        catch (InvalidOperationException)
        {
            OnError?.Invoke(new InvalidOperationException($"Kokoro voice '{voiceName}' not found"));
            return;
        }

        try
        {
            lock (_stateLock)
            {
                if (_disposed) return;

                // Stop any current playback — SpeakFast also does this internally,
                // but we abort playback handles explicitly for faster interruption
                AbortCurrentPlaybackLocked();

                _isSpeaking = true;
                tts.SetVolume(volume);

                PrepareESpeak(AppContext.BaseDirectory);
                var config = new KokoroTTSPipelineConfig { Speed = speed };
                var handle = tts.SpeakFast(text, voice, config);
                _currentHandle = handle;

                // Guard on handle identity: completion of an aborted utterance must
                // not flip _isSpeaking while a newer utterance is still playing
                handle.OnSpeechCompleted += _ => OnUtteranceFinished(handle);
                handle.OnSpeechCanceled += _ => OnUtteranceFinished(handle);
            }
        }
        catch (Exception ex)
        {
            lock (_stateLock) _isSpeaking = false;
            OnError?.Invoke(ex);
        }
    }

    private void OnUtteranceFinished(SynthesisHandle handle)
    {
        lock (_stateLock)
        {
            if (ReferenceEquals(handle, _currentHandle))
                _isSpeaking = false;
        }
    }

    public void Stop()
    {
        lock (_stateLock)
        {
            AbortCurrentPlaybackLocked();
            _isSpeaking = false;
        }
    }

    private void AbortCurrentPlaybackLocked()
    {
        // Abort all pending playback handles on the current synthesis
        if (_currentHandle != null)
        {
            foreach (var ph in _currentHandle.ReadyPlaybackHandles)
                ph.Abort();
            _currentHandle = null;
        }
        _tts?.StopPlayback();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Stop();
            // KokoroSharp crashes the app if it is closed just as it starts a
            // piece of sound, and the pause after a sentence is one that Stop
            // doesn't cancel. It lasts half a second, and nothing starts after it
            if (_tts is { } tts)
                Task.Run(async () =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(2));
                    tts.Dispose();
                });
        }
        GC.SuppressFinalize(this);
    }
}
