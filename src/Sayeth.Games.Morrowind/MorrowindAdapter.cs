using System.Diagnostics;
using System.Text;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TextPipeline;
using Sayeth.Core.TTS;

namespace Sayeth.Games.Morrowind;

public class MorrowindAdapter : IGameAdapter, IDisposable
{
    private readonly MorrowindConfig _config;
    private readonly TextPipeline? _textPipeline;
    private MorrowindDialogWatcher? _watcher;
    private Action<ITextEvent>? _onText;
    private bool _disposed;

    public string GameName => _config.GameName;

    public MorrowindAdapter(MorrowindConfig config, TextPipeline? textPipeline = null)
    {
        _config = config;
        _textPipeline = textPipeline;
    }

    public bool CanAttach()
    {
        var processes = Process.GetProcessesByName("Morrowind");
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    public Action<string>? OnStatus { get; set; }

    /// <summary>What keeps the game from being read, for the player to act on; null once it is solved.</summary>
    public Action<string?>? OnProblem { get; set; }

    public void Start(Action<ITextEvent> onText)
    {
        _onText = onText;
        OnStatus?.Invoke("Waiting for Morrowind process...");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(WindowsCodePage.For(_config.Language));
        _watcher = new MorrowindDialogWatcher(OnDialog, encoding);
        _watcher.OnStatus = msg => OnStatus?.Invoke(msg);
        _watcher.OnProblem = msg => OnProblem?.Invoke(msg);
        _watcher.OnError = ex => OnStatus?.Invoke($"Memory read error: {ex.Message}");
        _watcher.Start();
    }

    public void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
        _onText = null;
    }

    internal void OnDialog(IReadOnlyList<string> lines, VoiceType? speaker = null)
    {
        // Lines surfacing in one poll appeared together; speak them as one
        // sequential utterance so interrupt-mode playback reads all of them
        // instead of only the last
        var voice = speaker ?? _config.DialogueVoice;
        var segments = new List<TextSegment>();
        foreach (var raw in lines)
        {
            var processed = _textPipeline != null ? _textPipeline.Process(raw) : raw;
            if (!string.IsNullOrWhiteSpace(processed))
                segments.Add(new TextSegment(processed, voice));
        }
        if (segments.Count == 0) return;

        var first = segments[0].Text;
        OnStatus?.Invoke($"[{speaker?.ToString() ?? "Unknown speaker"}] " + first[..Math.Min(first.Length, 60)] + (first.Length > 60 ? "..." : ""));

        _onText?.Invoke(new TextEvent
        {
            Text = string.Join(" ", segments.Select(s => s.Text)),
            Type = TextEventType.Dialog,
            SuggestedVoice = segments[^1].VoiceType,
            Segments = segments.Count > 1 ? segments : null
        });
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
