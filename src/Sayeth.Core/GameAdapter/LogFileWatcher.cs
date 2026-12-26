using System.Text;

namespace Sayeth.Core.GameAdapter;

/// <summary>
/// Tails a log file. Lines found by one read are delivered as one batch, so
/// that a consumer that interrupts speech can treat them as a single
/// utterance instead of cutting off all but the last.
/// </summary>
public class LogFileWatcher : IDisposable
{
    // Lets a burst of separate writes settle into one batch
    private const int WriteSettleMs = 100;

    private readonly string _filePath;
    private readonly Action<IReadOnlyList<string>> _onNewLines;
    private readonly Func<byte[], string> _decodeLine;
    private readonly int _pollIntervalMs;
    private FileSystemWatcher? _fsWatcher;
    private Timer? _pollTimer;
    private int _readScheduled;
    private long _lastPosition;
    private readonly object _readLock = new();
    private bool _disposed;

    public LogFileWatcher(string filePath, Action<IReadOnlyList<string>> onNewLines, Func<byte[], string>? decodeLine = null, int pollIntervalMs = 500)
    {
        _filePath = filePath;
        _onNewLines = onNewLines;
        _decodeLine = decodeLine ?? Encoding.UTF8.GetString;
        _pollIntervalMs = pollIntervalMs;
    }

    public void Start()
    {
        // Seek to end of existing file so we only read new lines
        if (File.Exists(_filePath))
        {
            using var fs = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            _lastPosition = fs.Length;
        }

        var dir = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException($"Invalid log file path: {_filePath}");
        var fileName = Path.GetFileName(_filePath);

        // Polling timer as reliable fallback (FSW misses buffered writes)
        _pollTimer = new Timer(_ => ReadNewLines(), null, _pollIntervalMs, _pollIntervalMs);

        // FileSystemWatcher for immediate detection when it works
        _fsWatcher = new FileSystemWatcher(dir, fileName)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true
        };

        _fsWatcher.Changed += OnFileChanged;
        _fsWatcher.Created += OnFileChanged;
    }

    public void Stop()
    {
        var timer = _pollTimer;
        _pollTimer = null;
        if (timer != null)
        {
            // Wait for any in-flight callback so no _onNewLines fires after Stop returns
            using var drained = new ManualResetEvent(false);
            if (timer.Dispose(drained))
                drained.WaitOne(TimeSpan.FromSeconds(5));
        }

        if (_fsWatcher != null)
        {
            _fsWatcher.EnableRaisingEvents = false;
            _fsWatcher.Changed -= OnFileChanged;
            _fsWatcher.Created -= OnFileChanged;
            _fsWatcher.Dispose();
            _fsWatcher = null;
        }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        if (Interlocked.Exchange(ref _readScheduled, 1) == 1) return;
        try { _pollTimer?.Change(WriteSettleMs, _pollIntervalMs); }
        catch (ObjectDisposedException) { }
    }

    private void ReadNewLines()
    {
        Interlocked.Exchange(ref _readScheduled, 0);
        lock (_readLock)
        {
            try
            {
                using var fs = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

                // File was truncated/recreated (new game session)
                if (fs.Length < _lastPosition)
                    _lastPosition = 0;

                if (fs.Length == _lastPosition)
                    return;

                fs.Seek(_lastPosition, SeekOrigin.Begin);
                var buffer = new byte[fs.Length - _lastPosition];
                var read = fs.Read(buffer, 0, buffer.Length);
                if (read <= 0)
                    return;

                // Only consume complete lines. The game may have flushed a partial
                // line; leave it for the next poll so it isn't emitted in two pieces.
                // Safe for UTF-8 and single-byte encodings: 0x0A never appears
                // inside a multi-byte UTF-8 sequence.
                var lastNewline = Array.LastIndexOf(buffer, (byte)'\n', read - 1);
                if (lastNewline < 0)
                    return;

                _lastPosition += lastNewline + 1;

                var lines = new List<string>();
                for (int start = 0; start <= lastNewline;)
                {
                    var end = Array.IndexOf(buffer, (byte)'\n', start);
                    var line = _decodeLine(buffer[start..end]).TrimEnd('\r');
                    if (!string.IsNullOrWhiteSpace(line))
                        lines.Add(line);
                    start = end + 1;
                }
                if (lines.Count > 0)
                    _onNewLines(lines);
            }
            catch (IOException)
            {
                // File may be temporarily locked by the game, will retry on next poll
            }
            catch (UnauthorizedAccessException)
            {
                // File may be delete-pending or ACL-blocked (AV scan, log rotation);
                // an escaped exception on a timer thread would kill the process
            }
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}
