using System.Text.RegularExpressions;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;

namespace Sayeth.Games.BGEE;

/// <summary>
/// Tells speech from description in Planescape: Torment, whose lines mix them:
/// "Dak'kon?" Grace raises an eyebrow. "He's most uncommon for a githzerai."
/// </summary>
internal static partial class TormentText
{
    [GeneratedRegex("\"(?<text>[^\"]+)\"|«(?<text>[^»]+)»|“(?<text>[^”]+)”")]
    private static partial Regex QuotedRegex();

    [GeneratedRegex(@"\((?<text>[^)]+)\)")]
    private static partial Regex ParenthesesRegex();

    // Some speak without quotes: Vhailor *Like this.*, and the dabus show
    // symbols (Like this.). A single *stressed* word is not speech.
    [GeneratedRegex(@"(?<=(?:^|[.!?…:])\s*)\*(?<text>\p{Lu}[^*]*[.!?…])\*|\((?<text>\p{Lu}[^)]*)\)")]
    private static partial Regex UnquotedSpeechRegex();

    /// <param name="language">Sayeth language code of the game's text.</param>
    public static List<TextSegment> Split(string text, VoiceType voice, string language) =>
        Parts(text, voice, language)
            .Select(part => part with { Text = part.Text.Replace("*", "").TrimStart(' ', '.', ',', ';', ':') })
            .Where(part => part.Text.Any(char.IsLetterOrDigit))
            .ToList();

    private static List<TextSegment> Parts(string text, VoiceType voice, string language)
    {
        // The Ukrainian translation has the descriptions in parentheses and
        // the speech plain, with « » only around words
        if (language == "uk" && !text.Contains('"'))
            return MarkedText.Split(text, ParenthesesRegex(), inside: VoiceType.Narrator, outside: voice);
        if (QuotedRegex().IsMatch(text))
            return MarkedText.Split(text, QuotedRegex(), inside: voice, outside: VoiceType.Narrator);
        // The Transcendent One and Coaxmetal speak in capitals only
        if (IsCapitals(text)) return [new TextSegment(text, voice)];
        return MarkedText.Split(text, UnquotedSpeechRegex(), inside: voice, outside: VoiceType.Narrator);
    }

    private static bool IsCapitals(string text)
    {
        var letters = text.Count(char.IsLetter);
        return letters > 0 && text.Count(char.IsUpper) > letters * 0.8;
    }
}
