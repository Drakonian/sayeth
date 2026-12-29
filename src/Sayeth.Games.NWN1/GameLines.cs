using System.Text.RegularExpressions;

namespace Sayeth.Games.NWN1;

/// <summary>
/// What the game's own files tell about a line in the log. The log gives a
/// description under the character's name, just like speech, and campaigns
/// tell them apart differently: Hordes of the Underdark and most premium
/// modules quote speech and leave descriptions plain, while the original
/// campaign and Shadows of Undrentide quote nothing.
/// </summary>
public sealed partial class GameLines
{
    private const ushort ConversationType = 2029;
    private static readonly int[] PauseTexts = [66770, 66773];
    private static readonly int[] LabelTexts = [7166, 8263, 8264, 10468, 10469, 53122, 53138, 53139, 61908, 63253];
    private static readonly int[] CombatTexts =
        [1772, 2384, 8342, 10483, 52961, 52962, 52963, 52969, 52970, 52972, 52973, 53235, 62504, 85574, 86683];
    private static readonly int[] GoldNoticeTexts = [62489, 62490];
    private static readonly int[] PlayerNoticeTexts = [6610, 6611, 6612, 6613];

    // Campaigns that quote speech do so in 62 to 95% of their lines, the others in under 10%
    private const double QuotingShare = 0.6;

    private readonly HashSet<string> _pauseNotices = new(StringComparer.Ordinal) { "PAUSED", "UNPAUSED" };
    private readonly HashSet<string> _labels = new(StringComparer.Ordinal)
    {
        "Loading Screen", "Acquired Item", "Lost Item", "Armor/Shield Applies", "Experience Points Gained", "Experience Points Lost"
    };
    private Regex? _combatMessages;
    private readonly HashSet<string> _goldNotices = new(StringComparer.Ordinal) { "Acquired #GP", "Lost #GP" };
    private readonly HashSet<string> _playerNoticeEndings = new(StringComparer.Ordinal)
    {
        "has joined as a player", "has joined as a game master", "has left as a player", "has left as a game master"
    };
    private readonly HashSet<string> _descriptions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unquoted = new(StringComparer.Ordinal);

    /// <summary>What is known without the game's files.</summary>
    public static GameLines Default { get; } = new();

    [GeneratedRegex(@"</?Start\w*>")]
    private static partial Regex HighlightRegex();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex TagRegex();

    // The result of a skill check: "[Failure] The glyphs seem indecipherable."
    [GeneratedRegex(@"^\s*\[[^\]]*\](?=\s*\S)")]
    private static partial Regex CheckResultRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberRegex();

    private GameLines() { }

    public bool IsPauseNotice(string line) => _pauseNotices.Contains(line);

    /// <summary>
    /// The game logs some notices as if their label said them:
    /// "Loading Screen: Stock up on arrows.", "Lost Item: Rogue Stone".
    /// </summary>
    public bool IsLabel(string speaker) => _labels.Contains(speaker);

    /// <summary>"Door : Damage Resistance absorbs 10 damage"</summary>
    public bool IsCombatMessage(string line) => _combatMessages?.IsMatch(line) == true;

    /// <summary>"Acquired 3035GP"</summary>
    public bool IsGoldNotice(string line) =>
        _goldNotices.Contains(NumberRegex().Replace(line, "#").TrimEnd('.', ' '));

    /// <summary>
    /// "Name has joined as a player." The name can be empty in a single-player game,
    /// and the game adds a full stop of its own to the text.
    /// </summary>
    public bool IsPlayerNotice(string line)
    {
        var text = line.TrimEnd('.', ' ');
        return _playerNoticeEndings.Any(ending => text.EndsWith(ending, StringComparison.Ordinal));
    }

    /// <param name="byCharacter">Whether the speaker is known to be a character, not an object or the player.</param>
    public bool IsDescription(string text, bool byCharacter)
    {
        var line = Normalize(text);
        return _descriptions.Contains(line) || (!byCharacter && _unquoted.Contains(line));
    }

    /// <param name="userDir">The player's "Documents/Neverwinter Nights" folder.</param>
    /// <param name="language">Sayeth language code of the game's text.</param>
    public static GameLines Read(string gameDir, string? userDir, string language, CancellationToken ct = default)
    {
        var campaigns = new List<List<LocalizedText[]>>();

        // Conversations of all campaigns lie together here, so each is judged on its own
        AuroraFiles.ReadBaseGame(gameDir, ConversationType, data => campaigns.Add([ReadConversation(data)]), ct);
        foreach (var archive in AuroraFiles.Modules(gameDir, userDir).Concat(AuroraFiles.Haks(gameDir, userDir)))
        {
            var conversations = new List<LocalizedText[]>();
            AuroraFiles.ReadArchive(archive, [ConversationType], (_, data) => conversations.Add(ReadConversation(data)), ct);
            campaigns.Add(conversations);
        }

        var lines = new GameLines();
        var combatMessages = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fileName in new[] { "dialog.tlk", "dialogf.tlk" })
            AuroraFiles.ReadTextTables(gameDir, userDir, language, fileName, table =>
            {
                foreach (var notice in PauseTexts.Select(table.Text).Where(t => t.Length > 0))
                    lines._pauseNotices.Add(notice.Trim());
                foreach (var label in LabelTexts.Select(i => table.Text(i).Split(':')[0].Trim()).Where(t => t.Length > 0))
                    lines._labels.Add(label);
                combatMessages.UnionWith(CombatTexts.Select(table.Text).Where(HasWords).Select(MessagePattern));
                foreach (var notice in GoldNoticeTexts.Select(table.Text).Where(t => t.Length > 0))
                    lines._goldNotices.Add(TagRegex().Replace(notice, "#").Trim('.', ' '));
                foreach (var ending in PlayerNoticeTexts.Select(i => TagRegex().Replace(table.Text(i), "").Trim('.', ' ')))
                    if (ending.Length > 0)
                        lines._playerNoticeEndings.Add(ending);
                foreach (var campaign in campaigns)
                    lines.AddCampaign(campaign, table);
            }, ct);
        if (combatMessages.Count > 0)
            lines._combatMessages = new Regex(string.Join('|', combatMessages));
        return lines;
    }

    private static bool HasWords(string message) => TagRegex().Replace(message, "").Any(char.IsLetter);

    // The first value is a name. Without a colon in it, speech that quotes such a message doesn't match
    private static string MessagePattern(string message)
    {
        var pattern = TagRegex().Replace(Regex.Escape(message.Trim('.', ' ')), "[^:]*", 1);
        return $@"^{TagRegex().Replace(pattern, ".*")}[. ]*$";
    }

    private static LocalizedText[] ReadConversation(byte[] data)
    {
        var gff = new GffFile(data);
        return gff.List(0, "EntryList").Select(entry => LocalizedText.Read(gff, entry, "Text")).ToArray();
    }

    private void AddCampaign(List<LocalizedText[]> campaign, TextTable table)
    {
        var conversations = campaign
            .Select(c => c.Select(table.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList())
            .ToList();
        if (conversations.Sum(c => c.Count(HasQuote)) <= conversations.Sum(c => c.Count) * QuotingShare) return;

        foreach (var conversation in conversations)
        {
            // Without a single quote it may be an object's description, but
            // also a passer-by's remark that nobody put in quotes
            var lines = conversation.Any(HasQuote) ? _descriptions : _unquoted;
            foreach (var text in conversation.Where(t => !HasQuote(t)))
                foreach (var line in HighlightRegex().Replace(text, "").Split('\n'))
                    // The game puts a name or another value in place of the remaining tags
                    if (!line.Contains('<') && Normalize(line) is { Length: > 0 } normalized)
                        lines.Add(normalized);
        }
    }

    private static bool HasQuote(string text) => text.AsSpan().IndexOfAny(Nwn1TextParser.Quotes) >= 0;

    private static string Normalize(string text) =>
        WhitespaceRegex().Replace(CheckResultRegex().Replace(TagRegex().Replace(text, ""), ""), " ").Trim();
}
