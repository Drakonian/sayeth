using System.Text;
using System.Text.RegularExpressions;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;

namespace Sayeth.Games.Shadowrun;

/// <summary>
/// Tells speech from description. The game marks what its narrator says with
/// a colour: Relax. {{EDD085}}[Monika raises her arm.]{{-}} Eiger, are you in position?
/// </summary>
internal static partial class ShadowrunText
{
    [GeneratedRegex(@"\{\{(?:(?<close>-|/GM|/CC)|(?<open>GM|CC|[0-9A-F]{6}))\}\}", RegexOptions.IgnoreCase)]
    private static partial Regex MarkRegex();

    // Message board posts are signed with a time: - Ruby <14:22:54/11-19-54>
    [GeneratedRegex(@"<\d{1,2}:[^>]*>")]
    private static partial Regex PostTimeRegex();

    // Around telepathy, posts, narration and *stressed* words
    [GeneratedRegex(@"[\[\]<>{}*]")]
    private static partial Regex DecorationRegex();

    public static List<TextSegment> Split(string text, VoiceType voice)
    {
        var segments = new List<TextSegment>();
        var part = new StringBuilder();
        var isNarration = false;
        var isRequirement = false;
        var pos = 0;
        foreach (Match mark in MarkRegex().Matches(text))
        {
            part.Append(text, pos, mark.Index - pos);
            pos = mark.Index + mark.Length;
            if (mark.Groups["close"].Success)
            {
                EndPart();
                isNarration = isRequirement = false;
            }
            else if (IsRequirement(mark.Groups["open"].Value))
            {
                EndPart();
                isRequirement = true;
            }
            else if (!isNarration)
            {
                EndPart();
                isNarration = true;
            }
            else if (HasWords(part.ToString()))
            {
                // Some lines have a second opening mark where the closing one belongs
                EndPart();
                isNarration = false;
            }
        }
        part.Append(text, pos, text.Length - pos);
        EndPart();
        return segments;

        void EndPart()
        {
            var spoken = DecorationRegex().Replace(PostTimeRegex().Replace(part.ToString(), ""), "").Trim();
            part.Clear();
            if (isRequirement || !HasWords(spoken)) return;
            var partVoice = isNarration ? VoiceType.Narrator : voice;
            if (segments.Count > 0 && segments[^1].VoiceType == partVoice)
                segments[^1] = segments[^1] with { Text = segments[^1].Text + "\n" + spoken };
            else
                segments.Add(new TextSegment(spoken, partVoice));
        }
    }

    // What an answer needs, such as (Etiquette: Academic): green when met, red when not
    private static bool IsRequirement(string mark) => mark.ToUpperInvariant() is "CC" or "C0DE6F" or "FF6661";

    private static bool HasWords(string text) => text.Any(char.IsLetterOrDigit);
}
