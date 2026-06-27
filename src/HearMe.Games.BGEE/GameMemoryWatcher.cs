using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HearMe.Games.BGEE;

/// <summary>
/// Reads BG:EE dialog text directly from game memory in real-time.
///
/// BG:EE keeps many copies of the message-window history alive at once and
/// allocates new copies (often in different heap regions) as lines are added.
/// No single copy can be trusted to be "the" current one — a stale copy can
/// momentarily be the longest — so every changed copy is reported and the
/// adapter de-duplicates at the line level. Strategy:
///   1. Re-scan the handful of regions that recently contained copies
///      (~1-10ms) — new copies usually land in the same heap segments
///   2. Full memory scan (~300ms) when the candidates yield nothing new for a
///      while, because copies can move to regions we have never seen
/// A blob is reported once per distinct content (byte hash). The first full
/// scan is the baseline: its blobs are reported with isBaseline=true so the
/// existing history is recorded without being spoken.
/// </summary>
public class GameMemoryWatcher : IDisposable
{
    private readonly Action<string, bool> _onBlob;
    private readonly int _pollIntervalMs;
    private Timer? _pollTimer;
    private int _polling;
    private bool _disposed;

    private readonly HashSet<long> _seenHashes = new();
    private readonly List<(IntPtr Base, long Size)> _candidateRegions = new();
    private bool _baselined;
    private bool _resetThisScan;
    private int _historicalMaxLen;
    private int _unchangedPolls;
    private byte[] _scanBuffer = [];
    private IntPtr _processHandle = IntPtr.Zero;
    private int _processPid;

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr baseAddress, byte[] buffer, int size, out int bytesRead);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern int VirtualQueryEx(IntPtr hProcess, IntPtr address, out MEMORY_BASIC_INFORMATION buffer, int length);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORY_BASIC_INFORMATION
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const uint MEM_COMMIT = 0x1000;
    private const int CHUNK_BYTES = 4_000_000;
    // Overlap consecutive chunks by the max string length so a string spanning
    // a chunk boundary is still seen whole in the next chunk
    private const int MAX_STRING_BYTES = 65_536;
    // History copies always contain "Name^-: " markers and grow long quickly;
    // this filters out short UI strings that merely share the color-code format
    private const int MIN_BLOB_BYTES = 150;
    private static readonly byte[] SpeakerMarker = "^-: "u8.ToArray();
    private const int MAX_CANDIDATE_REGIONS = 4;
    // Full scan cadence while nothing changes: at 100ms polls this is ~1s, the
    // worst-case delay before dialog in a brand-new region is heard
    private const int FULL_SCAN_AFTER_UNCHANGED_POLLS = 10;

    public Action<string>? OnStatus { get; set; }

    /// <summary>Fired when the game session changed (process restart or message window reset).</summary>
    public Action? OnSessionReset { get; set; }

    public GameMemoryWatcher(Action<string, bool> onBlob, int pollIntervalMs = 100)
    {
        _onBlob = onBlob;
        _pollIntervalMs = pollIntervalMs;
    }

    public void Start() =>
        _pollTimer = new Timer(_ => Poll(), null, _pollIntervalMs, _pollIntervalMs);

    public void Stop()
    {
        var timer = _pollTimer;
        _pollTimer = null;
        if (timer != null)
        {
            // Wait for any in-flight poll so the process handle isn't closed
            // out from under a ReadProcessMemory call
            using var drained = new ManualResetEvent(false);
            if (timer.Dispose(drained))
                drained.WaitOne(TimeSpan.FromSeconds(5));
        }
    }

    private void Poll()
    {
        // A full scan can outlast the 100ms timer period; overlapping callbacks
        // would race the region cache and multiply the CPU cost
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            var h = EnsureProcessHandle();
            if (h == IntPtr.Zero) return;

            var wasBaselined = _baselined;
            _resetThisScan = false;
            var newBlobs = new List<string>();

            foreach (var (regionBase, regionSize) in _candidateRegions.ToArray())
                ScanRegion(h, regionBase, regionSize, newBlobs);

            if (newBlobs.Count == 0)
            {
                _unchangedPolls++;
                if (_candidateRegions.Count == 0 || _unchangedPolls >= FULL_SCAN_AFTER_UNCHANGED_POLLS)
                {
                    _unchangedPolls = 0;
                    FullScan(h, newBlobs);
                }
            }
            else
            {
                _unchangedPolls = 0;
            }

            var isBaseline = !wasBaselined || _resetThisScan;
            foreach (var blob in newBlobs)
                _onBlob(blob, isBaseline);
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    private byte[] RentBuffer(int size)
    {
        // Reuse one scratch buffer; allocating up to 4MB per 100ms poll would
        // generate constant GC pressure
        if (_scanBuffer.Length < size)
            _scanBuffer = new byte[size];
        return _scanBuffer;
    }

    private struct ScanStats
    {
        public int MaxLen;
        public long MinOffset;
        public long MaxOffset;
    }

    /// <summary>
    /// Scans one address window in overlapping chunks, adding blobs with
    /// unseen content to <paramref name="sink"/>. Reports the longest admitted
    /// blob (seen or not) and the offset range where blobs were found, so the
    /// caller can rank and narrow candidate windows.
    /// </summary>
    private ScanStats ScanRegion(IntPtr h, IntPtr regionBase, long regionSize, List<string> sink)
    {
        var stats = new ScanStats { MinOffset = -1 };
        long offset = 0;

        while (offset < regionSize)
        {
            var size = (int)Math.Min(regionSize - offset, CHUNK_BYTES);
            var buffer = RentBuffer(size);
            if (!ReadProcessMemory(h, (IntPtr)((long)regionBase + offset), buffer, size, out var read) || read < 100)
                break;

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
                if (strLen < MIN_BLOB_BYTES || strLen > MAX_STRING_BYTES) continue;
                if (!ContainsMarker(buffer, start, end)) continue;

                if (strLen > stats.MaxLen) stats.MaxLen = strLen;
                if (stats.MinOffset < 0 || offset + start < stats.MinOffset) stats.MinOffset = offset + start;
                if (offset + end > stats.MaxOffset) stats.MaxOffset = offset + end;

                var hash = Fnv1a(buffer, start, strLen);
                if (_seenHashes.Add(hash))
                    sink.Add(Encoding.UTF8.GetString(buffer, start, strLen));
            }

            if (offset + size >= regionSize) break;
            offset += size - MAX_STRING_BYTES;
        }

        return stats;
    }

    private void FullScan(IntPtr h, List<string> sink)
    {
        var candidates = new List<(IntPtr Base, long Size, int MaxLen)>();
        int maxLenThisScan = 0;
        long address = 0;

        while (address < 0x7FFFFFFFFFFF)
        {
            if (VirtualQueryEx(h, (IntPtr)address, out var mbi, Marshal.SizeOf<MEMORY_BASIC_INFORMATION>()) == 0)
                break;

            var regionSize = (long)mbi.RegionSize;
            if (regionSize <= 0) break;

            if (mbi.State == MEM_COMMIT && IsReadable(mbi.Protect)
                && regionSize > 1000 && regionSize < 50_000_000
                && (mbi.Type == 0x20000 || mbi.Type == 0x40000))
            {
                var stats = ScanRegion(h, mbi.BaseAddress, regionSize, sink);
                if (stats.MaxLen > 0)
                {
                    // Candidate windows cover where blobs actually live plus
                    // headroom for growth — re-scanning whole multi-MB regions
                    // every 100ms poll would be too expensive
                    var windowStart = Math.Max(0, stats.MinOffset - 1_000_000);
                    var windowEnd = Math.Min(regionSize, stats.MaxOffset + 3_000_000);
                    candidates.Add(((IntPtr)((long)mbi.BaseAddress + windowStart), windowEnd - windowStart, stats.MaxLen));
                    if (stats.MaxLen > maxLenThisScan) maxLenThisScan = stats.MaxLen;
                }
            }

            address = (long)mbi.BaseAddress + regionSize;
        }

        _candidateRegions.Clear();
        _candidateRegions.AddRange(candidates
            .OrderByDescending(c => c.MaxLen)
            .Take(MAX_CANDIDATE_REGIONS)
            .Select(c => (c.Base, c.Size)));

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

        _baselined = true;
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

    private static bool IsReadable(uint p) =>
        (p & 0x02) != 0 || (p & 0x04) != 0 || (p & 0x20) != 0 || (p & 0x40) != 0;

    private IntPtr EnsureProcessHandle()
    {
        if (_processHandle != IntPtr.Zero)
        {
            try { using var p = Process.GetProcessById(_processPid); if (!p.HasExited) return _processHandle; }
            catch { }
            CloseHandle(_processHandle);
            _processHandle = IntPtr.Zero;
            _candidateRegions.Clear();
            _seenHashes.Clear();
            _baselined = false;
            _historicalMaxLen = 0;
            OnSessionReset?.Invoke();
        }

        var procs = Process.GetProcessesByName("Baldur");
        if (procs.Length == 0) return IntPtr.Zero;
        _processPid = procs[0].Id;
        foreach (var p in procs) p.Dispose();

        _processHandle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, _processPid);
        return _processHandle;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            if (_processHandle != IntPtr.Zero) CloseHandle(_processHandle);
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}
