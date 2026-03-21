using GameVoice.Core.TTS;
using KokoroSharp;
using KokoroSharp.Core;
using KokoroSharp.Processing;

namespace GameVoice.TTS.Kokoro;

public class KokoroEngine : ITtsEngine, IDisposable
{
    private KokoroTTS? _tts;
    private bool _disposed;
    private bool _isModelLoaded;

    public string Name => "Kokoro";
    public bool IsAvailable => true;
    public bool IsSpeaking { get; private set; }
    public Action<Exception>? OnError { get; set; }
    public Action<string>? OnProgress { get; set; }

    public string[] GetVoices()
    {
        return KokoroVoiceManager.Voices.Select(v => v.Name).ToArray();
    }

    public async Task EnsureModelLoaded()
    {
        if (_isModelLoaded && _tts != null) return;

        OnProgress?.Invoke("Downloading Kokoro model (~320MB on first run)...");
        _tts = await KokoroTTS.LoadModelAsync(KModel.float32,
            OnDownloadProgress: p => OnProgress?.Invoke($"Downloading model: {p:P0}"));
        _isModelLoaded = true;
        OnProgress?.Invoke("Kokoro model loaded.");
    }

    public void Speak(string text, VoiceProfile profile)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (_tts == null) return;

        Stop();

        var voiceName = !string.IsNullOrEmpty(profile.VoiceName) ? profile.VoiceName : "af_heart";
        // Convert Rate (-10..10) to speed (0.5..2.0)
        var speed = 1.0f - (profile.Rate * 0.05f);
        speed = Math.Clamp(speed, 0.5f, 2.0f);
        var volume = Math.Clamp(profile.Volume / 100f, 0f, 1f);

        var voice = KokoroVoiceManager.GetVoice(voiceName);
        if (voice == null)
        {
            OnError?.Invoke(new InvalidOperationException($"Kokoro voice '{voiceName}' not found"));
            return;
        }

        IsSpeaking = true;
        _tts.SetVolume(volume);

        var config = new KokoroTTSPipelineConfig { Speed = speed };
        var handle = _tts.SpeakFast(text, voice, config);

        handle.OnSpeechCompleted += _ => IsSpeaking = false;
        handle.OnSpeechCanceled += _ => IsSpeaking = false;
    }

    public void Stop()
    {
        IsSpeaking = false;
        _tts?.StopPlayback();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            _tts?.Dispose();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}
