using GameVoice.Core.TTS;
using NAudio.Wave;
using PiperSharp;
using PiperSharp.Models;

namespace GameVoice.TTS.Piper;

public class PiperEngine : ITtsEngine, IDisposable
{
    private readonly PiperModelManager _modelManager;
    private readonly Dictionary<string, VoiceModel> _loadedModels = new();
    private PiperProvider? _currentProvider;
    private WaveOutEvent? _waveOut;
    private string _currentModelKey = "";
    private readonly object _playLock = new();
    private CancellationTokenSource? _inferCts;
    private bool _disposed;

    public string Name => "Piper";
    public bool IsAvailable => _modelManager.IsPiperInstalled();
    public bool IsSpeaking => _waveOut?.PlaybackState == PlaybackState.Playing;

    public PiperEngine(PiperModelManager modelManager)
    {
        _modelManager = modelManager;
    }

    public string[] GetVoices()
    {
        return _modelManager.GetInstalledModels();
    }

    public void SetModel(string modelKey, VoiceModel model)
    {
        _loadedModels[modelKey] = model;
        _currentModelKey = modelKey;
        _currentProvider = new PiperProvider(new PiperConfiguration
        {
            ExecutableLocation = _modelManager.PiperExePath,
            WorkingDirectory = _modelManager.PiperWorkingDir,
            Model = model
        });
    }

    public void Speak(string text, VoiceProfile profile)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        // Switch model if voice name specifies a different model key
        if (!string.IsNullOrEmpty(profile.VoiceName) && profile.VoiceName != _currentModelKey
            && _loadedModels.TryGetValue(profile.VoiceName, out var model))
        {
            SetModel(profile.VoiceName, model);
        }

        if (_currentProvider == null) return;

        Stop();

        // Apply speed: convert Rate (-10..10) to length_scale (0.5..2.0)
        // Rate 0 = normal (1.0), negative = slower (>1.0), positive = faster (<1.0)
        var lengthScale = 1.0 - (profile.Rate * 0.05);
        lengthScale = Math.Clamp(lengthScale, 0.5, 2.0);
        _currentProvider.Configuration.SpeakingRate = (float)lengthScale;

        // Cancel any previous inference, create new token
        var cts = new CancellationTokenSource();
        _inferCts = cts;
        var provider = _currentProvider;
        var volume = profile.Volume;

        // Run inference and play audio
        Task.Run(async () =>
        {
            try
            {
                var wavBytes = await provider.InferAsync(text, AudioOutputType.Wav);
                if (!cts.Token.IsCancellationRequested)
                    PlayWav(wavBytes, volume);
            }
            catch (OperationCanceledException) { }
            catch (Exception) { }
        }, cts.Token);
    }

    private WaveFileReader? _currentReader;
    private MemoryStream? _currentStream;

    public void Stop()
    {
        // Cancel any running inference first
        try { _inferCts?.Cancel(); } catch { }
        _inferCts?.Dispose();
        _inferCts = null;

        // Kill any lingering piper.exe processes started by this provider
        KillPiperProcesses();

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

    private void KillPiperProcesses()
    {
        try
        {
            foreach (var proc in System.Diagnostics.Process.GetProcessesByName("piper"))
            {
                try { proc.Kill(); } catch { }
                proc.Dispose();
            }
        }
        catch { }
    }

    private void CleanupAudioResources()
    {
        try { _currentReader?.Dispose(); } catch { }
        try { _currentStream?.Dispose(); } catch { }
        _currentReader = null;
        _currentStream = null;
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        lock (_playLock)
        {
            CleanupAudioResources();
        }
    }

    private void PlayWav(byte[] wavBytes, int volume = 100)
    {
        lock (_playLock)
        {
            // Clean up previous playback
            if (_waveOut != null)
            {
                _waveOut.PlaybackStopped -= OnPlaybackStopped;
                try { _waveOut.Stop(); } catch { }
                _waveOut.Dispose();
                _waveOut = null;
            }
            CleanupAudioResources();

            _currentStream = new MemoryStream(wavBytes);
            _currentReader = new WaveFileReader(_currentStream);
            _waveOut = new WaveOutEvent();
            _waveOut.Volume = Math.Clamp(volume / 100f, 0f, 1f);
            _waveOut.Init(_currentReader);
            _waveOut.PlaybackStopped += OnPlaybackStopped;
            _waveOut.Play();
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}
