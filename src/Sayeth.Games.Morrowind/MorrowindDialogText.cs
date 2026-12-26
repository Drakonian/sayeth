using System.Text.RegularExpressions;

namespace Sayeth.Games.Morrowind;

/// <summary>Turns a raw reply into speakable text.</summary>
internal static partial class MorrowindDialogText
{
    [GeneratedRegex(@"%([A-Za-z]+)")]
    private static partial Regex PlaceholderRegex();

    // Longest first, so that "%PCRaces" is the race plus "s"
    private static readonly string[] KnownPlaceholders =
        [.. new[] { "pcname", "pcrace", "pcclass", "pcrank", "nextpcrank", "pcnextrank", "name", "race", "class", "rank", "faction" }
            .OrderByDescending(p => p.Length)];

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\s+(?=[,.!?;:])")]
    private static partial Regex SpaceBeforePunctuationRegex();

    [GeneratedRegex(@",(?=[,.!?;:])")]
    private static partial Regex OrphanedCommaRegex();

    /// <summary>
    /// Removes the "@topic#" link markup and fills in placeholders. One whose
    /// value is unknown is left out: "Well, %PCName, go." becomes "Well, go."
    /// </summary>
    public static string ToSpeech(string raw, IReadOnlyDictionary<string, string> placeholders)
    {
        var text = raw.Replace("@", "").Replace("#", "");
        text = PlaceholderRegex().Replace(text, match =>
        {
            var word = match.Groups[1].Value;
            var name = KnownPlaceholders.FirstOrDefault(p => word.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            return name != null && placeholders.TryGetValue(name, out var value) ? value + word[name.Length..] : "";
        });
        text = WhitespaceRegex().Replace(text, " ");
        text = SpaceBeforePunctuationRegex().Replace(text, "");
        return OrphanedCommaRegex().Replace(text, "").Trim();
    }
}
