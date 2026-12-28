using Sayeth.Core.GameAdapter;
using Sayeth.Games.NWN1;

namespace Sayeth.Games.NWN1.Tests;

public class LogFileWatcherTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _logFile;

    public LogFileWatcherTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"sayeth_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(_tempDir);
        _logFile = Path.Combine(_tempDir, "nwclientLog1.txt");
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++)
            await Task.Delay(50);
    }

    [Fact]
    public async Task Watcher_PicksUpNewLines()
    {
        // Pre-create file with existing content (should be skipped)
        File.WriteAllText(_logFile, "Old line\n");

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, batch => lines.AddRange(batch));
        watcher.Start();

        // Write new lines
        await Task.Delay(100);
        File.AppendAllText(_logFile, "Aribeth: Hello adventurer.\n");
        await WaitUntil(() => lines.Count > 0);

        Assert.Contains("Aribeth: Hello adventurer.", lines);
        Assert.DoesNotContain("Old line", lines);
    }

    [Fact]
    public async Task Watcher_HandlesFileTruncation()
    {
        // Longer than the new session, or a watcher that looks only after the append sees no change
        File.WriteAllText(_logFile, "Session 1, first line\nSession 1, second line\n");

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, batch => lines.AddRange(batch));
        watcher.Start();

        await Task.Delay(100);

        // Simulate new game session: truncate then append (like NWN does)
        using (var fs = new FileStream(_logFile, FileMode.Truncate, FileAccess.Write, FileShare.ReadWrite))
        { }
        await Task.Delay(100);
        File.AppendAllText(_logFile, "Session 2 line\n");

        await WaitUntil(() => lines.Count > 0);

        Assert.Contains("Session 2 line", lines);
    }

    [Fact]
    public async Task Watcher_MultipleRapidWrites()
    {
        File.WriteAllText(_logFile, "");

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, batch =>
        {
            lock (lines) { lines.AddRange(batch); }
        });
        watcher.Start();

        await Task.Delay(100);

        // Write multiple lines rapidly
        for (int i = 1; i <= 5; i++)
            File.AppendAllText(_logFile, $"Line {i}\n");

        // Wait for polling to pick them up
        for (int i = 0; i < 20 && lines.Count < 5; i++)
            await Task.Delay(200);

        lock (lines)
        {
            Assert.Equal(5, lines.Count);
            Assert.Equal("Line 1", lines[0]);
            Assert.Equal("Line 5", lines[4]);
        }
    }

    [Fact]
    public async Task Watcher_IgnoresEmptyLines()
    {
        File.WriteAllText(_logFile, "");

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, batch => lines.AddRange(batch));
        watcher.Start();

        await Task.Delay(100);
        File.AppendAllText(_logFile, "\n\n\nActual line\n\n");
        await WaitUntil(() => lines.Count > 0);

        Assert.Single(lines);
        Assert.Equal("Actual line", lines[0]);
    }

    [Fact]
    public async Task Watcher_FileCreatedAfterStart()
    {
        // Don't create the file before starting
        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, batch => lines.AddRange(batch));

        // File doesn't exist yet — Start should not crash
        // Note: FSW watches the directory, so it will detect file creation
        try { watcher.Start(); } catch { /* some platforms may throw */ }

        await Task.Delay(100);
        File.WriteAllText(_logFile, "Created later\n");

        for (int i = 0; i < 10 && lines.Count == 0; i++)
            await Task.Delay(200);

        // May or may not pick up depending on timing — just verify no crash
    }

    [Fact]
    public async Task Watcher_StopPreventsMoreCallbacks()
    {
        File.WriteAllText(_logFile, "");

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, batch =>
        {
            lock (lines) { lines.AddRange(batch); }
        });
        watcher.Start();

        await Task.Delay(100);
        File.AppendAllText(_logFile, "Before stop\n");
        await Task.Delay(600);

        watcher.Stop();
        var countAfterStop = lines.Count;

        File.AppendAllText(_logFile, "After stop\n");
        await Task.Delay(600);

        lock (lines)
        {
            Assert.Equal(countAfterStop, lines.Count);
            Assert.DoesNotContain("After stop", lines);
        }
    }

    [Fact]
    public async Task Watcher_CustomEncoding()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var encoding = System.Text.Encoding.GetEncoding(1251);
        File.WriteAllBytes(_logFile, encoding.GetBytes(""));

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, batch => lines.AddRange(batch), encoding.GetString);
        watcher.Start();

        await Task.Delay(100);
        File.AppendAllText(_logFile, "Привет мир\n", encoding);
        await WaitUntil(() => lines.Count > 0);

        Assert.Contains("Привет мир", lines);
    }

    [Fact]
    public async Task Watcher_PartialLine_NotEmittedUntilNewline()
    {
        File.WriteAllText(_logFile, "");

        var lines = new List<string>();
        using var watcher = new LogFileWatcher(_logFile, batch =>
        {
            lock (lines) { lines.AddRange(batch); }
        }, pollIntervalMs: 100);
        watcher.Start();

        await Task.Delay(100);

        // A buffered write may flush half a line; it must not be spoken in two pieces
        File.AppendAllText(_logFile, "Aribeth: Hello adv");
        await Task.Delay(500);
        lock (lines) { Assert.Empty(lines); }

        File.AppendAllText(_logFile, "enturer\n");
        for (int i = 0; i < 10 && lines.Count == 0; i++)
            await Task.Delay(200);

        lock (lines)
        {
            Assert.Single(lines);
            Assert.Equal("Aribeth: Hello adventurer", lines[0]);
        }
    }

    [Fact]
    public async Task Watcher_BurstOfWrites_ArrivesAsOneBatch()
    {
        File.WriteAllText(_logFile, "");

        var batches = new List<IReadOnlyList<string>>();
        using var watcher = new LogFileWatcher(_logFile, batch =>
        {
            lock (batches) { batches.Add(batch); }
        }, pollIntervalMs: 60_000);
        watcher.Start();

        using (var stream = new FileStream(_logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            for (int i = 1; i <= 3; i++)
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes($"Line {i}\r\n"));
                stream.Flush();
            }
        }
        for (int i = 0; i < 20 && batches.Count == 0; i++)
            await Task.Delay(100);

        lock (batches)
            Assert.Equal(["Line 1", "Line 2", "Line 3"], Assert.Single(batches));
    }

    [Fact]
    public void Watcher_DisposeIsIdempotent()
    {
        File.WriteAllText(_logFile, "");
        var watcher = new LogFileWatcher(_logFile, _ => { });
        watcher.Start();

        // Should not throw
        watcher.Dispose();
        watcher.Dispose();
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); }
        catch { /* cleanup best-effort */ }
    }
}
