using System.Text.RegularExpressions;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;

namespace Sayeth.Games.NWN1;

public partial class Nwn1TextParser
{
    private readonly Nwn1Config _config;
    private readonly SpeakerVoices _voices;
    private volatile GameLines _gameLines = GameLines.Default;
    private volatile PlayerCharacters? _playerCharacters;

    internal const string Quotes = "\"“”„";

    // [CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:00] Aribeth: Welcome to Neverwinter.
    [GeneratedRegex(@"^\[CHAT WINDOW TEXT\]\s*\[[^\]]+\]\s*(.+)$")]
    private static partial Regex ChatLineRegex();

    // What the log adds itself when it is opened and a game is loaded:
    // [Sun Mar 06 12:00:00] Max Players: 6
    [GeneratedRegex(@"^(\[[^\]]*\d{2}:\d{2}:\d{2}[^\]]*\]|Messages for: |-+$)")]
    private static partial Regex LogOwnLineRegex();

    // Speaker: Text
    [GeneratedRegex(@"^(.+?):\s+(.+)$")]
    private static partial Regex SpeakerRegex();

    // Player choice: "You chose: I'm here to help."
    [GeneratedRegex(@"^You chose:\s*(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex PlayerChoiceRegex();

    // DM narration: [DM] or lines starting with *
    [GeneratedRegex(@"^\[DM\]\s*(.+)$")]
    private static partial Regex DmNarrationRegex();

    // Action/emote text surrounded by asterisks
    [GeneratedRegex(@"^\*(.+)\*$")]
    private static partial Regex EmoteRegex();

    // Quoted speech segments within dialog text
    [GeneratedRegex($"[{Quotes}]([^{Quotes}]+)[{Quotes}]")]
    private static partial Regex QuotedSpeechRegex();

    // Combat/mechanical lines — built at runtime per language
    private readonly Regex _combatLineRegex;

    private static Regex BuildCombatRegex(string language)
    {
        // English combat patterns (always active — log timestamps/structure are English)
        const string en = @"attacks\s+.+:\s*\*(hit|miss)\*|damages\s+.+:\s*\d+|Initiative Roll\s*:|Saving Throw|: \(\d+\s*[+\-]|Skill\s*:|Cast Spell|Counterspell|: Immune|: Resisted|You cannot damage|Acquired Item:| : Damage \w+ absorbs \d+";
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
        : this(config, new SpeakerVoices(voiceMap)) { }

    public Nwn1TextParser(Nwn1Config config, SpeakerVoices voices)
    {
        _config = config;
        _combatLineRegex = BuildCombatRegex(config.Language);
        _voices = voices;
    }

    public void UseGameData(GameLines lines) => _gameLines = lines;

    public void UsePlayerCharacters(PlayerCharacters characters) => _playerCharacters = characters;

    public TextEvent? Parse(string rawLine)
    {
        if (string.IsNullOrWhiteSpace(rawLine))
            return null;

        // Extract the content after the timestamp
        var chatMatch = ChatLineRegex().Match(rawLine);
        var content = chatMatch.Success ? chatMatch.Groups[1].Value.Trim() : rawLine.Trim();

        if (string.IsNullOrWhiteSpace(content))
            return null;

        if (!chatMatch.Success && LogOwnLineRegex().IsMatch(content))
            return null;

        // Check ignored prefixes
        foreach (var prefix in _config.IgnoredPrefixes)
        {
            if (content.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return null;
        }

        // Filter combat/mechanical lines
        if (_combatLineRegex.IsMatch(content) || _gameLines.IsCombatMessage(content) || _gameLines.IsPauseNotice(content))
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
            if (_gameLines.IsLabel(speaker))
                return null;

            var isCharacter = _voices.IsCharacter(speaker);
            var isPlayer = !isCharacter && _playerCharacters?.Contains(speaker) == true;
            if (isPlayer && !_config.ReadPlayerChoices)
                return null;

            if (!isPlayer && _gameLines.IsDescription(text, isCharacter))
            {
                return new TextEvent
                {
                    Text = text,
                    Type = TextEventType.Narration,
                    SuggestedVoice = VoiceType.Narrator
                };
            }

            var voiceType = isPlayer ? VoiceType.Protagonist : _voices.Resolve(speaker);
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
        if (!_config.ReadSystemMessages || _gameLines.IsPlayerNotice(content) || _gameLines.IsGoldNotice(content))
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
    public static List<TextSegment> SplitSegments(string text, VoiceType characterVoice) =>
        QuotedSpeechRegex().IsMatch(text)
            ? MarkedText.Split(text, QuotedSpeechRegex(), inside: characterVoice, outside: VoiceType.Narrator)
            : [new TextSegment(text, characterVoice)];
}
