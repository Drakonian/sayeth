namespace Sayeth.Games.Fallout1;

/// <summary>
/// Polls Fallout 1's fixed reply buffer and reports each newly-displayed line.
/// The buffer holds the current on-screen NPC reply and only changes when a new
/// line is rendered, so change-detection alone identifies fresh speech — no
/// region scan and no fragment filtering (contrast the Morrowind watcher, where
/// every loaded ESM string is resident).
///
/// The line resident at attach is the baseline (already on screen); it primes
/// the tracker and is not spoken. A game restart re-primes via
/// <see cref="FalloutMemoryReader.AttachId"/>.
/// </summary>
public sealed class FalloutDialogWatcher : IDisposable
{
    private readonly FalloutMemoryReader _reader;
    private readonly FalloutDialogTracker _tracker = new();
    private readonly Action<string, int?> _onLine;
    private readonly int _pollIntervalMs;
    private Timer? _timer;
    private int _polling;
    private int _lastAttachId;
    private bool _disposed;

    /// <param name="onLine">Receives each line and its speaker's prototype id, when known.</param>
    public FalloutDialogWatcher(Action<string, int?> onLine, Fallout1Config config, int pollIntervalMs = 120)
    {
        _onLine = onLine;
        _reader = new FalloutMemoryReader(config.ProcessNames, config.Builds);
        _reader.OnStatus = msg => OnStatus?.Invoke(msg);
        _pollIntervalMs = pollIntervalMs;
    }

    public Action<string>? OnStatus { get; set; }

    /// <summary>Read-loop diagnostics; the poll runs on a timer thread and must never throw.</summary>
    public Action<Exception>? OnError { get; set; }

    public void Start() =>
        _timer = new Timer(_ => Poll(), null, _pollIntervalMs, _pollIntervalMs);

    public void Stop()
    {
        var timer = _timer;
        _timer = null;
        if (timer != null)
        {
            // Wait for any in-flight poll so the handle isn't closed under a read
            using var drained = new ManualResetEvent(false);
            if (timer.Dispose(drained))
                drained.WaitOne(TimeSpan.FromSeconds(5));
        }
    }

    private void Poll()
    {
        // A slow read shouldn't let ticks pile up onto the same reader
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            var raw = _reader.ReadCurrentReply();
            if (raw == null) return;

            // Fresh attach (first time, or after a game restart): baseline what's
            // already on screen instead of speaking it
            if (_reader.AttachId != _lastAttachId)
            {
                _lastAttachId = _reader.AttachId;
                _tracker.Prime(raw);
                OnStatus?.Invoke("Attached to Fallout; watching dialogue.");
                return;
            }

            if (_tracker.TryAccept(raw, out var line))
                _onLine(line, _reader.ReadSpeakerPrototype());
        }
        catch (Exception ex)
        {
            OnError?.Invoke(ex);
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _reader.Dispose();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}
