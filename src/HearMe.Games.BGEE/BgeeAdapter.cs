using System.Diagnostics;
using System.Text.Json;
using HearMe.Core.GameAdapter;
using HearMe.Core.TextPipeline;
using HearMe.Core.TTS;

namespace HearMe.Games.BGEE;

public class BgeeAdapter : IGameAdapter, IDisposable
{
    private readonly BgeeConfig _config;
    private readonly TextPipeline? _textPipeline;
    private readonly Dictionary<string, VoiceType> _voiceMap = new(StringComparer.OrdinalIgnoreCase);
    private GameMemoryWatcher? _watcher;
    private Action<ITextEvent>? _onText;
    private bool _disposed;

    public string GameName => "Baldur's Gate: Enhanced Edition";

    public BgeeAdapter(BgeeConfig config, TextPipeline? textPipeline = null, Dictionary<string, VoiceType>? voiceMap = null)
    {
        _config = config;
        _textPipeline = textPipeline;
        if (voiceMap != null)
            foreach (var (name, type) in voiceMap)
                _voiceMap[name] = type;
    }

    public static Dictionary<string, VoiceType> LoadVoiceMap(string jsonPath)
    {
        var json = File.ReadAllText(jsonPath);
        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
            ?? throw new InvalidOperationException($"Failed to parse voice map: {jsonPath}");

        var map = new Dictionary<string, VoiceType>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in raw)
        {
            if (Enum.TryParse<VoiceType>(value, ignoreCase: true, out var voiceType))
                map[name] = voiceType;
        }
        return map;
    }

    public bool CanAttach()
    {
        var processes = Process.GetProcessesByName("Baldur");
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    public Action<string>? OnStatus { get; set; }

    public void Start(Action<ITextEvent> onText)
    {
        _onText = onText;

        // Read dialog text directly from BG:EE's process memory
        OnStatus?.Invoke("Waiting for BG:EE process...");
        _watcher = new GameMemoryWatcher(OnNewDialog);
        _watcher.OnStatus = msg => OnStatus?.Invoke(msg);
        _watcher.Start();
    }

    public void Stop()
    {
        _watcher?.Stop();
        _watcher?.Dispose();
        _watcher = null;
        _onText = null;
    }

    private void OnNewDialog(string rawText)
    {
        // BG:EE dialog is color-coded: ^0xAABBCCDDSpeaker^- ^0xAABBCCDDText
        // Split on color codes to get individual dialog lines
        var lines = System.Text.RegularExpressions.Regex.Split(rawText, @"(?=\^0x[0-9a-fA-F]{8})");

        // Only speak the LAST complete dialog exchange (speaker + text)
        // This is the most recent NPC line
        string lastSpeaker = "";
        string lastText = "";

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Remove color code prefix
            var clean = System.Text.RegularExpressions.Regex.Replace(line, @"\^0x[0-9a-fA-F]{8}", "");
            clean = clean.Replace("^-", "").Trim();
            if (string.IsNullOrWhiteSpace(clean)) continue;

            // Check if this looks like a speaker name (short, no punctuation, followed by next color code)
            // or dialog text (longer, actual sentences)
            if (clean.Length < 25 && !clean.Contains('.') && !clean.Contains('!') && !clean.Contains('?'))
            {
                lastSpeaker = clean;
            }
            else
            {
                lastText = clean;
            }
        }

        // Short unpunctuated dialog ("Hello there") gets misclassified as a
        // speaker name; if nothing else was captured and the "speaker" isn't a
        // known character, treat it as the dialog text rather than dropping it
        if (string.IsNullOrWhiteSpace(lastText)
            && !string.IsNullOrWhiteSpace(lastSpeaker)
            && !_voiceMap.ContainsKey(lastSpeaker))
        {
            lastText = lastSpeaker;
            lastSpeaker = "";
        }

        if (string.IsNullOrWhiteSpace(lastText)) return;

        OnStatus?.Invoke($"[{lastSpeaker}] {lastText[..Math.Min(lastText.Length, 50)]}...");

        // Apply text pipeline
        if (_textPipeline != null)
        {
            lastText = _textPipeline.Process(lastText);
            if (string.IsNullOrWhiteSpace(lastText)) return;
        }

        var voiceType = !string.IsNullOrEmpty(lastSpeaker) && _voiceMap.TryGetValue(lastSpeaker, out var vt)
            ? vt
            : VoiceType.Male;

        var textEvent = new TextEvent
        {
            Text = lastText,
            Type = TextEventType.Dialog,
            SuggestedVoice = voiceType
        };

        _onText?.Invoke(textEvent);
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
