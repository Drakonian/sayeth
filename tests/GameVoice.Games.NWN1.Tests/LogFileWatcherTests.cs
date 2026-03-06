using GameVoice.Games.NWN1;

namespace GameVoice.Games.NWN1.Tests;

public class LogFileWatcherTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _logFile;

    public LogFileWatcherTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"gamevoice_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(_tempDir);
        _logFile = Path.Combine(_tempDir, "nwclientLog1.txt");
    }

    [Fact]
    public async Task Watcher_PicksUpNewLines()
    {
        // Pre-create file with existing content (should be skipped)
        File.WriteAllText(_logFile, "Old line\n");

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, line => lines.Add(line));
        watcher.Start();

        // Write new lines
        await Task.Delay(100);
        File.AppendAllText(_logFile, "Aribeth: Hello adventurer.\n");
        await Task.Delay(500);

        Assert.Contains("Aribeth: Hello adventurer.", lines);
        Assert.DoesNotContain("Old line", lines);
    }

    [Fact]
    public async Task Watcher_HandlesFileTruncation()
    {
        File.WriteAllText(_logFile, "Session 1 line\n");

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, line => lines.Add(line));
        watcher.Start();

        await Task.Delay(100);

        // Simulate new game session: truncate then append (like NWN does)
        using (var fs = new FileStream(_logFile, FileMode.Truncate, FileAccess.Write, FileShare.ReadWrite))
        { }
        await Task.Delay(100);
        File.AppendAllText(_logFile, "Session 2 line\n");

        for (int i = 0; i < 10 && !lines.Contains("Session 2 line"); i++)
            await Task.Delay(200);

        Assert.Contains("Session 2 line", lines);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); }
        catch { /* cleanup best-effort */ }
    }
}
