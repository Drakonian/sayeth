namespace HearMe.TTS.Supertonic;

/// <summary>
/// Downloads and locates the Supertonic 3 ONNX assets from HuggingFace
/// (Supertone/supertonic-3). Total download is ~400MB, one-time.
/// </summary>
public class SupertonicModelManager
{
    private const string BaseUrl = "https://huggingface.co/Supertone/supertonic-3/resolve/main/";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    // Relative path -> expected size in bytes (sizes from the HF repo listing,
    // used only for progress reporting)
    private static readonly (string Path, long Size)[] RequiredFiles =
    [
        ("onnx/duration_predictor.onnx", 3_700_147),
        ("onnx/text_encoder.onnx", 36_416_150),
        ("onnx/vector_estimator.onnx", 256_534_781),
        ("onnx/vocoder.onnx", 101_424_195),
        ("onnx/tts.json", 8_253),
        ("onnx/unicode_indexer.json", 277_676),
        ("voice_styles/M1.json", 291_748),
        ("voice_styles/M2.json", 292_055),
        ("voice_styles/M3.json", 290_198),
        ("voice_styles/M4.json", 291_522),
        ("voice_styles/M5.json", 291_469),
        ("voice_styles/F1.json", 292_046),
        ("voice_styles/F2.json", 292_423),
        ("voice_styles/F3.json", 290_794),
        ("voice_styles/F4.json", 291_808),
        ("voice_styles/F5.json", 291_479),
    ];

    public static readonly string[] DefaultVoices =
        ["M1", "M2", "M3", "M4", "M5", "F1", "F2", "F3", "F4", "F5"];

    private readonly string _assetsDir;

    public string OnnxDir => Path.Combine(_assetsDir, "onnx");
    public string VoiceStylesDir => Path.Combine(_assetsDir, "voice_styles");

    public SupertonicModelManager(string? baseDir = null)
    {
        var root = baseDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HearMe");
        _assetsDir = Path.Combine(root, "supertonic");
    }

    public bool IsInstalled() =>
        RequiredFiles.All(f => File.Exists(Path.Combine(_assetsDir, f.Path)));

    public string[] GetInstalledVoiceStyles()
    {
        if (!Directory.Exists(VoiceStylesDir)) return [];
        return Directory.GetFiles(VoiceStylesDir, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => !string.IsNullOrEmpty(n))
            .Select(n => n!)
            .OrderBy(n => n)
            .ToArray();
    }

    public string GetVoiceStylePath(string voiceName)
    {
        var path = Path.Combine(VoiceStylesDir, voiceName + ".json");
        if (!File.Exists(path))
            throw new FileNotFoundException($"Supertonic voice style '{voiceName}' not found", path);
        return path;
    }

    public async Task EnsureDownloaded(Action<string>? onProgress = null, CancellationToken ct = default)
    {
        var missing = RequiredFiles
            .Where(f => !File.Exists(Path.Combine(_assetsDir, f.Path)))
            .ToArray();
        if (missing.Length == 0) return;

        long totalBytes = missing.Sum(f => f.Size);
        long doneBytes = 0;

        foreach (var (relPath, size) in missing)
        {
            var target = Path.Combine(_assetsDir, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            var fileName = Path.GetFileName(relPath);
            await DownloadFile(BaseUrl + relPath, target, written =>
            {
                var pct = (doneBytes + written) / (double)totalBytes;
                onProgress?.Invoke($"Downloading Supertonic model: {fileName} ({pct:P0} of ~{totalBytes / 1024 / 1024}MB)");
            }, ct);

            doneBytes += size;
        }

        onProgress?.Invoke("Supertonic model ready.");
    }

    private static async Task DownloadFile(string url, string target, Action<long> onBytes, CancellationToken ct)
    {
        // Download to a temp file and move into place so an interrupted
        // download never leaves a truncated file that passes IsInstalled
        var tmp = target + ".tmp";
        try
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            await using (var source = await response.Content.ReadAsStreamAsync(ct))
            await using (var dest = File.Create(tmp))
            {
                var buffer = new byte[81920];
                long written = 0, lastReport = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await dest.WriteAsync(buffer.AsMemory(0, read), ct);
                    written += read;
                    if (written - lastReport > 1_000_000)
                    {
                        lastReport = written;
                        onBytes(written);
                    }
                }
            }

            File.Move(tmp, target, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }
}
