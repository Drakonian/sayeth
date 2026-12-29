using System.Diagnostics;
using System.Text;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.GameData;
using Sayeth.Core.TextPipeline;
using Sayeth.Core.TTS;

namespace Sayeth.Games.NWN1;

public class Nwn1Adapter : IGameAdapter, IDisposable
{
    private readonly Nwn1Config _config;
    private readonly SpeakerVoices _voices;
    private readonly Nwn1TextParser _parser;
    private readonly TextPipeline? _textPipeline;
    private LogFileWatcher? _watcher;
    private GameVoiceLoader<string>? _voiceLoader;
    private Action<ITextEvent>? _onText;
    private bool _disposed;

    public string GameName => "Neverwinter Nights: Enhanced Edition";

    public Action<string>? OnStatus { get; set; }

    public Nwn1Adapter(Nwn1Config config, TextPipeline? textPipeline = null, Dictionary<string, VoiceType>? voiceMap = null)
    {
        _config = config;
        _voices = new SpeakerVoices(voiceMap);
        _parser = new Nwn1TextParser(config, _voices);
        _textPipeline = textPipeline;
    }

    public bool CanAttach() => IsGameRunning();

    public static bool IsGameRunning()
    {
        var processes = Process.GetProcessesByName("nwmain");
        if (processes.Length == 0)
            processes = Process.GetProcessesByName("nwmain-linux");

        foreach (var p in processes) p.Dispose();

        return processes.Length > 0;
    }

    public void Start(Action<ITextEvent> onText)
    {
        _onText = onText;
        var logPath = _config.GetLogFilePath();

        var dir = Path.GetDirectoryName(logPath);
        if (dir != null && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        _watcher = new LogFileWatcher(logPath, OnNewLogLines, CreateDecoder());
        _watcher.Start();

        if (_config.ReadGameFiles)
        {
            // The log folder sits in the player's game folder, next to modules
            var userDir = Path.GetDirectoryName(dir);
            if (userDir != null)
                _parser.UsePlayerCharacters(new PlayerCharacters(userDir, _config.Language, CreateDecoder()));
            _voiceLoader = new GameVoiceLoader<string>(
                () => GameFolder.Find(["nwmain"], "Neverwinter Nights", AuroraCharacters.IsGameFolder),
                (gameDir, ct) =>
                {
                    var voices = AuroraCharacters.Read(gameDir, userDir, _config.Language, ct);
                    _parser.UseGameData(GameLines.Read(gameDir, userDir, _config.Language, ct));
                    return voices;
                },
                _voices.UseGameData,
                msg => OnStatus?.Invoke(msg));
        }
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

    private Func<byte[], string> CreateDecoder()
    {
        if (string.IsNullOrEmpty(_config.LogEncoding) || _config.LogEncoding == "auto")
            return new Nwn1LineDecoder(_config.Language).Decode;

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(_config.LogEncoding).GetString;
    }

    private void OnNewLogLines(IReadOnlyList<string> lines)
    {
        var events = lines.Select(ParseLine).OfType<TextEvent>().ToList();
        if (events.Count == 0) return;
        _onText?.Invoke(events.Count == 1 ? events[0] : Combine(events));
    }

    private TextEvent? ParseLine(string line)
    {
        var textEvent = _parser.Parse(line);
        if (textEvent == null || _textPipeline == null) return textEvent;

        var processed = _textPipeline.Process(textEvent.Text);
        if (string.IsNullOrWhiteSpace(processed)) return null;

        var processedSegments = textEvent.Segments?
            .Select(s => new TextSegment(_textPipeline.Process(s.Text), s.VoiceType))
            .Where(s => !string.IsNullOrWhiteSpace(s.Text))
            .ToList();

        return textEvent with
        {
            Text = processed,
            Segments = processedSegments is { Count: > 1 } ? processedSegments : null
        };
    }

    // Lines logged together are spoken as one sequence; as separate events,
    // interrupt-mode playback would read only the last of them
    private static TextEvent Combine(List<TextEvent> events) => new()
    {
        Text = string.Join(" ", events.Select(e => e.Text)),
        Type = events[^1].Type,
        SuggestedVoice = events[^1].SuggestedVoice,
        Segments = events
            .SelectMany(e => e.Segments ?? [new TextSegment(e.Text, e.SuggestedVoice ?? VoiceType.Narrator)])
            .ToList()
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
