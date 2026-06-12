using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HearMe.Games.BGEE;

/// <summary>
/// Reads BG:EE dialog text directly from game memory in real-time.
/// Uses a 2-tier strategy:
///   1. Re-scan the cached memory region (~1-5ms) — BG:EE reallocates the
///      dialog string when it changes, but it usually stays in the same region
///   2. Full memory scan (~50-200ms, only when the region cache misses)
/// </summary>
public class GameMemoryWatcher : IDisposable
{
    private readonly Action<string> _onNewDialog;
    private readonly int _pollIntervalMs;
    private Timer? _pollTimer;
    private string _lastDialog = "";
    private int _polling;
    private bool _disposed;

    private IntPtr _cachedRegionBase = IntPtr.Zero;
    private long _cachedRegionSize;
    private byte[] _scanBuffer = [];
    private int _scanCount;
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
    private const int MAX_READ_BYTES = 4_000_000;

    public Action<string>? OnStatus { get; set; }

    public GameMemoryWatcher(Action<string> onNewDialog, int pollIntervalMs = 100)
    {
        _onNewDialog = onNewDialog;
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

            string? dialog = null;

            // Tier 1: re-scan the cached region for the longest ^0x string (~1-5ms)
            if (_cachedRegionBase != IntPtr.Zero)
            {
                var size = (int)Math.Min(_cachedRegionSize, MAX_READ_BYTES);
                var buffer = RentBuffer(size);
                if (ReadProcessMemory(h, _cachedRegionBase, buffer, size, out var read) && read > 100)
                {
                    var (text, _) = FindLongestColorString(buffer, read);
                    if (text != null)
                        dialog = text;
                }
                if (dialog == null)
                    _cachedRegionBase = IntPtr.Zero;
            }

            // Tier 2: full scan (slow, only when region cache is empty)
            if (dialog == null)
            {
                FullScan(h, out dialog);
            }

            if (dialog != null && dialog != _lastDialog)
            {
                var newPart = dialog;
                if (_lastDialog.Length > 0 && dialog.StartsWith(_lastDialog))
                    newPart = dialog[_lastDialog.Length..];
                _lastDialog = dialog;

                if (!string.IsNullOrWhiteSpace(newPart))
                    _onNewDialog(newPart);
            }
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

    private void FullScan(IntPtr h, out string? result)
    {
        result = null;
        long address = 0;
        int bestLen = 0;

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
                var size = (int)Math.Min(regionSize, MAX_READ_BYTES);
                var buffer = RentBuffer(size);
                if (ReadProcessMemory(h, mbi.BaseAddress, buffer, size, out var read) && read > 100)
                {
                    var (text, _) = FindLongestColorString(buffer, read);
                    if (text != null && text.Length > bestLen)
                    {
                        result = text;
                        bestLen = text.Length;
                        _cachedRegionBase = mbi.BaseAddress;
                        _cachedRegionSize = regionSize;
                    }
                }
            }

            address = (long)mbi.BaseAddress + regionSize;
        }

        if (result != null)
        {
            _scanCount++;
            OnStatus?.Invoke($"Found dialog (scan #{_scanCount})");
        }
    }

    private static (string? Text, int Offset) FindLongestColorString(byte[] buffer, int length)
    {
        string? best = null;
        int bestOffset = 0;
        int bestLen = 0;

        for (int i = 0; i < length - 20; i++)
        {
            // Look for ^0x (0x5E 0x30 0x78)
            if (buffer[i] != 0x5E || buffer[i + 1] != 0x30 || buffer[i + 2] != 0x78)
                continue;

            // Find string start (null terminator before)
            int start = i;
            while (start > 0 && buffer[start - 1] != 0) start--;

            // Must start with ^0x
            if (buffer[start] != 0x5E) { i++; continue; }

            // Find string end
            int end = i + 3;
            while (end < length && buffer[end] != 0) end++;

            int strLen = end - start;
            if (strLen < 20 || strLen > 10000) { i = end; continue; }

            if (strLen > bestLen)
            {
                best = Encoding.UTF8.GetString(buffer, start, strLen);
                bestOffset = start;
                bestLen = strLen;
            }
            i = end;
        }

        return (best, bestOffset);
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
            _cachedRegionBase = IntPtr.Zero;
            _lastDialog = "";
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
