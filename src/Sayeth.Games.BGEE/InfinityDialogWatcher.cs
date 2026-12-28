using Sayeth.Core.GameAdapter;

namespace Sayeth.Games.BGEE;

/// <summary>Polls the running game and reports the lines it displays.</summary>
internal sealed class InfinityDialogWatcher : IDisposable
{
    private readonly GameProcess _process;
    private readonly Action<IReadOnlyList<InfinitySpokenLine>> _onLines;
    private readonly int _pollIntervalMs;
    private readonly Func<ReadMemory, long, IInfinityDialogReader> _createReader;
    private IInfinityDialogReader? _reader;
    private Timer? _timer;
    private int _polling;
    private int _lastAttachId;

    /// <param name="createReader">Creates the game's reader from the address of its Lua state.</param>
    public InfinityDialogWatcher(
        string processName, Func<ReadMemory, long, IInfinityDialogReader> createReader,
        Action<IReadOnlyList<InfinitySpokenLine>> onLines, int pollIntervalMs = 100)
    {
        _createReader = createReader;
        _process = new GameProcess(processName, InfinityEngine.ImageBase) { OnProblem = msg => OnProblem?.Invoke(msg) };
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
                _reader = InfinityEngine.FindLuaState(_process.Read) is { } lua
                    ? _createReader(_process.Read, lua)
                    : null;
                OnProblem?.Invoke(_reader != null
                    ? null
                    : "This version of the game is not supported: its dialogue was not found.");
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
