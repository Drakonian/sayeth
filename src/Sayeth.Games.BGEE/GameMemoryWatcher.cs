using System.Text;
using Sayeth.Core.GameAdapter;

namespace Sayeth.Games.BGEE;

/// <summary>
/// Reads BG:EE dialog text directly from game memory in real-time.
///
/// BG:EE keeps many copies of the message-window history alive at once and
/// allocates new copies (often in different heap regions) as lines are added.
/// No single copy can be trusted to be "the" current one — a stale copy can
/// momentarily be the longest — so every changed copy is reported and the
/// adapter de-duplicates at the line level. A blob is reported once per
/// distinct content (byte hash). The first full scan is the baseline: its
/// blobs are reported with isBaseline=true so the existing history is
/// recorded without being spoken.
/// </summary>
public class GameMemoryWatcher : ProcessMemoryWatcher
{
    private readonly Action<string, bool> _onBlob;
    private readonly HashSet<long> _seenHashes = new();
    private bool _resetThisScan;
    private int _historicalMaxLen;

    // History copies always contain "Name^-: " markers and grow long quickly;
    // this filters out short UI strings that merely share the color-code format
    private const int MIN_BLOB_BYTES = 150;
    private const int MAX_BLOB_BYTES = 65_536;
    private static readonly byte[] SpeakerMarker = "^-: "u8.ToArray();

    public GameMemoryWatcher(Action<string, bool> onBlob, int pollIntervalMs = 100)
        : base("Baldur", MAX_BLOB_BYTES, pollIntervalMs)
    {
        _onBlob = onBlob;
    }

    // History copies show up in both heap and mapped regions
    protected override bool IsEligibleRegionType(uint type) => type is MEM_PRIVATE or MEM_MAPPED;

    protected override void OnPollStarting() => _resetThisScan = false;

    protected override void ExtractFromChunk(byte[] buffer, int read, long chunkOffset, bool moreChunks, List<string> sink, ref ScanStats stats)
    {
        for (int i = 0; i < read - 20; i++)
        {
            // Look for ^0x (0x5E 0x30 0x78)
            if (buffer[i] != 0x5E || buffer[i + 1] != 0x30 || buffer[i + 2] != 0x78)
                continue;

            int start = i;
            while (start > 0 && buffer[start - 1] != 0) start--;
            if (buffer[start] != 0x5E) { i++; continue; }

            int end = i + 3;
            while (end < read && buffer[end] != 0) end++;

            int strLen = end - start;
            i = end;
            if (strLen < MIN_BLOB_BYTES || strLen > MaxStringBytes) continue;
            if (!ContainsMarker(buffer, start, end)) continue;

            stats.Record(chunkOffset, start, end, strLen);

            var hash = Fnv1a(buffer, start, strLen);
            if (_seenHashes.Add(hash))
                sink.Add(Encoding.UTF8.GetString(buffer, start, strLen));
        }
    }

    protected override void OnFullScanCompleted(int maxLenThisScan)
    {
        // History halving its size means the message window was reset (e.g. a
        // save was loaded) — re-baseline so old lines aren't suppressed by
        // inflated counts and current content isn't re-read
        if (_historicalMaxLen >= 400 && maxLenThisScan < _historicalMaxLen / 2)
        {
            _resetThisScan = true;
            _historicalMaxLen = maxLenThisScan;
            OnSessionReset?.Invoke();
            OnStatus?.Invoke("Game session reset detected — re-baselining dialog history");
        }
        else if (maxLenThisScan > _historicalMaxLen)
        {
            _historicalMaxLen = maxLenThisScan;
        }
    }

    protected override void OnPollCompleted(List<string> newItems, bool wasBaselined)
    {
        var isBaseline = !wasBaselined || _resetThisScan;
        foreach (var blob in newItems)
            _onBlob(blob, isBaseline);
    }

    protected override void OnProcessLost()
    {
        _seenHashes.Clear();
        _historicalMaxLen = 0;
    }

    private static bool ContainsMarker(byte[] buffer, int start, int end)
    {
        for (int i = start; i <= end - SpeakerMarker.Length; i++)
        {
            if (buffer[i] == SpeakerMarker[0]
                && buffer[i + 1] == SpeakerMarker[1]
                && buffer[i + 2] == SpeakerMarker[2]
                && buffer[i + 3] == SpeakerMarker[3])
                return true;
        }
        return false;
    }

    private static long Fnv1a(byte[] buffer, int start, int length)
    {
        ulong hash = 14695981039346656037;
        for (int i = start; i < start + length; i++)
            hash = (hash ^ buffer[i]) * 1099511628211;
        return unchecked((long)hash);
    }
}
