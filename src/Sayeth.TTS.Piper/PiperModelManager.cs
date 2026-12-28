using System.IO.Compression;
using PiperSharp;
using PiperSharp.Models;

namespace Sayeth.TTS.Piper;

public class PiperModelManager
{
    private readonly string _modelsDir;
    private readonly string _piperDir;

    public string PiperExePath => Path.Combine(_piperDir, "piper", "piper.exe");
    public string PiperWorkingDir => Path.Combine(_piperDir, "piper");

    public PiperModelManager(string? baseDir = null)
    {
        var root = baseDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sayeth");
        _modelsDir = Path.Combine(root, "models");
        _piperDir = root;
        Directory.CreateDirectory(_modelsDir);
    }

    public bool IsPiperInstalled() => File.Exists(PiperExePath);

    public async Task EnsurePiperInstalled()
    {
        if (IsPiperInstalled()) return;
        await using var download = await PiperDownloader.DownloadPiper();
        // Opening the archive reads the whole download, which would freeze a UI caller
        await Task.Run(() => Unpack(download));
        if (!IsPiperInstalled())
            throw new InvalidOperationException(
                "piper.exe disappeared right after it was unpacked. Your antivirus may have removed it; " +
                "check its quarantine, then try again.");
    }

    /// <summary>Replaces files that an interrupted installation left behind.</summary>
    internal void Unpack(Stream download)
    {
        using var archive = new ZipArchive(download);
        // piper.exe goes last, because Piper counts as installed once it exists
        foreach (var file in archive.Entries.Where(e => e.Name.Length > 0).OrderBy(e => e.Name == "piper.exe"))
        {
            var target = Path.Combine(_piperDir, file.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            file.ExtractToFile(target, overwrite: true);
        }
    }

    public async Task<Dictionary<string, VoiceModel>> GetAvailableModels()
    {
        return await PiperDownloader.GetHuggingFaceModelList() ?? new();
    }

    public string[] GetInstalledModels()
    {
        if (!Directory.Exists(_modelsDir)) return [];

        // PiperSharp nests: models/{key}/{key}/model.json
        return Directory.GetDirectories(_modelsDir)
            .Where(d => FindModelJson(d) != null)
            .Select(Path.GetFileName)
            .Where(n => n != null)
            .Select(n => n!)
            .ToArray();
    }

    public async Task<VoiceModel> DownloadModel(string modelKey)
    {
        var model = await PiperDownloader.GetModelByKey(modelKey)
            ?? throw new InvalidOperationException($"Model '{modelKey}' not found on HuggingFace");
        var modelDir = Path.Combine(_modelsDir, modelKey);
        Directory.CreateDirectory(modelDir);
        return await model.DownloadModel(modelDir);
    }

    public async Task<VoiceModel> LoadModel(string modelKey)
    {
        var innerDir = FindModelFolder(modelKey)
            ?? throw new InvalidOperationException($"Model '{modelKey}' not found at {Path.Combine(_modelsDir, modelKey)}");
        return await VoiceModel.LoadModel(innerDir);
    }

    /// <summary>Folder of an installed model, or null.</summary>
    public string? FindModelFolder(string modelKey) => FindModelJson(Path.Combine(_modelsDir, modelKey));

    public async Task<VoiceModel> EnsureModel(string modelKey)
    {
        if (FindModelFolder(modelKey) is { } innerDir)
            return await VoiceModel.LoadModel(innerDir);

        return await DownloadModel(modelKey);
    }

    private static string? FindModelJson(string dir)
    {
        // Check dir itself
        if (File.Exists(Path.Combine(dir, "model.json")))
            return dir;

        // Check one level deeper (PiperSharp nesting)
        if (!Directory.Exists(dir)) return null;
        foreach (var sub in Directory.GetDirectories(dir))
        {
            if (File.Exists(Path.Combine(sub, "model.json")))
                return sub;
        }
        return null;
    }
}
