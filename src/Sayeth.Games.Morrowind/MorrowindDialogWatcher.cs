using System.Text;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;

namespace Sayeth.Games.Morrowind;

/// <summary>
/// Polls the game's dialogue window and reports each reply as it appears.
/// Replies already on screen when Sayeth attaches are not reported.
/// </summary>
internal sealed class MorrowindDialogWatcher : IDisposable
{
    private readonly GameProcess _process = new("Morrowind", MorrowindMemory.WorldController);
    private readonly MorrowindDialogReader _reader;
    private readonly Action<IReadOnlyList<string>, VoiceType?> _onReplies;
    private readonly int _pollIntervalMs;
    private MorrowindDialogTracker _tracker = new();
    private Timer? _timer;
    private int _polling;
    private int _lastAttachId;

    /// <param name="onReplies">Receives new replies as speakable text, and the speaker's gender when known.</param>
    public MorrowindDialogWatcher(Action<IReadOnlyList<string>, VoiceType?> onReplies, Encoding encoding, int pollIntervalMs = 100)
    {
        _onReplies = onReplies;
        _pollIntervalMs = pollIntervalMs;
        _reader = new MorrowindDialogReader(new MorrowindMemory((address, buffer, size) => _process.Read(address, buffer, size), encoding));
        _process.OnProblem = msg => OnProblem?.Invoke(msg);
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

            var isFirstLook = _process.AttachId != _lastAttachId;
            if (isFirstLook)
            {
                _lastAttachId = _process.AttachId;
                _tracker = new MorrowindDialogTracker();
                OnProblem?.Invoke(null);
                OnStatus?.Invoke("Attached to Morrowind; watching dialogue.");
            }

            var content = _reader.Read();
            var replies = _tracker.TakeNew(content);
            if (isFirstLook || content == null || replies.Count == 0) return;

            var speaker = _reader.ReadSpeaker(content.Window);
            _onReplies(replies.Select(r => MorrowindDialogText.ToSpeech(r.Text, speaker.Placeholders)).ToList(), speaker.Gender);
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
