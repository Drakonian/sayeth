using System.Text.RegularExpressions;

namespace Sayeth.Games.Morrowind;

/// <summary>
/// Decides whether a raw memory string is currently-displayed Morrowind dialogue
/// and reduces it to clean speakable text.
///
/// The engine wraps recognised topic keywords in "@topic#" hyperlink markup when
/// it renders a response, so that markup distinguishes on-screen dialogue from
/// the thousands of plain ESM strings that are always resident. HTML tags ('&lt;')
/// mark journal/book content, not dialogue, so they're excluded.
/// </summary>
public static partial class MorrowindTextParser
{
    // A topic hyperlink: "@Daedra cults#". Brackets exclude markup/HTML chars so
    // it only matches a real keyword span.
    [GeneratedRegex(@"@[^@#<>]{1,40}#")]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    private const int MinRawLength = 30;
    private const int MaxRawLength = 20_000;
    private const int MinStrippedLength = 20;

    /// <summary>
    /// True when <paramref name="raw"/> is a rendered dialogue response, with the
    /// hyperlink markup stripped and whitespace collapsed in <paramref name="normalized"/>.
    /// The normalized form is also the de-duplication key that collapses the
    /// engine's several near-identical copies of one response into one.
    /// </summary>
    public static bool TryNormalizeDialog(string raw, out string normalized)
    {
        normalized = "";
        if (raw.Length is < MinRawLength or > MaxRawLength) return false;
        if (raw.IndexOf('@') < 0 || raw.IndexOf('<') >= 0) return false;
        if (!LinkRegex().IsMatch(raw)) return false;

        var stripped = raw.Replace("@", "").Replace("#", "");
        stripped = WhitespaceRegex().Replace(stripped, " ").Trim();
        if (stripped.Length < MinStrippedLength) return false;

        // Rendered dialogue is English ASCII prose. Many "@...#" byte patterns
        // also occur inside binary blobs (texture/colour data is full of 0xFF),
        // so require near-pure printable ASCII with real word spacing to reject
        // them.
        int ascii = 0, letters = 0, spaces = 0;
        foreach (var c in stripped)
        {
            if (c is >= ' ' and <= '~') ascii++;
            if (char.IsAsciiLetter(c)) letters++;
            else if (c == ' ') spaces++;
        }
        if (ascii < stripped.Length * 0.95) return false;
        if (spaces < 4 || letters < stripped.Length * 0.5) return false;

        normalized = stripped;
        return true;
    }

    /// <summary>
    /// True when <paramref name="candidate"/> is a leading- or trailing-truncated
    /// piece of some longer string in <paramref name="others"/>. While the engine
    /// renders a response it leaves null-split copies of it in memory (e.g.
    /// "…Daedra? \0You know…"), which scan as shorter suffix/prefix runs of the
    /// real line; those must not be spoken as separate lines.
    /// </summary>
    public static bool IsFragment(string candidate, IEnumerable<string> others)
    {
        foreach (var o in others)
            if (o.Length > candidate.Length
                && (o.EndsWith(candidate, StringComparison.Ordinal)
                    || o.StartsWith(candidate, StringComparison.Ordinal)))
                return true;
        return false;
    }
}
