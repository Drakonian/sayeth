using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Sayeth.TTS.Piper;

namespace Sayeth.Core.Tests;

public sealed class PiperModelManagerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sayeth_piper_").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private static MemoryStream PiperZip()
    {
        var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("piper/");
            foreach (var name in new[] { "piper/piper.exe", "piper/espeak-ng.dll", "piper/espeak-ng-data/en_dict" })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("new");
            }
        }
        zip.Position = 0;
        return zip;
    }

    [Fact]
    public void Unpack_AfterAnInterruptedInstallation_Completes()
    {
        var manager = new PiperModelManager(_dir);
        Directory.CreateDirectory(manager.PiperWorkingDir);
        var leftover = Path.Combine(manager.PiperWorkingDir, "espeak-ng.dll");
        File.WriteAllText(leftover, "half of the old file");

        using (new FileStream(leftover, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => manager.Unpack(PiperZip()));
        Assert.False(manager.IsPiperInstalled());

        manager.Unpack(PiperZip());

        Assert.True(manager.IsPiperInstalled());
        Assert.Equal("new", File.ReadAllText(leftover));
        Assert.True(File.Exists(Path.Combine(manager.PiperWorkingDir, "espeak-ng-data", "en_dict")));
    }
    private const string Voice = "en_US-lessac-medium";
    private static readonly byte[] VoiceBytes = Encoding.UTF8.GetBytes("the voice");

    private sealed class Server(byte[] content) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requested.Add(Path.GetFileName(request.RequestUri!.AbsolutePath));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) });
        }
    }

    private PiperModelManager CreateManager(HttpMessageHandler server, params string[] listedVoices)
    {
        var manager = new PiperModelManager(_dir, new HttpClient(server));
        var md5 = Convert.ToHexStringLower(MD5.HashData(VoiceBytes));
        File.WriteAllText(manager.VoiceListPath, "{" + string.Join(",", listedVoices.Select(v =>
            $$"""
            "{{v}}": { "key": "{{v}}", "files": {
                "some/folder/{{v}}.onnx": { "size_bytes": {{VoiceBytes.Length}}, "md5_digest": "{{md5}}" },
                "some/folder/{{v}}.onnx.json": { "size_bytes": {{VoiceBytes.Length}}, "md5_digest": "{{md5}}" } } }
            """)) + "}");
        return manager;
    }

    [Fact]
    public async Task GetAvailableModels_LeavesOutVoicesThatCannotBeOffered()
    {
        var manager = CreateManager(new Server(VoiceBytes), Voice, "zh_CN-xiao_ya-medium", "pl_PL-bass-high");

        Assert.Equal([Voice], (await manager.GetAvailableModels()).Keys);
    }

    [Fact]
    public async Task DownloadModel_InstallsTheVoice()
    {
        var manager = CreateManager(new Server(VoiceBytes), Voice);

        var model = await manager.DownloadModel(Voice);

        Assert.Equal([Voice], manager.GetInstalledModels());
        Assert.Equal(VoiceBytes, File.ReadAllBytes(Path.Combine(model.ModelLocation!, Voice + ".onnx")));
        Assert.Equal(Voice, (await manager.LoadModel(Voice)).Key);
    }

    [Fact]
    public async Task DownloadModel_WithAnotherFileThanListed_InstallsNothing()
    {
        var manager = CreateManager(new Server(Encoding.UTF8.GetBytes("a forgery")), Voice);

        await Assert.ThrowsAsync<IOException>(() => manager.DownloadModel(Voice));

        Assert.Empty(manager.GetInstalledModels());
    }

    [Fact]
    public async Task DownloadModel_OfAnInstalledVoice_ReplacesOnlyTheFilesThatDiffer()
    {
        var server = new Server(VoiceBytes);
        var manager = CreateManager(server, Voice);
        var folder = (await manager.DownloadModel(Voice)).ModelLocation!;
        File.WriteAllText(Path.Combine(folder, Voice + ".onnx.json"), "settings of a retrained voice");
        await manager.LoadModel(Voice);
        server.Requested.Clear();

        await manager.DownloadModel(Voice);

        Assert.Equal([Voice + ".onnx.json"], server.Requested);
        Assert.Equal(VoiceBytes, File.ReadAllBytes(Path.Combine(folder, Voice + ".onnx.json")));
    }
}
