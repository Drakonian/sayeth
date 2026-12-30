using Sayeth.Core.Downloads;

namespace Sayeth.TTS.Kokoro;

/// <summary>
/// Downloads and locates the Kokoro ONNX model under {baseDir}/kokoro.
/// KokoroSharp's own loader is not used for this because it saves to the
/// current directory, which may be read-only (Program Files) and changes with
/// how the app is started.
/// </summary>
public class KokoroModelManager
{
    private const string FileName = "kokoro.onnx";
    private const string Url = "https://github.com/taylorchu/kokoro-onnx/releases/download/v0.2.0/" + FileName;
    public const long ModelBytes = 325_532_387;
    private const string Sha256 = "7d5df8ecf7d4b1878015a32686053fd0eebe2bc377234608764cc0ef3636a6c5";

    private readonly string _target;
    private readonly string[] _candidates;

    public KokoroModelManager(string? baseDir = null, IEnumerable<string>? legacyDirs = null)
    {
        var root = baseDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sayeth");
        _target = Path.Combine(root, "kokoro", FileName);
        // Earlier versions left the model in these; reuse it instead of downloading again
        legacyDirs ??= [AppContext.BaseDirectory, Environment.CurrentDirectory];
        _candidates = [_target, .. legacyDirs.Select(d => Path.Combine(d, FileName))];
    }

    /// <summary>Path of a complete model file, or null when it still has to be downloaded.</summary>
    public string? FindModel() =>
        _candidates.FirstOrDefault(p => File.Exists(p) && new FileInfo(p).Length == ModelBytes);

    public async Task<string> EnsureDownloaded(Action<string>? onProgress = null, CancellationToken ct = default)
    {
        if (FindModel() is { } existing) return existing;

        Directory.CreateDirectory(Path.GetDirectoryName(_target)!);
        onProgress?.Invoke("Downloading Kokoro model (~320MB on first run)...");
        await ResumableDownload.DownloadAsync(Url, _target, ModelBytes, Sha256,
            written => onProgress?.Invoke($"Downloading Kokoro model: {written / (double)ModelBytes:P0}"), ct);
        return _target;
    }
}
