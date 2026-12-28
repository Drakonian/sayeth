using Sayeth.Core.GameAdapter;

namespace Sayeth.Games.Shadowrun;

/// <summary>
/// Polls the running game and reports the lines it displays. Lines already on
/// screen when Sayeth attaches are not reported.
/// </summary>
internal sealed class ShadowrunDialogWatcher : IDisposable
{
    private readonly GameProcess _process;
    private readonly Action<IReadOnlyList<ShadowrunLine>> _onLines;
    private readonly int _pollIntervalMs;
    private ShadowrunDialogReader? _reader;
    private Timer? _timer;
    private int _polling;
    private int _lastAttachId;

    public ShadowrunDialogWatcher(string processName, Action<IReadOnlyList<ShadowrunLine>> onLines, int pollIntervalMs = 50)
    {
        _process = new GameProcess(processName, MonoReader.ImageBase) { OnProblem = msg => OnProblem?.Invoke(msg) };
        _onLines = onLines;
        _pollIntervalMs = pollIntervalMs;
    }

    public Action<string>? OnStatus { get; set; }

    /// <summary>What keeps the game from being read, for the player to act on; null once it is solved.</summary>
    public Action<string?>? OnProblem { get; set; }

    /// <summary>The poll runs on a timer thread and must never throw.</summary>
    public Action<Exception>? OnError { get; set; }

    public void Start() =>
        _timer = new Timer(_ => Poll(), null, _pollIntervalMs, _pollIntervalMs);

    private void Poll()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            if (!_process.EnsureAttached()) return;
            if (_process.AttachId != _lastAttachId)
            {
                _lastAttachId = _process.AttachId;
                _reader = MonoReader.IsKnownRuntime(_process.Read) ? new ShadowrunDialogReader(_process.Read) : null;
                OnProblem?.Invoke(_reader != null ? null : "This version of the game is not supported.");
                if (_reader != null) OnStatus?.Invoke("Attached to the game; watching dialogue.");
            }

            var lines = _reader?.TakeNew() ?? [];
            if (lines.Count > 0) _onLines(lines);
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
        if (_timer is not { } timer) return;
        _timer = null;
        // Wait for a poll in progress so the process handle isn't closed under it
        using var drained = new ManualResetEvent(false);
        if (timer.Dispose(drained))
            drained.WaitOne(TimeSpan.FromSeconds(5));
        _process.Dispose();
    }
}
