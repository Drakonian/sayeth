using System.IO;

namespace Sayeth.App.Tests;

public sealed class LogFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sayeth_log_").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private string Log => Path.Combine(_dir, "sayeth.log");

    [Fact]
    public void RepeatedMessage_IsWrittenOnce()
    {
        using (var log = LogFile.TryOpen(_dir)!)
        {
            log.WriteLine("a");
            log.WriteLine("a");
            log.WriteLine("b");
            log.WriteLine("a");
        }

        Assert.Equal(["a", "b", "a"], File.ReadAllLines(Log).Select(line => line[^1..]));
    }

    [Fact]
    public void Messages_AreOnDiskAtOnce_AndReadableWhileRunning()
    {
        using var log = LogFile.TryOpen(_dir)!;
        log.WriteLine("loading");

        using var reader = new StreamReader(new FileStream(Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        Assert.EndsWith("loading", reader.ReadToEnd().TrimEnd());
    }

    [Fact]
    public void LargeLog_StartsANewFile_AndKeepsTheLastOne()
    {
        File.WriteAllText(Log, new string('x', (int)LogFile.MaxBytes + 1));

        using (var log = LogFile.TryOpen(_dir)!) log.WriteLine("new");

        Assert.Single(File.ReadAllLines(Log));
        Assert.Equal(LogFile.MaxBytes + 1, new FileInfo(Path.Combine(_dir, "sayeth.previous.log")).Length);
    }

    [Fact]
    public void LogThatCannotBeWritten_IsNoError()
    {
        File.WriteAllText(Path.Combine(_dir, "file"), "");

        Assert.Null(LogFile.TryOpen(Path.Combine(_dir, "file")));
    }
}
