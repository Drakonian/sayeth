namespace Sayeth.Games.BGEE;

/// <summary>
/// Picks the lines added to the message log since the last look. Lines are
/// told apart by their place in the log, so one that repeats counts again.
/// </summary>
internal sealed class InfinityLogTracker
{
    private const int TailLength = 32;

    private long[]? _known;

    /// <param name="log">Addresses of the log's lines; equal ones have equal text.</param>
    public ReadOnlyMemory<long> TakeNew(long[] log)
    {
        var known = _known;
        _known = log;
        return known == null ? default : log.AsMemory(FirstNew(known, log));
    }

    private static int FirstNew(long[] known, long[] log)
    {
        if (log.AsSpan().StartsWith(known)) return known.Length;

        // A full log drops one old line per new one, but not from its very
        // start, so only its end can be followed
        for (var end = log.Length; end > 0; end--)
        {
            var length = Math.Min(TailLength, Math.Min(known.Length, end));
            if (log.AsSpan(end - length, length).SequenceEqual(known.AsSpan(known.Length - length))) return end;
        }
        return 0;
    }
}
