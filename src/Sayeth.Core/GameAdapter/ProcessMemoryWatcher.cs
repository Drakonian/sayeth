using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Sayeth.Core.GameAdapter;

/// <summary>
/// Base for watchers that find in-game text by scanning a game process's
/// memory (used when the game writes no log file). Windows-only (kernel32).
///
/// Owns the poll timer, process-handle lifecycle, chunked region reading with
/// overlap, and the candidate-region cache: regions that recently contained
/// text are re-scanned cheaply every poll (~1-10ms), with a periodic full
/// VirtualQueryEx walk (~300ms) as fallback because text can move to regions
/// never seen before.
///
/// Derived classes supply the game's process name, the byte-level signature
/// extraction (<see cref="ExtractFromChunk"/>), and result delivery
/// (<see cref="OnPollCompleted"/>).
/// </summary>
public abstract class ProcessMemoryWatcher : IDisposable
{
    private readonly string _processName;
    private readonly int _pollIntervalMs;
    private Timer? _pollTimer;
    private int _polling;
    private bool _disposed;

    private readonly List<(IntPtr Base, long Size)> _candidateRegions = new();
    private bool _baselined;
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
    protected const uint MEM_PRIVATE = 0x20000;
    protected const uint MEM_MAPPED = 0x40000;
    private const int CHUNK_BYTES = 4_000_000;
    private const int MAX_CANDIDATE_REGIONS = 4;
    // Full-scan cadence while nothing new appears: at 100ms polls this is ~1s,
    // the worst-case delay before text in a brand-new region is heard
    private const int FULL_SCAN_AFTER_UNCHANGED_POLLS = 10;
    // Regions outside this size window never hold message-window text and
    // would dominate full-scan time
    private const int MIN_REGION_BYTES = 1000;
    private const long MAX_REGION_BYTES = 50_000_000;
    // Candidate windows cover where text actually lives plus headroom for
    // growth — re-scanning whole multi-MB regions every poll would be too
    // expensive
    private const long WINDOW_HEADROOM_BEFORE = 1_000_000;
    private const long WINDOW_HEADROOM_AFTER = 3_000_000;

    public Action<string>? OnStatus { get; set; }

    /// <summary>
    /// Scan-loop diagnostics. The poll must never throw (it runs on a timer
    /// thread), so unexpected errors surface here instead of vanishing.
    /// </summary>
    public Action<Exception>? OnError { get; set; }

    /// <summary>
    /// Fired when the game session changed (process restart, or a derived
    /// heuristic such as the message window resetting).
    /// </summary>
    public Action? OnSessionReset { get; set; }

    /// <summary>
    /// Longest byte run the derived extractor accepts; also the overlap
    /// between consecutive scan chunks so a string spanning a chunk boundary
    /// is still seen whole in the next chunk.
    /// </summary>
    protected int MaxStringBytes { get; }

    protected ProcessMemoryWatcher(string processName, int maxStringBytes, int pollIntervalMs = 100)
    {
        _processName = processName;
        MaxStringBytes = maxStringBytes;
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

    /// <summary>Region types worth scanning (<see cref="MEM_PRIVATE"/>, <see cref="MEM_MAPPED"/>).</summary>
    protected abstract bool IsEligibleRegionType(uint type);

    /// <summary>
    /// Extracts game text from one chunk of process memory into
    /// <paramref name="sink"/>, recording each accepted string's position via
    /// <see cref="ScanStats.Record"/> so the base can rank and narrow
    /// candidate windows. <paramref name="chunkOffset"/> is the chunk's offset
    /// within the region; <paramref name="moreChunks"/> is true when the region
    /// has further (overlapping) chunks after this one.
    /// </summary>
    protected abstract void ExtractFromChunk(byte[] buffer, int read, long chunkOffset, bool moreChunks, List<string> sink, ref ScanStats stats);

    /// <summary>
    /// Reduces scanned strings to the genuinely new ones; the base falls back
    /// to a full scan when a poll yields none. Default: pass-through, for
    /// extractors that already de-duplicate in <see cref="ExtractFromChunk"/>.
    /// </summary>
    protected virtual List<string> FilterNew(List<string> scanned) => scanned;

    /// <summary>
    /// Delivers a poll's new items. <paramref name="wasBaselined"/> is false
    /// while the first full scan hasn't completed — those items are existing
    /// history and should be recorded, not spoken.
    /// </summary>
    protected abstract void OnPollCompleted(List<string> newItems, bool wasBaselined);

    protected virtual void OnPollStarting() { }

    /// <summary>Runs after every full scan with the longest string it admitted.</summary>
    protected virtual void OnFullScanCompleted(int maxLenThisScan) { }

    /// <summary>Called when the watched process died: clear per-session state.</summary>
    protected virtual void OnProcessLost() { }

    private void Poll()
    {
        // A full scan can outlast the timer period; the guard collapses
        // overlapping ticks so the region cache isn't raced
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            var h = EnsureProcessHandle();
            if (h == IntPtr.Zero) return;

            var wasBaselined = _baselined;
            OnPollStarting();

            var scanned = new List<string>();
            foreach (var (regionBase, regionSize) in _candidateRegions.ToArray())
                ScanRegion(h, regionBase, regionSize, scanned);
            var newItems = FilterNew(scanned);

            // No new text from the cheap rescan: a stale cache or first run, so
            // fall back to a full scan periodically to discover new regions
            if (newItems.Count == 0)
            {
                _unchangedPolls++;
                if (_candidateRegions.Count == 0 || _unchangedPolls >= FULL_SCAN_AFTER_UNCHANGED_POLLS)
                {
                    _unchangedPolls = 0;
                    var fullScanned = new List<string>();
                    FullScan(h, fullScanned);
                    newItems = FilterNew(fullScanned);
                }
            }
            else
            {
                _unchangedPolls = 0;
            }

            OnPollCompleted(newItems, wasBaselined);
        }
        catch (Exception ex)
        {
            OnError?.Invoke(ex);
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    protected struct ScanStats
    {
        public int MaxLen;
        public long MinOffset;
        public long MaxOffset;

        /// <summary>
        /// Records an accepted string spanning [start, end) within the current
        /// chunk. <paramref name="rankLen"/> is the length used to rank
        /// candidate regions (raw or normalized, whichever the extractor uses).
        /// </summary>
        public void Record(long chunkOffset, int start, int end, int rankLen)
        {
            if (rankLen > MaxLen) MaxLen = rankLen;
            if (MinOffset < 0 || chunkOffset + start < MinOffset) MinOffset = chunkOffset + start;
            if (chunkOffset + end > MaxOffset) MaxOffset = chunkOffset + end;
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

    private ScanStats ScanRegion(IntPtr h, IntPtr regionBase, long regionSize, List<string> sink)
    {
        var stats = new ScanStats { MinOffset = -1 };
        long offset = 0;

        while (offset < regionSize)
        {
            var size = (int)Math.Min(regionSize - offset, CHUNK_BYTES);
            var buffer = RentBuffer(size);
            if (!ReadProcessMemory(h, (IntPtr)((long)regionBase + offset), buffer, size, out var read) || read < 64)
                break;

            var moreChunks = offset + size < regionSize;
            ExtractFromChunk(buffer, read, offset, moreChunks, sink, ref stats);

            if (offset + size >= regionSize) break;
            offset += size - MaxStringBytes;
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
                && regionSize > MIN_REGION_BYTES && regionSize < MAX_REGION_BYTES
                && IsEligibleRegionType(mbi.Type))
            {
                var stats = ScanRegion(h, mbi.BaseAddress, regionSize, sink);
                if (stats.MaxLen > 0)
                {
                    var windowStart = Math.Max(0, stats.MinOffset - WINDOW_HEADROOM_BEFORE);
                    var windowEnd = Math.Min(regionSize, stats.MaxOffset + WINDOW_HEADROOM_AFTER);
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

        OnFullScanCompleted(maxLenThisScan);
        _baselined = true;
    }

    private static bool IsReadable(uint p) =>
        (p & 0x02) != 0 || (p & 0x04) != 0 || (p & 0x20) != 0 || (p & 0x40) != 0;

    private IntPtr EnsureProcessHandle()
    {
        if (_processHandle != IntPtr.Zero)
        {
            try { using var p = Process.GetProcessById(_processPid); if (!p.HasExited) return _processHandle; }
            catch { /* GetProcessById throws when the pid is gone — treat as exited */ }
            CloseHandle(_processHandle);
            _processHandle = IntPtr.Zero;
            _candidateRegions.Clear();
            _baselined = false;
            OnProcessLost();
            OnSessionReset?.Invoke();
        }

        var procs = Process.GetProcessesByName(_processName);
        if (procs.Length == 0) return IntPtr.Zero;
        _processPid = procs[0].Id;
        foreach (var p in procs) p.Dispose();

        _processHandle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, _processPid);
        if (_processHandle == IntPtr.Zero)
            OnStatus?.Invoke($"Found {_processName} but could not open its memory for reading");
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
