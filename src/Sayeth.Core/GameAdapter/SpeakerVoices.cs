using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Sayeth.Core.TTS;

namespace Sayeth.Core.GameAdapter;

/// <summary>
/// Picks the voice for a speaker's name. The hand-written voice map always
/// wins over the genders read from the game's own files, and an exact name
/// wins over a partial one ("Nasher" for "Lord Nasher"). Thread-safe: game
/// data arrives from a background load while lines are being spoken.
/// </summary>
public sealed class SpeakerVoices
{
    private sealed record State(NameIndex Corrections, NameIndex GameData)
    {
        public ConcurrentDictionary<string, VoiceType?> Resolved { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private volatile State _state;

    public SpeakerVoices(IReadOnlyDictionary<string, VoiceType>? corrections = null)
    {
        _state = new State(new NameIndex(corrections), new NameIndex(null));
    }

    public void UseGameData(IReadOnlyDictionary<string, VoiceType> voices) =>
        _state = new State(_state.Corrections, new NameIndex(voices));

    /// <summary>The speaker's voice; Male when nothing is known about them.</summary>
    /// <param name="gender">Read from the character itself; only a correction for exactly this name overrules it.</param>
    public VoiceType Resolve(string speaker, VoiceType? gender = null)
    {
        if (string.IsNullOrWhiteSpace(speaker)) return gender ?? VoiceType.Male;
        var state = _state;
        if (gender != null) return state.Corrections.Exact(speaker) ?? gender.Value;
        return state.Resolved.GetOrAdd(speaker, name =>
            state.Corrections.Exact(name)
            ?? state.GameData.Exact(name)
            ?? state.Corrections.Partial(name)
            ?? state.GameData.Partial(name)) ?? VoiceType.Male;
    }

    /// <summary>Whether a character has exactly this name; "Wolf Den" is none for sharing a word with "Wolf".</summary>
    public bool IsCharacter(string speaker)
    {
        var state = _state;
        return (state.Corrections.Exact(speaker) ?? state.GameData.Exact(speaker)) != null;
    }
}

internal sealed partial class NameIndex
{
    private readonly Dictionary<string, VoiceType> _voices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<(HashSet<string> Words, VoiceType Voice)>> _byWord =
        new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"[\p{L}\p{N}'’\-]+")]
    private static partial Regex WordRegex();

    public NameIndex(IReadOnlyDictionary<string, VoiceType>? voices)
    {
        foreach (var (name, voice) in voices ?? new Dictionary<string, VoiceType>())
        {
            _voices[name] = voice;
            var words = Words(name);
            foreach (var word in words)
            {
                if (!_byWord.TryGetValue(word, out var names))
                    _byWord[word] = names = [];
                names.Add((words, voice));
            }
        }
    }

    public VoiceType? Exact(string name) => _voices.TryGetValue(name, out var voice) ? voice : null;

    /// <summary>
    /// Matches whole words: first the longest known name contained in this
    /// one ("Aribeth" in "Lady Aribeth"), then the shortest containing it.
    /// Null when the matches disagree.
    /// </summary>
    public VoiceType? Partial(string name)
    {
        var words = Words(name);
        var related = words.SelectMany(w => _byWord.GetValueOrDefault(w) ?? []).ToList();

        var contained = related.Where(k => k.Words.IsSubsetOf(words)).ToList();
        if (contained.Count > 0)
        {
            var longest = contained.Max(k => k.Words.Count);
            return Agreed(contained.Where(k => k.Words.Count == longest));
        }

        var containing = related.Where(k => words.IsSubsetOf(k.Words)).ToList();
        if (containing.Count == 0) return null;
        var shortest = containing.Min(k => k.Words.Count);
        return Agreed(containing.Where(k => k.Words.Count == shortest));
    }

    private static VoiceType? Agreed(IEnumerable<(HashSet<string> Words, VoiceType Voice)> names)
    {
        var voices = names.Select(n => n.Voice).Distinct().Take(2).ToList();
        return voices.Count == 1 ? voices[0] : null;
    }

    private static HashSet<string> Words(string name) =>
        WordRegex().Matches(name).Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
