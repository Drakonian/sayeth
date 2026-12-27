using Sayeth.Core.GameAdapter;

namespace Sayeth.Games.BGEE;

/// <summary>Polls the running game and reports the lines added to its message log.</summary>
internal sealed class InfinityDialogWatcher : IDisposable
{
    private readonly GameProcess _process;
    private readonly Action<IReadOnlyList<InfinitySpokenLine>> _onLines;
    private readonly int _pollIntervalMs;
    private InfinityDialogReader? _reader;
    private Timer? _timer;
    private int _polling;
    private int _lastAttachId;

    public InfinityDialogWatcher(string processName, Action<IReadOnlyList<InfinitySpokenLine>> onLines, int pollIntervalMs = 100)
    {
        _process = new GameProcess(processName, InfinityEngine.ImageBase) { OnStatus = msg => OnStatus?.Invoke(msg) };
        _onLines = onLines;
        _pollIntervalMs = pollIntervalMs;
    }

    public Action<string>? OnStatus { get; set; }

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
                _reader = InfinityEngine.FindLuaState(_process.Read) is { } lua
                    ? new InfinityDialogReader(_process.Read, lua)
                    : null;
                OnStatus?.Invoke(_reader != null
                    ? "Attached to the game; watching dialogue."
                    : "This version of the game is not supported: its message log was not found.");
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
