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

        // Run inference and play audio
        Task.Run(async () =>
        {
            try
            {
                var wavBytes = await _currentProvider.InferAsync(text, AudioOutputType.Wav);
                PlayWav(wavBytes);
            }
            catch (Exception)
            {
                // Inference failed (piper process error, etc.)
            }
        });
    }

    public void Stop()
    {
        lock (_playLock)
        {
            if (_waveOut != null)
            {
                _waveOut.Stop();
                _waveOut.Dispose();
                _waveOut = null;
            }
        }
    }

    private void PlayWav(byte[] wavBytes)
    {
        lock (_playLock)
        {
            _waveOut?.Stop();
            _waveOut?.Dispose();

            var stream = new MemoryStream(wavBytes);
            var reader = new WaveFileReader(stream);
            _waveOut = new WaveOutEvent();
            _waveOut.Init(reader);
            _waveOut.PlaybackStopped += (_, _) =>
            {
                reader.Dispose();
                stream.Dispose();
            };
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
