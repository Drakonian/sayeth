using Sayeth.Core.TTS;

namespace Sayeth.Core.GameData;

/// <summary>
/// Collects the gender of every character record in a game. Records sharing
/// a name vote: a named character can have an odd record or two, and for
/// "Guard" the more common gender is the better guess.
/// </summary>
public sealed class CharacterGenders
{
    private readonly Dictionary<string, (int Male, int Female)> _votes = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string? name, bool female)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        var (m, f) = _votes.GetValueOrDefault(name);
        _votes[name] = female ? (m, f + 1) : (m + 1, f);
    }

    /// <summary>Name to voice; names split evenly are left out.</summary>
    public IReadOnlyDictionary<string, VoiceType> ToVoices() => _votes
        .Where(v => v.Value.Male != v.Value.Female)
        .ToDictionary(v => v.Key, v => v.Value.Female > v.Value.Male ? VoiceType.Female : VoiceType.Male,
            StringComparer.OrdinalIgnoreCase);
}
