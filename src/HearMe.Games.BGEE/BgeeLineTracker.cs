namespace HearMe.Games.BGEE;

/// <summary>
/// De-duplicates dialog lines across the many history copies BG:EE keeps in
/// memory. Remembers the ordered tail of the history as last understood and
/// aligns each incoming blob against it: only lines after the deepest match
/// are new. Alignment (rather than counting occurrences) survives copy
/// switching, whole-blob re-reads, the game trimming old lines from the
/// window, and still speaks legitimately repeated lines.
/// </summary>
public class BgeeLineTracker
{
    private const int TailSize = 30;
    // Different copies can briefly disagree on whether the line currently in
    // the dialog box is part of the history yet, producing a phantom repeat;
    // real repeats are always farther apart than this window
    private const long EchoWindowMs = 4000;

    private readonly List<string> _tail = new();
    private readonly Dictionary<string, long> _lastEmittedMs = new();
    private readonly Func<long> _clock;

    public BgeeLineTracker(Func<long>? clock = null)
    {
        _clock = clock ?? (() => Environment.TickCount64);
    }

    public List<BgeeDialogLine> TakeNew(IReadOnlyList<BgeeDialogLine> lines)
    {
        if (lines.Count == 0) return [];
        var keys = new List<string>(lines.Count);
        foreach (var line in lines)
            keys.Add(Key(line));

        int newFrom;
        if (_tail.Count == 0)
        {
            newFrom = 0;
        }
        else
        {
            var matchEnd = FindDeepestTailMatch(keys);
            if (matchEnd < 0)
                return []; // no overlap with known history: a stale copy

            newFrom = matchEnd;
        }

        var result = new List<BgeeDialogLine>();
        var now = _clock();
        for (int i = newFrom; i < lines.Count; i++)
        {
            if (!_lastEmittedMs.TryGetValue(keys[i], out var last) || now - last >= EchoWindowMs)
            {
                result.Add(lines[i]);
                _lastEmittedMs[keys[i]] = now;
            }
        }

        // Append the new lines to the tail rather than replacing it with this
        // blob's tail: short copies (e.g. the dialog box's own buffer) must
        // not shrink the context, or a later big copy aligns too early and
        // re-reads old lines
        for (int i = newFrom; i < keys.Count; i++)
            _tail.Add(keys[i]);
        if (_tail.Count > TailSize)
            _tail.RemoveRange(0, _tail.Count - TailSize);

        return result;
    }

    /// <summary>
    /// Finds where the known tail ends inside <paramref name="keys"/>: tries
    /// tail suffixes from longest to shortest, and for equal length prefers
    /// the EARLIEST position — when the history repeats itself (the same
    /// exchange again), the trailing repetition is new content, not the match.
    /// Stale copies re-matching early can't cause re-reads because unchanged
    /// content never reaches the tracker (the watcher hashes blob content).
    /// Returns the index just past the match, or -1 when nothing matches.
    /// </summary>
    private int FindDeepestTailMatch(List<string> keys)
    {
        for (int m = Math.Min(_tail.Count, keys.Count); m >= 1; m--)
        {
            for (int end = m; end <= keys.Count; end++)
            {
                bool match = true;
                for (int j = 0; j < m; j++)
                {
                    if (keys[end - m + j] != _tail[_tail.Count - m + j]) { match = false; break; }
                }
                if (match) return end;
            }
        }
        return -1;
    }

    private static string Key(BgeeDialogLine line) => line.Speaker + "\u0001" + line.Text;

    public void Reset()
    {
        _tail.Clear();
        _lastEmittedMs.Clear();
    }
}
