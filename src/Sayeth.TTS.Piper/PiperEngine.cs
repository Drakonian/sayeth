using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Sayeth.Core.TTS;
using Sayeth.TTS.Audio;
using PiperSharp.Models;

namespace Sayeth.TTS.Piper;

public class PiperEngine : ITtsEngine, IDisposable
{
    private readonly PiperModelManager _modelManager;
    private readonly WaveOutPlaybackHost _playback = new();
    private readonly object _modelLock = new();
    private readonly Dictionary<string, VoiceModel> _loadedModels = new();
    private VoiceModel? _currentModel;
    private string _currentModelKey = "";
    private bool _disposed;

    public string Name => "Piper";
    public bool IsAvailable => _modelManager.IsPiperInstalled();
    public bool IsSpeaking => _playback.IsSpeaking;
    public Action<Exception>? OnError { get; set; }
    public Action<string>? OnProgress { get; set; }

    public bool HasModel(string modelKey)
    {
        lock (_modelLock) return _loadedModels.ContainsKey(modelKey);
    }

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
        lock (_modelLock)
        {
            _loadedModels[modelKey] = model;
            _currentModelKey = modelKey;
            _currentModel = model;
        }
    }

    public void Speak(string text, VoiceProfile profile)
    {
        if (string.IsNullOrWhiteSpace(text) || _disposed) return;

        string? modelDir;
        lock (_modelLock)
        {
            // Switch model if voice name specifies a different model key
            if (!string.IsNullOrEmpty(profile.VoiceName) && profile.VoiceName != _currentModelKey)
            {
                // A voice chosen after the engine started has not been loaded yet
                if (!_loadedModels.TryGetValue(profile.VoiceName, out var model)
                    && _modelManager.FindModelFolder(profile.VoiceName) is { } folder)
                    _loadedModels[profile.VoiceName] = model = new VoiceModel { ModelLocation = folder };

                if (model != null)
                {
                    _currentModelKey = profile.VoiceName;
                    _currentModel = model;
                }
            }

            if (_currentModel == null)
            {
                OnError?.Invoke(new InvalidOperationException(
                    "No Piper model set — download and select a model first"));
                return;
            }
            modelDir = _currentModel.ModelLocation;
        }

        Stop();

        var lengthScale = RateScale.ToLengthScale(profile.Rate);
        var volume = profile.Volume;
        var piperExe = _modelManager.PiperExePath;

        var token = _playback.BeginUtterance();
        Task.Run(async () =>
        {
            try
            {
                if (string.IsNullOrEmpty(modelDir))
                    throw new InvalidOperationException("Model location not set");

                // Find the .onnx model file and config in the model directory
                var onnxFile = Directory.GetFiles(modelDir, "*.onnx").FirstOrDefault()
                    ?? throw new FileNotFoundException("No .onnx model file found in " + modelDir);
                var configFile = Path.Combine(modelDir, Path.GetFileName(onnxFile) + ".json");
                if (!File.Exists(configFile))
                    configFile = Path.Combine(modelDir, "model.json");

                var wavBytes = await InferUtf8Async(piperExe, onnxFile, configFile, text, (float)lengthScale, token);
                _playback.PlayWav(wavBytes, volume, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { OnError?.Invoke(ex); }
            finally
            {
                _playback.EndUtterance(token);
            }
        });
    }

    // Cancels the utterance token, which also kills its piper process
    public void Stop() => _playback.Stop();

    /// <summary>
    /// Piper model configs declare their audio format; models are published at
    /// 16000/22050/44100 Hz depending on quality, and a mismatch plays
    /// pitch-shifted.
    /// </summary>
    private static int ReadSampleRate(string configPath)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(configPath));
            if (doc.RootElement.TryGetProperty("audio", out var audio)
                && audio.TryGetProperty("sample_rate", out var sampleRate))
                return sampleRate.GetInt32();
        }
        catch { /* fall back to the most common rate */ }
        return 22050;
    }

    /// <summary>
    /// piper.exe crashes on a path with a letter outside ASCII, such as one in
    /// the Windows user name. It runs in the voice's folder and gets only
    /// relative paths, which don't contain that name.
    /// </summary>
    internal static ProcessStartInfo CreateStartInfo(string piperExe, string modelPath, string configPath, float lengthScale)
    {
        var folder = Path.GetDirectoryName(modelPath)!;
        var piperFolder = Path.GetRelativePath(folder, Path.GetDirectoryName(piperExe)!);
        var args = $"--model \"{Path.GetFileName(modelPath)}\" --config \"{Path.GetFileName(configPath)}\" " +
                   $"--espeak_data \"{Path.Combine(piperFolder, "espeak-ng-data")}\" " +
                   $"--tashkeel_model \"{Path.Combine(piperFolder, "libtashkeel_model.ort")}\" " +
                   $"--output-raw --length_scale {lengthScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        return new ProcessStartInfo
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
            WorkingDirectory = folder
        };
    }

    private static async Task<byte[]> InferUtf8Async(string piperExe, string modelPath, string configPath, string text, float lengthScale, CancellationToken ct)
    {
        var psi = CreateStartInfo(piperExe, modelPath, configPath, lengthScale);

        ct.ThrowIfCancellationRequested();
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start piper.exe");
        using var killOnCancel = ct.Register(() =>
        {
            try { proc.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
        });

        // Read alongside stdout: a full stderr pipe would block piper
        var stderr = proc.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await proc.StandardInput.WriteLineAsync(text);
            proc.StandardInput.Close();
        }
        catch (IOException)
        {
            // Piper already exited; its exit code and stderr below say why
        }

        // Read raw audio output
        using var ms = new MemoryStream();
        await proc.StandardOutput.BaseStream.CopyToAsync(ms, ct);
        await proc.WaitForExitAsync(ct);
        ct.ThrowIfCancellationRequested();

        if (proc.ExitCode != 0)
        {
            var reason = (await stderr).Trim().Split('\n')[^1].Trim();
            throw new InvalidOperationException(
                $"Piper failed (exit code {proc.ExitCode}){(reason.Length > 0 ? ": " + reason : "")}");
        }
        if (ms.Length == 0)
            throw new InvalidOperationException("Piper produced no audio");

        // Build WAV from raw PCM (piper emits 16-bit mono at the model's rate)
        return BuildWav(ms.ToArray(), ReadSampleRate(configPath), 16, 1);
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

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Stop();
            _playback.Dispose();
        }
        GC.SuppressFinalize(this);
    }
}
