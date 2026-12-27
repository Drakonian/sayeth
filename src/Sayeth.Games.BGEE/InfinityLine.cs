using System.Text.RegularExpressions;

namespace Sayeth.Games.BGEE;

public enum InfinityLineKind
{
    /// <summary>Combat, casting and status messages.</summary>
    System,
    Dialogue,
    PlayerReply,
    /// <summary>Spoken outside a dialogue: remarks, cutscenes, and the voice sets characters answer orders with.</summary>
    Remark,
    Journal
}

/// <summary>One line the game displayed.</summary>
/// <param name="Speaker">Empty for lines nobody says.</param>
public sealed partial record InfinityLine(string Speaker, string Text, InfinityLineKind Kind)
{
    // The engine colours text by what it is, whatever the language
    private const string MessageColor = "bed7d7";
    private const string TormentDialogueColor = "7da58c";
    private const string SpokenColor = "d7c8a0";
    private const string ScriptedColor = "ffb4b4";
    private const string JournalColor = "96c8ff";

    private const string AfterName = "^-: ";

    // ^0xAARRGGBBName^-: ^0xAARRGGBBText^-, or in Planescape: Torment
    // ^0xAARRGGBBName^- - ^0xAARRGGBBText^-
    [GeneratedRegex(@"\A(?:\^0x[0-9a-f]{8}(?<name>.*?)\^-(?:: | - | ))?\^0x[0-9a-f]{2}(?<color>[0-9a-f]{6})(?<text>.*)\z",
        RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LineRegex();

    [GeneratedRegex(@"\^0x[0-9a-f]{8}|\^-", RegexOptions.IgnoreCase)]
    private static partial Regex MarkupRegex();

    /// <summary>A line of the message log.</summary>
    /// <param name="dialogue">Text of the open dialogue window; empty when there is none.</param>
    /// <param name="wasInDialogue">Whether a dialogue was open just before this line.</param>
    public static InfinityLine? Parse(string raw, string dialogue, bool wasInDialogue) =>
        Parse(raw, color => color switch
        {
            // Dialogue shares its colour with the messages, but opens the dialogue window
            MessageColor when Opens(dialogue, raw) => InfinityLineKind.Dialogue,
            SpokenColor when wasInDialogue => InfinityLineKind.PlayerReply,
            SpokenColor or ScriptedColor => InfinityLineKind.Remark,
            JournalColor => InfinityLineKind.Journal,
            _ => InfinityLineKind.System
        });

    /// <summary>A line of the conversation in Planescape: Torment, which is kept apart from other messages.</summary>
    public static InfinityLine? ParseTorment(string raw) =>
        Parse(raw, color => color switch
        {
            TormentDialogueColor or MessageColor => InfinityLineKind.Dialogue,
            SpokenColor => InfinityLineKind.PlayerReply,
            _ => InfinityLineKind.System
        });

    private static InfinityLine? Parse(string raw, Func<string, InfinityLineKind> kindOf)
    {
        var match = LineRegex().Match(raw);
        if (!match.Success || raw.EndsWith(AfterName, StringComparison.Ordinal)) return null;
        var text = MarkupRegex().Replace(match.Groups["text"].Value, "").Trim();
        return text.Length == 0
            ? null
            : new InfinityLine(match.Groups["name"].Value.Trim().TrimEnd(':'), text,
                kindOf(match.Groups["color"].Value.ToLowerInvariant()));
    }

    /// <summary>
    /// The window starts with the character's line, and messages follow it.
    /// Baldur's Gate puts the name on a line of its own; Icewind Dale doesn't.
    /// </summary>
    private static bool Opens(string dialogue, string raw)
    {
        var nameEnd = raw.IndexOf(AfterName, StringComparison.Ordinal);
        if (nameEnd < 0) return false;
        var window = dialogue.AsSpan().TrimStart();
        return window.StartsWith(raw)
            || window.StartsWith(raw.AsSpan(0, nameEnd))
            && window[nameEnd..].StartsWith("^-\n")
            && window[(nameEnd + 3)..].StartsWith(raw.AsSpan(nameEnd + AfterName.Length));
    }
}
