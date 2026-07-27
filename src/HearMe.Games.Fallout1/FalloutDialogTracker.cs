namespace HearMe.Games.Fallout1;

/// <summary>
/// Decides whether a raw read of Fallout's reply buffer is a newly-displayed
/// line worth speaking. Pure and process-free so it can be unit-tested.
///
/// The buffer always holds the current on-screen reply, so speech is driven by
/// change alone: a value equal to the last accepted line (or to the primed
/// baseline) is a re-read of the same line, not new speech. Invalid reads
/// (empty, or no letters — e.g. a buffer holding pointers/formatting) are
/// ignored without disturbing the baseline, so a transient garbage read between
/// two identical lines doesn't cause a repeat.
/// </summary>
public sealed class FalloutDialogTracker
{
    private string _last = "";

    /// <summary>
    /// Seeds the baseline with whatever is resident at attach so the line
    /// already on screen isn't spoken. An invalid value leaves no baseline, so
    /// the first real line is still spoken.
    /// </summary>
    public void Prime(string? raw) => _last = Normalize(raw) ?? "";

    /// <summary>
    /// True when <paramref name="raw"/> is a valid line different from the last
    /// accepted one; <paramref name="clean"/> is the trimmed text to speak.
    /// </summary>
    public bool TryAccept(string? raw, out string clean)
    {
        clean = "";
        var candidate = Normalize(raw);
        if (candidate == null || candidate == _last) return false;
        _last = candidate;
        clean = candidate;
        return true;
    }

    private static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        if (trimmed.Length < 2) return null;
        foreach (var c in trimmed)
            if (char.IsLetter(c)) return trimmed;
        return null;
    }
}
