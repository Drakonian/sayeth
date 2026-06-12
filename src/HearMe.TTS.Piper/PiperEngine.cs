using System.Diagnostics;
using System.Text;
using HearMe.Core.TTS;
using NAudio.Wave;
using PiperSharp;
using PiperSharp.Models;

namespace HearMe.TTS.Piper;

public class PiperEngine : ITtsEngine, IDisposable
{
    private readonly PiperModelManager _modelManager;
    private readonly Dictionary<string, VoiceModel> _loadedModels = new();
    private PiperProvider? _currentProvider;
    private WaveOutEvent? _waveOut;
    private string _currentModelKey = "";
    private readonly object _playLock = new();
    private readonly object _ctsLock = new();
    private CancellationTokenSource? _inferCts;
    private Process? _activeProcess;
    private readonly object _processLock = new();
    private volatile bool _synthesizing;
    private bool _disposed;

    public string Name => "Piper";
    public bool IsAvailable => _modelManager.IsPiperInstalled();
    // _synthesizing covers the inference phase (200-500ms) before NAudio playback
    // starts; without it callers see IsSpeaking == false mid-utterance and a
    // queued follow-up Speak would cancel the in-flight inference
    public bool IsSpeaking => _synthesizing || _waveOut?.PlaybackState == PlaybackState.Playing;
    public Action<Exception>? OnError { get; set; }

    public bool HasModel(string modelKey) => _loadedModels.ContainsKey(modelKey);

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
        var oldProvider = _currentProvider;
        _currentProvider = new PiperProvider(new PiperConfiguration
        {
            ExecutableLocation = _modelManager.PiperExePath,
            WorkingDirectory = _modelManager.PiperWorkingDir,
            Model = model
        });
        if (oldProvider is IDisposable d)
            try { d.Dispose(); } catch { }
    }

    public void Speak(string text, VoiceProfile profile)
    {
        if (string.IsNullOrWhiteSpace(text) || _disposed) return;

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
        CancellationTokenSource cts;
        lock (_ctsLock)
        {
            cts = new CancellationTokenSource();
            _inferCts = cts;
            _synthesizing = true;
        }
        var volume = profile.Volume;
        var piperExe = _modelManager.PiperExePath;
        var modelDir = _currentProvider.Configuration.Model.ModelLocation
            ?? throw new InvalidOperationException("Model location not set");

        // Find the .onnx model file and config in the model directory
        var onnxFile = Directory.GetFiles(modelDir, "*.onnx").FirstOrDefault()
            ?? throw new FileNotFoundException("No .onnx model file found in " + modelDir);
        var configFile = Path.Combine(modelDir, Path.GetFileName(onnxFile) + ".json");
        if (!File.Exists(configFile))
            configFile = Path.Combine(modelDir, "model.json");

        // Run inference and play audio — invoke piper.exe directly with UTF-8 encoding
        Task.Run(async () =>
        {
            try
            {
                var wavBytes = await InferUtf8Async(piperExe, onnxFile, configFile, text, (float)lengthScale, cts.Token, RegisterProcess);
                if (!cts.Token.IsCancellationRequested)
                    PlayWav(wavBytes, volume);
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

    private WaveFileReader? _currentReader;
    private MemoryStream? _currentStream;

    public void Stop()
    {
        // Cancel any running inference first
        lock (_ctsLock)
        {
            try { _inferCts?.Cancel(); } catch { }
            _inferCts?.Dispose();
            _inferCts = null;
            _synthesizing = false;
        }

        // Kill the piper.exe process we spawned (if still running)
        KillActiveProcess();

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

    private static async Task<byte[]> InferUtf8Async(string piperExe, string modelPath, string configPath, string text, float lengthScale, CancellationToken ct, Action<Process?>? onProcessStarted = null)
    {
        var args = $"--model \"{modelPath}\" --config \"{configPath}\" --output-raw --length_scale {lengthScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        var psi = new ProcessStartInfo
        {
            FileName = piperExe,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // BOM-less: Encoding.UTF8 would write a preamble into the pipe,
            // which piper would treat as part of the first line
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            WorkingDirectory = Path.GetDirectoryName(piperExe) ?? ""
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start piper.exe");
        onProcessStarted?.Invoke(proc);

        // Write text as UTF-8 and close stdin
        await proc.StandardInput.WriteLineAsync(text);
        proc.StandardInput.Close();

        // Read raw audio output
        using var ms = new MemoryStream();
        await proc.StandardOutput.BaseStream.CopyToAsync(ms, ct);
        await proc.WaitForExitAsync(ct);
        onProcessStarted?.Invoke(null); // clear reference after process exits

        // Build WAV from raw PCM (piper outputs 16-bit mono 22050Hz)
        return BuildWav(ms.ToArray(), 22050, 16, 1);
    }

    private static byte[] BuildWav(byte[] pcmData, int sampleRate, int bitsPerSample, int channels)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        int byteRate = sampleRate * channels * bitsPerSample / 8;
        int blockAlign = channels * bitsPerSample / 8;

        bw.Write("RIFF"u8);
        bw.Write(36 + pcmData.Length);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16); // chunk size
        bw.Write((short)1); // PCM
        bw.Write((short)channels);
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write((short)blockAlign);
        bw.Write((short)bitsPerSample);
        bw.Write("data"u8);
        bw.Write(pcmData.Length);
        bw.Write(pcmData);

        return ms.ToArray();
    }

    private void RegisterProcess(Process? proc)
    {
        lock (_processLock)
        {
            _activeProcess = proc;
        }
    }

    private void KillActiveProcess()
    {
        lock (_processLock)
        {
            if (_activeProcess != null)
            {
                try { if (!_activeProcess.HasExited) _activeProcess.Kill(); } catch { }
                _activeProcess = null;
            }
        }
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
