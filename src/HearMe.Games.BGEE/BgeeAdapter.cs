using System.Diagnostics;
using System.Text.Json;
using HearMe.Core.GameAdapter;
using HearMe.Core.TextPipeline;
using HearMe.Core.TTS;

namespace HearMe.Games.BGEE;

/// <summary>One color-coded line from the BG:EE message window.</summary>
public record BgeeDialogLine(string Speaker, string Text, string TextColor);

public class BgeeAdapter : IGameAdapter, IDisposable
{
    // BG:EE's message-window text colors are semantic and locale-independent:
    // chosen player replies, overhead speech outside dialogues, and journal
    // updates each render in their own color
    public const string PlayerReplyTextColor = "ffd7c8a0";
    public const string OverheadTextColor = "ffffb4b4";
    public const string JournalTextColor = "ff96c8ff";

    private readonly BgeeConfig _config;
    private readonly TextPipeline? _textPipeline;
    private readonly Dictionary<string, VoiceType> _voiceMap = new(StringComparer.OrdinalIgnoreCase);
    private readonly BgeeLineTracker _lineTracker = new();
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
        _watcher = new GameMemoryWatcher(OnBlob);
        _watcher.OnStatus = msg => OnStatus?.Invoke(msg);
        _watcher.OnSessionReset = () => _lineTracker.Reset();
        _watcher.Start();
    }

    public void Stop()
    {
        _watcher?.Stop();
        _watcher?.Dispose();
        _watcher = null;
        _onText = null;
    }

    private void OnBlob(string rawText, bool isBaseline)
    {
        // Blobs are full history copies; the tracker reduces them to the
        // lines whose occurrence we haven't consumed yet. Baseline blobs only
        // record the pre-existing history without speaking it.
        var lines = ParseColorDialog(rawText, name => _voiceMap.ContainsKey(name));
        var newLines = _lineTracker.TakeNew(lines);
        if (isBaseline || newLines.Count == 0) return;

        var segments = new List<TextSegment>();
        var lastType = TextEventType.Dialog;
        foreach (var line in newLines)
        {
            if (BgeeTextParser.IsMechanicalLine(line.Speaker, line.Text)) continue;

            TextEventType type;
            VoiceType voice;
            if (line.TextColor == JournalTextColor)
            {
                if (!_config.ReadJournalEntries) continue;
                type = TextEventType.Journal;
                voice = VoiceType.Narrator;
            }
            else if (IsPlayerLine(line))
            {
                if (!_config.ReadPlayerChoices) continue;
                type = TextEventType.Dialog;
                voice = VoiceType.Protagonist;
            }
            else if (line.TextColor == OverheadTextColor)
            {
                type = TextEventType.Bark;
                voice = SpeakerVoice(line.Speaker);
            }
            else
            {
                type = TextEventType.Dialog;
                voice = SpeakerVoice(line.Speaker);
            }

            var processed = _textPipeline != null ? _textPipeline.Process(line.Text) : line.Text;
            if (string.IsNullOrWhiteSpace(processed)) continue;

            segments.Add(new TextSegment(processed, voice));
            lastType = type;
        }
        if (segments.Count == 0) return;

        // Backstop against pathological bursts — never read a wall of text
        const int maxSegments = 5;
        if (segments.Count > maxSegments)
            segments = segments[^maxSegments..];

        var last = newLines[^1];
        OnStatus?.Invoke($"[{last.Speaker}] {last.Text[..Math.Min(last.Text.Length, 50)]}...");

        var textEvent = new TextEvent
        {
            Text = string.Join(" ", segments.Select(s => s.Text)),
            Type = lastType,
            SuggestedVoice = segments[^1].VoiceType,
            Segments = segments.Count > 1 ? segments : null
        };

        _onText?.Invoke(textEvent);
    }

    private VoiceType SpeakerVoice(string speaker) =>
        !string.IsNullOrEmpty(speaker) && _voiceMap.TryGetValue(speaker, out var vt)
            ? vt
            : VoiceType.Male;

    // The configured character name is authoritative; the reply-color
    // heuristic covers users who haven't set their name (known NPCs
    // occasionally use the reply color for scripted lines, hence the map check)
    private bool IsPlayerLine(BgeeDialogLine line) =>
        line.Speaker.Equals(_config.PlayerName, StringComparison.OrdinalIgnoreCase)
        || (line.TextColor == PlayerReplyTextColor && !_voiceMap.ContainsKey(line.Speaker));

    /// <summary>
    /// Parses BG:EE color-coded dialog (^0xAABBCCDDSpeaker^-: ^0xAABBCCDDText^-)
    /// into ordered lines with their text color. Speaker tokens end with ':' in
    /// the message window; the trailing colon is stripped so voice-map lookups
    /// match. Speaker name colors are per-character, but text colors are
    /// semantic (dialog / player reply / overhead / journal).
    /// </summary>
    public static List<BgeeDialogLine> ParseColorDialog(
        string rawText, Predicate<string>? isKnownSpeaker = null)
    {
        var parts = System.Text.RegularExpressions.Regex.Split(rawText, @"(?=\^0x[0-9a-fA-F]{8})");
        var result = new List<BgeeDialogLine>();
        var speaker = "";
        var speakerDefinite = false;
        var expectText = false;
        var lastColor = "";

        foreach (var part in parts)
        {
            if (string.IsNullOrWhiteSpace(part)) continue;

            var colorMatch = System.Text.RegularExpressions.Regex.Match(part, @"^\^0x([0-9a-fA-F]{8})");
            var color = colorMatch.Success ? colorMatch.Groups[1].Value.ToLowerInvariant() : lastColor;
            lastColor = color;

            var clean = System.Text.RegularExpressions.Regex.Replace(part, @"\^0x[0-9a-fA-F]{8}", "");
            clean = clean.Replace("^-", "").Trim();
            if (string.IsNullOrWhiteSpace(clean)) continue;

            if (clean.EndsWith(':') && clean.Length < 40)
            {
                speaker = clean.TrimEnd(':').Trim();
                speakerDefinite = true;
                expectText = true;
            }
            else if (expectText)
            {
                // The part right after a "Name:" token is that speaker's text,
                // even when it's short and unpunctuated ("Hello there")
                result.Add(new BgeeDialogLine(speaker, clean, color));
                expectText = false;
            }
            else if (clean.Length < 25 && !clean.Contains('.') && !clean.Contains('!') && !clean.Contains('?'))
            {
                // Looks like a colon-less speaker name, but could equally be a
                // short dialog line — remember it tentatively
                speaker = clean;
                speakerDefinite = false;
            }
            else
            {
                result.Add(new BgeeDialogLine(speaker, clean, color));
            }
        }

        // Short unpunctuated dialog ("Hello there") gets misclassified as a
        // tentative speaker; if nothing else was captured and it isn't a known
        // character, treat it as the dialog text rather than dropping it
        if (result.Count == 0 && speaker.Length > 0 && !speakerDefinite
            && (isKnownSpeaker == null || !isKnownSpeaker(speaker)))
        {
            result.Add(new BgeeDialogLine("", speaker, lastColor));
        }

        return result;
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
