using System.Text.RegularExpressions;
using GameVoice.Core.GameAdapter;
using GameVoice.Core.TTS;

namespace GameVoice.Games.NWN1;

public partial class Nwn1TextParser
{
    private readonly Nwn1Config _config;
    private readonly Dictionary<string, VoiceType> _voiceMap = new(StringComparer.OrdinalIgnoreCase);

    // [CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:00] Aribeth: Welcome to Neverwinter.
    [GeneratedRegex(@"^\[CHAT WINDOW TEXT\]\s*\[[^\]]+\]\s*(.+)$", RegexOptions.Compiled)]
    private static partial Regex ChatLineRegex();

    // Speaker: Text
    [GeneratedRegex(@"^(.+?):\s+(.+)$", RegexOptions.Compiled)]
    private static partial Regex SpeakerRegex();

    // Player choice: "You chose: I'm here to help."
    [GeneratedRegex(@"^You chose:\s*(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex PlayerChoiceRegex();

    // DM narration: [DM] or lines starting with *
    [GeneratedRegex(@"^\[DM\]\s*(.+)$", RegexOptions.Compiled)]
    private static partial Regex DmNarrationRegex();

    // Action/emote text surrounded by asterisks
    [GeneratedRegex(@"^\*(.+)\*$", RegexOptions.Compiled)]
    private static partial Regex EmoteRegex();

    // Quoted speech segments within dialog text
    [GeneratedRegex(@"""([^""]+)""", RegexOptions.Compiled)]
    private static partial Regex QuotedSpeechRegex();

    // Combat/mechanical lines — built at runtime per language
    private readonly Regex _combatLineRegex;

    private static Regex BuildCombatRegex(string language)
    {
        // English combat patterns (always active — log timestamps/structure are English)
        const string en = @"attacks\s+.+:\s*\*(hit|miss)\*|damages\s+.+:\s*\d+|Initiative Roll\s*:|Saving Throw|: \(\d+\s*[+\-]|Skill\s*:|Cast Spell|Counterspell|: Immune|: Resisted|You cannot damage";
        // Russian combat patterns
        const string ru = @"атакует\s+.+:\s*\*(попадание|промах)\*|наносит\s+.+урон|Бросок инициативы|Спасбросок|Навык\s*:|Заклинание|: Иммунитет|: Сопротивление|Вы не можете нанести урон|урон.*\(\d+|Проверка навыка";
        // Ukrainian combat patterns
        const string uk = @"атакує\s+.+:\s*\*(влучення|промах)\*|завдає\s+.+шкод|Кидок ініціативи|Рятівний кидок|Навичка\s*:|Закляття|: Імунітет|: Опір|Ви не можете завдати шкод|шкод.*\(\d+|Перевірка навички";

        var pattern = language switch
        {
            "ru" => $"({en})|({ru})",
            "uk" => $"({en})|({uk})",
            _ => en
        };
        return new Regex(pattern, RegexOptions.IgnoreCase);
    }

    public Nwn1TextParser(Nwn1Config config, Dictionary<string, VoiceType>? voiceMap = null)
    {
        _config = config;
        _combatLineRegex = BuildCombatRegex(config.Language);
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

        // Extract the content after the timestamp
        var chatMatch = ChatLineRegex().Match(rawLine);
        var content = chatMatch.Success ? chatMatch.Groups[1].Value.Trim() : rawLine.Trim();

        if (string.IsNullOrWhiteSpace(content))
            return null;

        // Check ignored prefixes
        foreach (var prefix in _config.IgnoredPrefixes)
        {
            if (content.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return null;
        }

        // Filter combat/mechanical lines
        if (_combatLineRegex.IsMatch(content))
            return null;

        // Player choice
        var playerMatch = PlayerChoiceRegex().Match(content);
        if (playerMatch.Success)
        {
            if (!_config.ReadPlayerChoices)
                return null;

            return new TextEvent
            {
                Text = playerMatch.Groups[1].Value,
                Type = TextEventType.Dialog,
                SuggestedVoice = VoiceType.Protagonist
            };
        }

        // DM narration
        var dmMatch = DmNarrationRegex().Match(content);
        if (dmMatch.Success)
        {
            return new TextEvent
            {
                Text = dmMatch.Groups[1].Value,
                Type = TextEventType.Narration,
                SuggestedVoice = VoiceType.Narrator
            };
        }

        // Emote/action text
        var emoteMatch = EmoteRegex().Match(content);
        if (emoteMatch.Success)
        {
            return new TextEvent
            {
                Text = emoteMatch.Groups[1].Value,
                Type = TextEventType.Bark,
                SuggestedVoice = VoiceType.Narrator
            };
        }

        // Speaker: dialog
        var speakerMatch = SpeakerRegex().Match(content);
        if (speakerMatch.Success)
        {
            var speaker = speakerMatch.Groups[1].Value.Trim();
            var text = speakerMatch.Groups[2].Value.Trim();
            var voiceType = GuessVoiceType(speaker);
            var segments = SplitSegments(text, voiceType);

            return new TextEvent
            {
                Text = text,
                Type = TextEventType.Dialog,
                SuggestedVoice = voiceType,
                Segments = segments.Count > 1 ? segments : null
            };
        }

        // Unstructured text - treat as system/UI if configured
        if (!_config.ReadSystemMessages)
            return null;

        return new TextEvent
        {
            Text = content,
            Type = TextEventType.System,
            SuggestedVoice = VoiceType.Narrator
        };
    }

    /// <summary>
    /// Splits dialog text into segments: quoted text uses the character voice,
    /// unquoted text uses the narrator voice.
    /// Example: "I know" she smiles "so what?" → 3 segments
    /// </summary>
    public static List<TextSegment> SplitSegments(string text, VoiceType characterVoice)
    {
        var segments = new List<TextSegment>();
        var matches = QuotedSpeechRegex().Matches(text);

        if (matches.Count == 0)
            return [new TextSegment(text, characterVoice)];

        int pos = 0;
        foreach (Match match in matches)
        {
            // Unquoted text before this match → narrator
            if (match.Index > pos)
            {
                var narration = text[pos..match.Index].Trim();
                if (narration.Length > 0)
                    segments.Add(new TextSegment(narration, VoiceType.Narrator));
            }

            // Quoted text → character voice
            segments.Add(new TextSegment(match.Groups[1].Value, characterVoice));
            pos = match.Index + match.Length;
        }

        // Trailing unquoted text → narrator
        if (pos < text.Length)
        {
            var trailing = text[pos..].Trim();
            if (trailing.Length > 0)
                segments.Add(new TextSegment(trailing, VoiceType.Narrator));
        }

        return segments;
    }

    private VoiceType GuessVoiceType(string speaker)
    {
        if (_voiceMap.TryGetValue(speaker, out var voiceType))
            return voiceType;

        return VoiceType.Male;
    }
}
