using System.Text;
using HearMe.Core.GameAdapter;

namespace HearMe.Games.Morrowind;

/// <summary>
/// Reads Morrowind dialogue from game memory in real time.
///
/// Every loaded ESM dialogue string stays resident, so on-screen text can't be
/// found by prose alone. The engine wraps recognised topic keywords in
/// "@topic#" hyperlink markup only while rendering a response for display, so
/// that markup is the signature of currently-shown dialogue (plain ESM strings
/// never match). Each response exists in several near-identical copies
/// (processing stages); <see cref="MorrowindTextParser.TryNormalizeDialog"/>
/// reduces them to one de-duplication key, and each distinct response is spoken
/// once per session. Rendering also leaves null-split suffix/prefix copies of a
/// response in memory, so a poll's candidates are filtered against each other
/// and the session history with <see cref="MorrowindTextParser.IsFragment"/>
/// before being spoken.
///
/// Lines accepted in one poll are reported as a batch so the adapter can speak
/// them as one sequential utterance — when several surface together (e.g. an NPC
/// reply plus a journal/thought update) interrupt-mode playback would otherwise
/// drop all but the last.
/// </summary>
public class MorrowindMemoryWatcher : ProcessMemoryWatcher
{
    private readonly Action<IReadOnlyList<string>, bool> _onDialog;
    private readonly HashSet<string> _seen = new();

    private const int MAX_RUN_BYTES = 20_000;
    private const int MIN_RUN_BYTES = 30;

    public MorrowindMemoryWatcher(Action<IReadOnlyList<string>, bool> onDialog, int pollIntervalMs = 100)
        : base("Morrowind", MAX_RUN_BYTES, pollIntervalMs)
    {
        _onDialog = onDialog;
    }

    // Dialogue copies only ever live in private committed regions; file
    // mappings hold none, so skipping them trims the full scan
    protected override bool IsEligibleRegionType(uint type) => type == MEM_PRIVATE;

    protected override void ExtractFromChunk(byte[] buffer, int read, long chunkOffset, bool moreChunks, List<string> sink, ref ScanStats stats)
    {
        int i = 0;
        while (i < read)
        {
            if (!IsPrintable(buffer[i])) { i++; continue; }
            int start = i;
            bool hasAt = false;
            while (i < read && IsPrintable(buffer[i]))
            {
                if (buffer[i] == (byte)'@') hasAt = true;
                i++;
            }
            // A run reaching the chunk end (with chunks still to come) is
            // captured whole in the next overlapped chunk; skip it here
            if (i == read && moreChunks) break;
            // A run starting at the first byte read may be the tail of a
            // string the window/chunk cut into; a true copy is preceded by
            // its null delimiter (start > 0)
            if (start == 0) continue;

            int len = i - start;
            if (!hasAt || len < MIN_RUN_BYTES || len > MaxStringBytes) continue;

            var raw = Encoding.Latin1.GetString(buffer, start, len);
            if (!MorrowindTextParser.TryNormalizeDialog(raw, out var normalized)) continue;

            stats.Record(chunkOffset, start, i, normalized.Length);
            sink.Add(normalized);
        }
    }

    /// <summary>
    /// Records and returns the candidates that are genuinely new responses:
    /// not already spoken this session, and not a suffix/prefix fragment of a
    /// longer response (either one already seen or a longer candidate from the
    /// same poll). Longest-first so a full response is accepted before its
    /// fragments are tested against it.
    /// </summary>
    protected override List<string> FilterNew(List<string> scanned)
    {
        var newLines = new List<string>();
        foreach (var c in scanned.Distinct().OrderByDescending(s => s.Length))
        {
            if (_seen.Contains(c)) continue;
            if (MorrowindTextParser.IsFragment(c, _seen)) continue;
            if (MorrowindTextParser.IsFragment(c, newLines)) continue;
            _seen.Add(c);
            newLines.Add(c);
        }
        return newLines;
    }

    protected override void OnPollCompleted(List<string> newItems, bool wasBaselined)
    {
        // The first scan only baselines what's already on screen
        if (newItems.Count > 0 && wasBaselined)
            _onDialog(newItems, false);
    }

    protected override void OnProcessLost() => _seen.Clear();

    private static bool IsPrintable(byte b) =>
        b == 0x09 || b == 0x0A || b == 0x0D || (b >= 0x20 && b <= 0x7E) || b >= 0xA0;
}
