using System.Diagnostics;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.GameData;
using Sayeth.Core.TextPipeline;
using Sayeth.Core.TTS;

namespace Sayeth.Games.Fallout;

public class FalloutAdapter : IGameAdapter, IDisposable
{
    private readonly FalloutConfig _config;
    private readonly TextPipeline? _textPipeline;
    private FalloutDialogWatcher? _watcher;
    private GameVoiceLoader<int>? _voiceLoader;
    private volatile IReadOnlyDictionary<int, VoiceType> _voices = new Dictionary<int, VoiceType>();
    private Action<ITextEvent>? _onText;
    private bool _disposed;

    public string GameName => _config.GameName;

    public FalloutAdapter(FalloutConfig config, TextPipeline? textPipeline = null)
    {
        _config = config;
        _textPipeline = textPipeline;
    }

    public bool CanAttach()
    {
        foreach (var name in _config.ProcessNames)
        {
            var procs = Process.GetProcessesByName(name);
            foreach (var p in procs) p.Dispose();
            if (procs.Length > 0) return true;
        }
        return false;
    }

    public Action<string>? OnStatus { get; set; }

    /// <summary>What keeps the game from being read, for the player to act on; null once it is solved.</summary>
    public Action<string?>? OnProblem { get; set; }

    public void Start(Action<ITextEvent> onText)
    {
        _onText = onText;
        OnStatus?.Invoke($"Waiting for {_config.GameName}...");
        _watcher = new FalloutDialogWatcher(OnLine, _config);
        _watcher.OnStatus = msg => OnStatus?.Invoke(msg);
        _watcher.OnProblem = msg => OnProblem?.Invoke(msg);
        _watcher.OnError = ex => OnStatus?.Invoke($"Memory read error: {ex.Message}");
        _watcher.Start();

        if (_config.SteamFolder is { } steamFolder)
            _voiceLoader = new GameVoiceLoader<int>(
                () => GameFolder.Find(_config.ProcessNames, steamFolder, FalloutCharacters.IsGameFolder),
                FalloutCharacters.Read,
                UseVoices,
                msg => OnStatus?.Invoke(msg));
    }

    public void Stop()
    {
        _watcher?.Stop();
        _watcher?.Dispose();
        _watcher = null;
        _voiceLoader?.Dispose();
        _voiceLoader = null;
        _onText = null;
    }

    internal void UseVoices(IReadOnlyDictionary<int, VoiceType> voices) => _voices = voices;

    internal void OnLine(string raw, int? speakerPrototype = null)
    {
        var processed = _textPipeline != null ? _textPipeline.Process(raw) : raw;
        if (string.IsNullOrWhiteSpace(processed)) return;

        OnStatus?.Invoke(processed[..Math.Min(processed.Length, 60)] + (processed.Length > 60 ? "..." : ""));

        _onText?.Invoke(new TextEvent
        {
            Text = processed,
            Type = TextEventType.Dialog,
            SuggestedVoice = speakerPrototype is { } id && _voices.TryGetValue(id, out var voice)
                ? voice
                : _config.DialogueVoice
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
