using System.Text;
using System.Text.RegularExpressions;

namespace HearMe.TTS.Supertonic;

/// <summary>
/// Text preprocessing and chunking ported from the official Supertonic C#
/// example (supertone-inc/supertonic, MIT). The model consumes raw unicode
/// code points, so preprocessing only normalizes punctuation and wraps the
/// text in language tags.
/// </summary>
public static partial class SupertonicTextProcessor
{
    public static string Preprocess(string text, string lang)
    {
        if (!SupertonicLanguages.Supported.Contains(lang))
            throw new ArgumentException($"Invalid Supertonic language: {lang}");

        text = text.Normalize(NormalizationForm.FormKD);
        text = RemoveEmojis(text);

        var replacements = new Dictionary<string, string>
        {
            {"–", "-"}, {"‑", "-"}, {"—", "-"}, {"_", " "},
            {"“", "\""}, {"”", "\""}, {"‘", "'"}, {"’", "'"},
            {"´", "'"}, {"`", "'"},
            {"[", " "}, {"]", " "}, {"|", " "}, {"/", " "}, {"#", " "},
            {"→", " "}, {"←", " "},
        };
        foreach (var (from, to) in replacements)
            text = text.Replace(from, to);

        text = SpecialSymbolsRegex().Replace(text, "");

        text = text.Replace("@", " at ")
            .Replace("e.g.,", "for example, ")
            .Replace("i.e.,", "that is, ");

        // Fix spacing before punctuation
        text = text.Replace(" ,", ",").Replace(" .", ".").Replace(" !", "!")
            .Replace(" ?", "?").Replace(" ;", ";").Replace(" :", ":").Replace(" '", "'");

        while (text.Contains("\"\"")) text = text.Replace("\"\"", "\"");
        while (text.Contains("''")) text = text.Replace("''", "'");

        text = WhitespaceRegex().Replace(text, " ").Trim();

        if (!EndsWithPunctuationRegex().IsMatch(text))
            text += ".";

        return $"<{lang}>" + text + $"</{lang}>";
    }

    private static string RemoveEmojis(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            int codePoint;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                codePoint = char.ConvertToUtf32(text[i], text[i + 1]);
                i++;
            }
            else
            {
                codePoint = text[i];
            }

            bool isEmoji = (codePoint >= 0x1F300 && codePoint <= 0x1FAFF) ||
                           (codePoint >= 0x2600 && codePoint <= 0x27BF);
            if (!isEmoji)
                result.Append(char.ConvertFromUtf32(codePoint));
        }
        return result.ToString();
    }

    /// <summary>
    /// Splits long text into chunks at sentence boundaries so each inference
    /// stays within the model's reliable input length.
    /// </summary>
    public static List<string> ChunkText(string text, int maxLen = 300)
    {
        var chunks = new List<string>();

        var paragraphs = ParagraphSplitRegex().Split(text.Trim())
            .Select(p => p.Trim())
            .Where(p => !string.IsNullOrEmpty(p));

        foreach (var paragraph in paragraphs)
        {
            var sentences = SentenceSplitRegex().Split(paragraph);
            var currentChunk = "";

            foreach (var sentence in sentences)
            {
                if (string.IsNullOrEmpty(sentence)) continue;

                if (currentChunk.Length + sentence.Length + 1 <= maxLen)
                {
                    if (currentChunk.Length > 0) currentChunk += " ";
                    currentChunk += sentence;
                }
                else
                {
                    if (currentChunk.Length > 0) chunks.Add(currentChunk.Trim());
                    currentChunk = sentence;
                }
            }

            if (currentChunk.Length > 0) chunks.Add(currentChunk.Trim());
        }

        if (chunks.Count == 0) chunks.Add(text.Trim());
        return chunks;
    }

    [GeneratedRegex(@"[♥☆♡©\\]")]
    private static partial Regex SpecialSymbolsRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"[.!?;:,'""“”‘’)\]}…。」』】〉》›»]$")]
    private static partial Regex EndsWithPunctuationRegex();

    [GeneratedRegex(@"\n\s*\n+")]
    private static partial Regex ParagraphSplitRegex();

    [GeneratedRegex(@"(?<!Mr\.|Mrs\.|Ms\.|Dr\.|Prof\.|Sr\.|Jr\.|Ph\.D\.|etc\.|e\.g\.|i\.e\.|vs\.|Inc\.|Ltd\.|Co\.|Corp\.|St\.|Ave\.|Blvd\.)(?<!\b[A-Z]\.)(?<=[.!?])\s+")]
    private static partial Regex SentenceSplitRegex();
}
