using System.Text;

namespace Sayeth.Games.BGEE;

/// <summary>
/// The texts the game has a recording of. All languages together are hundreds
/// of thousands of texts, so only their hashes are kept.
/// </summary>
public sealed class RecordedTexts
{
    private readonly HashSet<ulong> _hashes = [];

    public void Add(string text)
    {
        if (!string.IsNullOrWhiteSpace(text)) _hashes.Add(Hash(text));
    }

    public bool Contains(string text) => _hashes.Contains(Hash(text));

    // FNV-1a: string.GetHashCode has too few bits for this many texts
    private static ulong Hash(string text)
    {
        var hash = 14695981039346656037;
        foreach (var b in Encoding.UTF8.GetBytes(text.Trim()))
            hash = (hash ^ b) * 1099511628211;
        return hash;
    }
}
