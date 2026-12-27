using System.Text.RegularExpressions;
using Sayeth.Core.TTS;

namespace Sayeth.Core.GameAdapter;

/// <summary>Splits text that mixes speech with description.</summary>
public static class MarkedText
{
    /// <param name="marked">Matches a marked part; its first group is the text without the marks.</param>
    public static List<TextSegment> Split(string text, Regex marked, VoiceType inside, VoiceType outside)
    {
        var segments = new List<TextSegment>();
        var pos = 0;
        foreach (Match match in marked.Matches(text))
        {
            Add(text[pos..match.Index], outside);
            Add(match.Groups[1].Value, inside);
            pos = match.Index + match.Length;
        }
        Add(text[pos..], outside);
        return segments;

        void Add(string part, VoiceType voice)
        {
            part = part.Trim();
            if (part.Length > 0) segments.Add(new TextSegment(part, voice));
        }
    }
}
