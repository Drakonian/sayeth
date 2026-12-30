using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PiperSharp.Models;
using Sayeth.Core.Downloads;

namespace Sayeth.TTS.Piper;

public class PiperModelManager
{
    private const string PiperUrl = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip";
    private const long PiperBytes = 22_477_236;
    private const string PiperSha256 = "f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea";

    // The last revision before most voices were retrained into a format that
    // piper.exe can't read. Don't move it without a newer Piper
    private const string VoicesRevision = "e7229f7d33a10e145e109b886d661984201ac3c4";
    private const string VoicesUrl = $"https://huggingface.co/rhasspy/piper-voices/resolve/{VoicesRevision}/";
    private const long VoiceListBytes = 282_988;
    private const string VoiceListSha256 = "9143e153c358e036dcd95bc8a9e583b64fbbe1191c3c45ab53929363033d183c";

    private static readonly string[] HiddenVoices =
    [
        // Already in the new format
        "bn_BD-google-medium", "en_US-mike-medium", "et_EE-news-medium", "he_IL-saspeech-medium",
        "it_IT-serena-high", "it_IT-serena-medium", "ja_JP-hi_fi_captain-medium", "ko_KR-kss-medium",
        "lt_LT-ingute-medium", "lt_LT-reginute1-medium", "mr_IN-google-medium", "nl_BE-rdh-medium",
        "no_NO-nvcc-medium", "th_TH-tsync2-medium", "ur_PK-aegis_female-medium", "ur_PK-fasih-medium",
        "zh_CN-chaowen-medium", "zh_CN-xiao_ya-medium",
        // Withdrawn by Piper later: the narrator had not agreed to it
        "pl_PL-bass-high"
    ];

    // The list of that revision still describes this voice's previous files
    private const string OutdatedVoice = "en_US-libritts_r-medium";
    private const string OutdatedVoiceFiles =
        """
        {
            "en/en_US/libritts_r/medium/en_US-libritts_r-medium.onnx": { "size_bytes": 78580914, "md5_digest": "bb2c2776cffbfd736c7c497f620c0ca6" },
            "en/en_US/libritts_r/medium/en_US-libritts_r-medium.onnx.json": { "size_bytes": 20123, "md5_digest": "c740db18a0dab11b13ce0292ea1196c6" },
            "en/en_US/libritts_r/medium/MODEL_CARD": { "size_bytes": 279, "md5_digest": "ae42a6ca5f3fdc81690d4fe191b6fdee" }
        }
        """;

    private readonly string _modelsDir;
    private readonly string _piperDir;
    private readonly HttpClient? _http;

    public string PiperExePath => Path.Combine(_piperDir, "piper", "piper.exe");
    public string PiperWorkingDir => Path.Combine(_piperDir, "piper");

    internal string VoiceListPath => Path.Combine(_modelsDir, $"voices-{VoicesRevision[..7]}.json");

    public PiperModelManager(string? baseDir = null, HttpClient? http = null)
    {
        _http = http;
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
        var zip = Path.Combine(_piperDir, "piper.zip");
        await ResumableDownload.DownloadAsync(PiperUrl, zip, PiperBytes, PiperSha256, http: _http);
        await Task.Run(() =>
        {
            using (var download = File.OpenRead(zip)) Unpack(download);
            File.Delete(zip);
        });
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

    /// <summary>The voices piper.exe can use. The list is downloaded once and then kept.</summary>
    public async Task<Dictionary<string, VoiceModel>> GetAvailableModels()
    {
        if (!File.Exists(VoiceListPath))
            await ResumableDownload.DownloadAsync(
                VoicesUrl + "voices.json", VoiceListPath, VoiceListBytes, VoiceListSha256, http: _http);

        await using var list = File.OpenRead(VoiceListPath);
        var voices = await JsonSerializer.DeserializeAsync<Dictionary<string, VoiceModel>>(list) ?? new();
        foreach (var key in HiddenVoices) voices.Remove(key);
        if (voices.TryGetValue(OutdatedVoice, out var outdated))
            outdated.Files = JsonSerializer.Deserialize<Dictionary<string, dynamic>>(OutdatedVoiceFiles)!;
        return voices;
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

    /// <summary>
    /// Installs a voice. For an installed one, replaces the files that differ,
    /// which repairs a voice an earlier version downloaded in the new format.
    /// </summary>
    public async Task<VoiceModel> DownloadModel(string modelKey)
    {
        if (!(await GetAvailableModels()).TryGetValue(modelKey, out var model))
            throw new InvalidOperationException($"Sayeth can't use the Piper voice '{modelKey}'. Click Browse to see the ones it can.");

        var folder = FindModelFolder(modelKey) ?? Path.Combine(_modelsDir, modelKey, modelKey);
        Directory.CreateDirectory(folder);
        foreach (var (path, entry) in model.Files)
        {
            var file = (JsonElement)entry;
            // The only hash Piper publishes for every file
            var md5 = file.GetProperty("md5_digest").GetString()!;
            // piper.exe can't open a file with a letter outside ASCII in its name; only pt_PT-tugão has one
            var target = Path.Combine(folder, Path.GetFileName(path).Replace('ã', 'a'));
            if (File.Exists(target) && await ResumableDownload.HashAsync(target, HashAlgorithmName.MD5) == md5) continue;
            await ResumableDownload.DownloadAsync(VoicesUrl + path, target, file.GetProperty("size_bytes").GetInt64(), md5,
                http: _http, hashAlgorithm: HashAlgorithmName.MD5);
        }

        // Goes last, because a voice counts as installed once it exists
        await File.WriteAllTextAsync(Path.Combine(folder, "model.json"), JsonSerializer.Serialize(model));
        model.ModelLocation = folder;
        return model;
    }

    public async Task<VoiceModel> LoadModel(string modelKey)
    {
        var innerDir = FindModelFolder(modelKey)
            ?? throw new InvalidOperationException($"Model '{modelKey}' not found at {Path.Combine(_modelsDir, modelKey)}");
        return await ReadModel(innerDir);
    }

    /// <summary>Folder of an installed model, or null.</summary>
    public string? FindModelFolder(string modelKey) => FindModelJson(Path.Combine(_modelsDir, modelKey));

    public async Task<VoiceModel> EnsureModel(string modelKey)
    {
        if (FindModelFolder(modelKey) is { } innerDir)
            return await ReadModel(innerDir);

        return await DownloadModel(modelKey);
    }

    // PiperSharp's own VoiceModel.LoadModel leaves model.json open, so the voice couldn't be repaired
    private static async Task<VoiceModel> ReadModel(string folder)
    {
        await using var file = File.OpenRead(Path.Combine(folder, "model.json"));
        var model = await JsonSerializer.DeserializeAsync<VoiceModel>(file)
            ?? throw new InvalidDataException($"model.json in {folder} is empty");
        model.ModelLocation = folder;
        return model;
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
