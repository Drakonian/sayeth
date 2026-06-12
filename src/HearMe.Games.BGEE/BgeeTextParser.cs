using System.Text.RegularExpressions;
using HearMe.Core.GameAdapter;
using HearMe.Core.TTS;

namespace HearMe.Games.BGEE;

public partial class BgeeTextParser
{
    private readonly BgeeConfig _config;
    private readonly Dictionary<string, VoiceType> _voiceMap = new(StringComparer.OrdinalIgnoreCase);

    // Log format: [2026-03-22 12:00:00] [DIALOG] Speaker: Text
    [GeneratedRegex(@"^\[[\d\-\s:]+\]\s*\[(\w+)\]\s*(?:(.+?):\s+)?(.+)$")]
    private static partial Regex LogLineRegex();

    // Combat/mechanical patterns to filter
    [GeneratedRegex(@"has died|damage|attack|THAC0|saving throw|experience|gold piece|Spell disrupted|Rest.*interrupted|Resting|You must be|You cannot|Pickpocket|Disarmed trap|Detected trap|Acquired Item", RegexOptions.IgnoreCase)]
    private static partial Regex CombatLineRegex();

    // Casting/status log format: "Cure Light Wounds : Drakonian" — a short
    // phrase without sentence punctuation, then " : ", then the target
    [GeneratedRegex(@"^[^.!?]{1,40} : \S")]
    private static partial Regex MechanicalColonRegex();

    /// <summary>Combat, casting, and status messages that shouldn't be spoken.</summary>
    public static bool IsMechanicalLine(string speaker, string text)
    {
        if (MechanicalColonRegex().IsMatch(text)) return true;

        // Combat-log lines are terse; long punctuated prose mentioning
        // "attack" or "THAC0" is real dialogue (e.g. the tutor explaining
        // combat mechanics) and must be spoken
        if (text.Length >= 60) return false;

        var full = string.IsNullOrEmpty(speaker) ? text : $"{speaker}: {text}";
        return CombatLineRegex().IsMatch(full);
    }

    public BgeeTextParser(BgeeConfig config, Dictionary<string, VoiceType>? voiceMap = null)
    {
        _config = config;
        if (voiceMap != null)
        {
            foreach (var (name, type) in voiceMap)
                _voiceMap[name] = type;
        }
    }

    public TextEvent? Parse(string rawLine)
    {
        if (string.IsNullOrWhiteSpace(rawLine))
            return null;

        var match = LogLineRegex().Match(rawLine);
        if (!match.Success)
            return null;

        var lineType = match.Groups[1].Value.ToUpperInvariant();
        var speaker = match.Groups[2].Success ? match.Groups[2].Value.Trim() : "";
        var text = match.Groups[3].Value.Trim();

        if (string.IsNullOrWhiteSpace(text))
            return null;

        // Filter combat/mechanical lines (check full content including speaker)
        var fullContent = !string.IsNullOrEmpty(speaker) ? $"{speaker}: {text}" : text;
        if (CombatLineRegex().IsMatch(fullContent))
            return null;

        return lineType switch
        {
            "DIALOG" or "NPC" => new TextEvent
            {
                Text = text,
                Type = TextEventType.Dialog,
                SuggestedVoice = !string.IsNullOrEmpty(speaker) ? GuessVoiceType(speaker) : VoiceType.Narrator
            },
            "REPLY" or "PLAYER" => _config.ReadPlayerChoices
                ? new TextEvent
                {
                    Text = text,
                    Type = TextEventType.Dialog,
                    SuggestedVoice = VoiceType.Protagonist
                }
                : null,
            "JOURNAL" => _config.ReadJournalEntries
                ? new TextEvent
                {
                    Text = text,
                    Type = TextEventType.Journal,
                    SuggestedVoice = VoiceType.Narrator
                }
                : null,
            "NARRATOR" or "NARRATION" => new TextEvent
            {
                Text = text,
                Type = TextEventType.Narration,
                SuggestedVoice = VoiceType.Narrator
            },
            "DISPLAY" => new TextEvent
            {
                Text = text,
                Type = TextEventType.Bark,
                SuggestedVoice = !string.IsNullOrEmpty(speaker) ? GuessVoiceType(speaker) : VoiceType.Narrator
            },
            _ => null
        };
    }

    private VoiceType GuessVoiceType(string speaker)
    {
        if (_voiceMap.TryGetValue(speaker, out var voiceType))
            return voiceType;

        return VoiceType.Male;
    }
}
