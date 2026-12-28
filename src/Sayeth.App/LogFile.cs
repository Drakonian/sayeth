using System.Diagnostics;
using System.IO;

namespace Sayeth.App;

/// <summary>Writes everything that is traced to a file the player can send with a bug report.</summary>
internal sealed class LogFile : TraceListener
{
    internal const long MaxBytes = 1_000_000;
    private const string FileName = "sayeth.log";
    private const string PreviousFileName = "sayeth.previous.log";

    private readonly StreamWriter _writer;
    private readonly object _lock = new();
    private string? _lastMessage;

    private LogFile(StreamWriter writer) => _writer = writer;

    public override bool IsThreadSafe => true;

    public static string FolderIn(string dataFolder) => Path.Combine(dataFolder, "logs");

    /// <summary>Null when the file can't be written; Sayeth works without it.</summary>
    public static LogFile? TryOpen(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, FileName);
            if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                File.Move(path, Path.Combine(folder, PreviousFileName), overwrite: true);

            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            // A crash in native code ends the process without a chance to flush
            return new LogFile(new StreamWriter(stream) { AutoFlush = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public override void Write(string? message) => WriteLine(message);

    public override void WriteLine(string? message)
    {
        lock (_lock)
        {
            // A failing memory read repeats its message several times a second
            if (message == _lastMessage) return;
            _lastMessage = message;
            try { _writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}"); }
            catch (IOException) { }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _writer.Dispose();
        base.Dispose(disposing);
    }
}
