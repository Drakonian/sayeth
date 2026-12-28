using System.IO.Compression;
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
}
