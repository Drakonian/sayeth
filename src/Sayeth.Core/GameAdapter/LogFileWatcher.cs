using System.Text;

namespace Sayeth.Core.GameAdapter;

public class LogFileWatcher : IDisposable
{
    private readonly string _filePath;
    private readonly Action<string> _onNewLine;
    private readonly Encoding _encoding;
    private readonly int _pollIntervalMs;
    private FileSystemWatcher? _fsWatcher;
    private Timer? _pollTimer;
    private long _lastPosition;
    private readonly object _readLock = new();
    private bool _disposed;

    public LogFileWatcher(string filePath, Action<string> onNewLine, Encoding? encoding = null, int pollIntervalMs = 500)
    {
        _filePath = filePath;
        _onNewLine = onNewLine;
        _encoding = encoding ?? Encoding.UTF8;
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

        // FileSystemWatcher for immediate detection when it works
        _fsWatcher = new FileSystemWatcher(dir, fileName)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true
        };

        _fsWatcher.Changed += OnFileChanged;
        _fsWatcher.Created += OnFileChanged;

        // Polling timer as reliable fallback (FSW misses buffered writes)
        _pollTimer = new Timer(_ => ReadNewLines(), null, _pollIntervalMs, _pollIntervalMs);
    }

    public void Stop()
    {
        var timer = _pollTimer;
        _pollTimer = null;
        if (timer != null)
        {
            // Wait for any in-flight callback so no _onNewLine fires after Stop returns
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
        ReadNewLines();
    }

    private void ReadNewLines()
    {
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

                var text = _encoding.GetString(buffer, 0, lastNewline + 1);
                _lastPosition += lastNewline + 1;

                foreach (var rawLine in text.Split('\n'))
                {
                    var line = rawLine.TrimEnd('\r');
                    if (!string.IsNullOrWhiteSpace(line))
                        _onNewLine(line);
                }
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
