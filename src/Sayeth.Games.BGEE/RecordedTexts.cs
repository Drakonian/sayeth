using System.Text;
using System.Text.RegularExpressions;

namespace Sayeth.Games.BGEE;

/// <summary>
/// The texts the game has a recording of. All languages together are hundreds
/// of thousands of texts, so only their hashes are kept.
/// </summary>
public sealed partial class RecordedTexts
{
    private readonly HashSet<ulong> _hashes = [];

    // Notes for the voice actors, such as "[MALE GREETING 6] Hello, friend.",
    // are in the game's files but not on screen
    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex ActorNoteRegex();

    public void Add(string text)
    {
        text = Spoken(text);
        if (text.Length > 0) _hashes.Add(Hash(text));
    }

    public bool Contains(string text) => _hashes.Contains(Hash(Spoken(text)));

    private static string Spoken(string text) => ActorNoteRegex().Replace(text, "").Trim();

    // FNV-1a: string.GetHashCode has too few bits for this many texts
    private static ulong Hash(string text)
    {
        var hash = 14695981039346656037;
        foreach (var b in Encoding.UTF8.GetBytes(text))
            hash = (hash ^ b) * 1099511628211;
        return hash;
    }
}
