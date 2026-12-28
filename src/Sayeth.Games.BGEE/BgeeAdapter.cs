using System.Diagnostics;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.GameData;
using Sayeth.Core.TextPipeline;
using Sayeth.Core.TTS;

namespace Sayeth.Games.BGEE;

public class BgeeAdapter : IGameAdapter, IDisposable
{
    // Backstop against pathological bursts — never read a wall of text
    private const int MaxLines = 5;

    private readonly BgeeConfig _config;
    private readonly TextPipeline? _textPipeline;
    private readonly SpeakerVoices _voices;
    private volatile RecordedTexts _recorded = new();
    private InfinityDialogWatcher? _watcher;
    private GameVoiceLoader<string>? _voiceLoader;
    private Action<ITextEvent>? _onText;
    private bool _disposed;

    public string GameName => _config.GameName;

    public BgeeAdapter(BgeeConfig config, TextPipeline? textPipeline = null, Dictionary<string, VoiceType>? voiceMap = null)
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
        _watcher = new InfinityDialogWatcher(_config.ProcessName,
            (read, lua) => _config.IsTorment ? new TormentDialogReader(read, lua) : new InfinityDialogReader(read, lua),
            OnLines)
        {
            OnStatus = msg => OnStatus?.Invoke(msg),
            OnProblem = msg => OnProblem?.Invoke(msg),
            OnError = ex => OnStatus?.Invoke($"Memory read error: {ex.Message}")
        };
        _watcher.Start();

        if (_config.SteamFolder is { } steamFolder)
            _voiceLoader = new GameVoiceLoader<string>(
                () => GameFolder.Find([_config.ProcessName], steamFolder, InfinityCharacters.IsGameFolder),
                (folder, ct) =>
                {
                    var (voices, recorded) = InfinityCharacters.Read(folder, ct);
                    UseRecordedTexts(recorded);
                    return voices;
                },
                _voices.UseGameData,
                msg => OnStatus?.Invoke(msg));
    }

    public void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
        _voiceLoader?.Dispose();
        _voiceLoader = null;
        _onText = null;
    }

    internal void UseRecordedTexts(RecordedTexts recorded) => _recorded = recorded;

    internal void OnLines(IReadOnlyList<InfinitySpokenLine> lines)
    {
        var spoken = new List<List<TextSegment>>();
        var type = TextEventType.Dialog;
        var speaker = "";
        foreach (var (line, gender) in lines)
        {
            if (Route(line, gender) is not var (lineType, voice)) continue;
            var processed = _textPipeline != null ? _textPipeline.Process(line.Text) : line.Text;
            if (string.IsNullOrWhiteSpace(processed)) continue;

            var parts = _config.IsTorment
                ? TormentText.Split(processed, voice, _config.Language)
                : [new TextSegment(processed, voice)];
            if (parts.Count == 0) continue;

            spoken.Add(parts);
            type = lineType;
            speaker = line.Speaker;
        }
        if (spoken.Count == 0) return;

        var lastLine = string.Join(" ", spoken[^1].Select(s => s.Text));
        OnStatus?.Invoke($"[{speaker}] {lastLine[..Math.Min(lastLine.Length, 50)]}...");
        var segments = spoken.TakeLast(MaxLines).SelectMany(parts => parts).ToList();

        _onText?.Invoke(new TextEvent
        {
            Text = string.Join(" ", segments.Select(s => s.Text)),
            Type = type,
            SuggestedVoice = segments[^1].VoiceType,
            Segments = segments.Count > 1 ? segments : null
        });
    }

    private (TextEventType Type, VoiceType Voice)? Route(InfinityLine line, VoiceType? gender) => line.Kind switch
    {
        InfinityLineKind.Dialogue => (TextEventType.Dialog, Voice(line, gender)),
        InfinityLineKind.PlayerReply when _config.ReadPlayerChoices => (TextEventType.Dialog, VoiceType.Protagonist),
        InfinityLineKind.Journal when _config.ReadJournalEntries => (TextEventType.Journal, VoiceType.Narrator),
        // The game plays these itself, such as "Yes?" on every click on a character
        InfinityLineKind.Remark when !_recorded.Contains(line.Text) => (TextEventType.Bark, Voice(line, gender)),
        _ => null
    };

    private VoiceType Voice(InfinityLine line, VoiceType? gender) =>
        line.Speaker.Length == 0 ? VoiceType.Narrator : _voices.Resolve(line.Speaker, gender);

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
