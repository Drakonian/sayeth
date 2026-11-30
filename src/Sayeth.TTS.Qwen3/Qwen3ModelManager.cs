using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;

namespace Sayeth.TTS.Qwen3;

/// <summary>
/// Downloads and locates the Qwen3-TTS GGUF checkpoints under {baseDir}/qwen3,
/// and checks that the qwentts.cpp native runtime shipped with the app is present.
/// </summary>
public sealed class Qwen3ModelManager
{
    private const string Repo = "Serveurperso/Qwen3-TTS-GGUF";
    private const string Revision = "b7ee2e8c7459c3bea99da23e3d178125a7d1713c";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromHours(2) };

    // The revision is part of the folder name so that a future pin bump never
    // reuses a same-sized file from the old revision
    public string ModelsDir { get; }

    public Qwen3ModelManager(string? baseDir = null)
    {
        var root = baseDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sayeth");
        ModelsDir = Path.Combine(root, "qwen3", Revision[..7]);
    }

    public string GetPath(Qwen3ModelFile file) => Path.Combine(ModelsDir, file.Name);

    public bool IsDownloaded(Qwen3Model model) =>
        model.Files.All(f => File.Exists(GetPath(f)) && new FileInfo(GetPath(f)).Length == f.Size);

    // qwen.dll links these two; a CPU backend variant must exist or nothing can run
    private static readonly string[] RequiredNativeFiles = ["qwen.dll", "ggml.dll", "ggml-base.dll"];

    /// <summary>
    /// Whether the qwentts.cpp native runtime next to the app can be loaded;
    /// checked before a multi-GB model download that would be useless without
    /// it. The error is worded for players: what to do, not which DLL failed.
    /// </summary>
    public static bool IsNativeRuntimeAvailable(out string? error)
    {
        var dir = AppContext.BaseDirectory;
        var missing = RequiredNativeFiles.Where(f => !File.Exists(Path.Combine(dir, f))).ToList();
        if (!Directory.EnumerateFiles(dir, "ggml-cpu-*.dll").Any()) missing.Add("ggml-cpu-*.dll");
        if (missing.Count > 0)
        {
            error = $"Qwen3-TTS engine files are missing from the Sayeth folder ({string.Join(", ", missing)}). " +
                    "Reinstall Sayeth; some antivirus tools quarantine new DLLs, so check its quarantine too. " +
                    "(Building from source: run native/build-qwentts.ps1.)";
            return false;
        }

        try
        {
            NativeLibrary.Load(Path.Combine(dir, "qwen.dll"));
            error = null;
            return true;
        }
        catch (BadImageFormatException)
        {
            error = "Qwen3-TTS engine files in the Sayeth folder are damaged. Reinstall Sayeth.";
        }
        catch (DllNotFoundException)
        {
            // The files are all present, so a system dependency is missing —
            // in practice the VC++ runtime, which ONNX Runtime needs as well
            error = "Qwen3-TTS can't start because the Microsoft Visual C++ Redistributable (x64) is missing. " +
                    "Install it from https://aka.ms/vs/17/release/vc_redist.x64.exe, then restart Sayeth.";
        }
        return false;
    }

    public async Task EnsureDownloaded(Qwen3Model model, Action<string>? onProgress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(ModelsDir);
        EnsureDiskSpace(model);

        var totalMb = model.DownloadBytes / 1024 / 1024;
        long doneBytes = 0;
        try
        {
            foreach (var file in model.Files)
            {
                var target = GetPath(file);
                if (!File.Exists(target) || new FileInfo(target).Length != file.Size)
                {
                    await DownloadFile($"https://huggingface.co/{Repo}/resolve/{Revision}/{file.Name}", target, file.Size, written =>
                    {
                        var pct = (doneBytes + written) / (double)model.DownloadBytes;
                        onProgress?.Invoke($"Downloading Qwen3-TTS {model.Key} model: {file.Name} ({pct:P0} of ~{totalMb}MB)");
                    }, ct);
                }
                doneBytes += file.Size;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or HttpIOException
                                   || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new IOException(
                $"Couldn't download the Qwen3-TTS {model.Key} model ({ex.Message}). " +
                "Check your internet connection and try again; the download continues where it stopped.", ex);
        }
    }

    /// <summary>Bytes still to download, counting resumable .part files as already fetched.</summary>
    public long RemainingDownloadBytes(Qwen3Model model) => model.Files.Sum(f =>
    {
        var target = GetPath(f);
        if (File.Exists(target) && new FileInfo(target).Length == f.Size) return 0L;
        var part = target + ".part";
        return f.Size - (File.Exists(part) ? Math.Min(new FileInfo(part).Length, f.Size) : 0);
    });

    private void EnsureDiskSpace(Qwen3Model model)
    {
        var needed = RemainingDownloadBytes(model);
        long free;
        try
        {
            free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(ModelsDir))!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return; // e.g. a network share: let the download itself report a full disk
        }

        // Headroom so a successful download does not leave the disk completely full
        const long headroom = 200L * 1024 * 1024;
        if (free < needed + headroom)
            throw new IOException(
                $"Not enough disk space for the Qwen3-TTS {model.Key} model: it needs {needed / 1e9:F1}GB " +
                $"in {ModelsDir}, but only {free / 1e9:F1}GB is free.");
    }

    private static async Task DownloadFile(string url, string target, long expectedSize, Action<long> onBytes, CancellationToken ct)
    {
        // A .part file survives an interrupted download and is resumed with a
        // Range request: the talker weights are a gigabyte or more
        var part = target + ".part";
        long existing = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (existing > expectedSize)
        {
            File.Delete(part);
            existing = 0;
        }

        if (existing < expectedSize)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            if (existing > 0 && response.StatusCode != HttpStatusCode.PartialContent)
                existing = 0; // server ignored the range: start over

            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var dest = new FileStream(part, existing > 0 ? FileMode.Append : FileMode.Create,
                FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            var buffer = new byte[1 << 16];
            long written = existing, lastReport = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await dest.WriteAsync(buffer.AsMemory(0, read), ct);
                written += read;
                if (written - lastReport > 4_000_000)
                {
                    lastReport = written;
                    onBytes(written);
                }
            }
        }

        var actual = new FileInfo(part).Length;
        if (actual != expectedSize)
            throw new IOException($"Download of {Path.GetFileName(target)} is incomplete ({actual} of {expectedSize} bytes) — retry to resume it");
        File.Move(part, target, overwrite: true);
    }
}
