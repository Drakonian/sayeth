using System.Diagnostics;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TextPipeline;
using Sayeth.Core.TTS;

namespace Sayeth.Games.Shadowrun;

public class ShadowrunAdapter : IGameAdapter, IDisposable
{
    private readonly ShadowrunConfig _config;
    private readonly TextPipeline? _textPipeline;
    private readonly SpeakerVoices _voices;
    private ShadowrunDialogWatcher? _watcher;
    private Action<ITextEvent>? _onText;
    private bool _disposed;

    public string GameName => _config.GameName;

    public ShadowrunAdapter(ShadowrunConfig config, TextPipeline? textPipeline = null, Dictionary<string, VoiceType>? voiceMap = null)
    {
        _config = config;
        _textPipeline = textPipeline;
        _voices = new SpeakerVoices(voiceMap);
    }

    public bool CanAttach()
    {
        var processes = Process.GetProcessesByName(_config.ProcessName);
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    public Action<string>? OnStatus { get; set; }

    /// <summary>What keeps the game from being read, for the player to act on; null once it is solved.</summary>
    public Action<string?>? OnProblem { get; set; }

    public void Start(Action<ITextEvent> onText)
    {
        _onText = onText;
        OnStatus?.Invoke($"Waiting for {_config.GameName}...");
        _watcher = new ShadowrunDialogWatcher(_config.ProcessName, OnLines)
        {
            OnStatus = msg => OnStatus?.Invoke(msg),
            OnProblem = msg => OnProblem?.Invoke(msg),
            OnError = ex => OnStatus?.Invoke($"Memory read error: {ex.Message}")
        };
        _watcher.Start();
    }

    public void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
        _onText = null;
    }

    internal void OnLines(IReadOnlyList<ShadowrunLine> lines)
    {
        // Lines that appeared together become one event, so that interrupt mode
        // reads all of them instead of only the last
        var segments = new List<TextSegment>();
        var type = TextEventType.Dialog;
        var speaker = "";
        foreach (var line in lines)
        {
            if (line.Kind == ShadowrunLineKind.PlayerReply && !_config.ReadPlayerChoices) continue;

            // The pipeline runs last: it takes telepathy, <Welcome, child.>, for an HTML tag
            var parts = ShadowrunText.Split(line.Text, VoiceOf(line))
                .Select(part => _textPipeline == null ? part : part with { Text = _textPipeline.Process(part.Text) })
                .Where(part => !string.IsNullOrWhiteSpace(part.Text))
                .ToList();
            if (parts.Count == 0) continue;

            segments.AddRange(parts);
            type = TypeOf(line);
            speaker = line.Speaker?.Name ?? line.Kind.ToString();
        }
        if (segments.Count == 0) return;

        var last = segments[^1].Text;
        OnStatus?.Invoke($"[{speaker}] {last[..Math.Min(last.Length, 50)]}...");

        _onText?.Invoke(new TextEvent
        {
            Text = string.Join(" ", segments.Select(s => s.Text)),
            Type = type,
            SuggestedVoice = segments[^1].VoiceType,
            Segments = segments.Count > 1 ? segments : null
        });
    }

    private VoiceType VoiceOf(ShadowrunLine line) => line switch
    {
        { Kind: ShadowrunLineKind.PlayerReply } => VoiceType.Protagonist,
        { Speaker: { } speaker } => _voices.Resolve(speaker.Name, speaker.Voice),
        _ => VoiceType.Narrator
    };

    private static TextEventType TypeOf(ShadowrunLine line) => line.Kind switch
    {
        ShadowrunLineKind.Remark => TextEventType.Bark,
        ShadowrunLineKind.Narration => TextEventType.Narration,
        _ => TextEventType.Dialog
    };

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
