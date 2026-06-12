using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HearMe.Games.BGEE;

/// <summary>
/// Reads BG:EE dialog text directly from game memory in real-time.
/// Uses a 3-tier caching strategy:
///   1. Exact address read (sub-ms)
///   2. Region scan (~1-5ms)
///   3. Full memory scan (~50-200ms, only when dialog region changes)
/// </summary>
public class GameMemoryWatcher : IDisposable
{
    private readonly Action<string> _onNewDialog;
    private readonly int _pollIntervalMs;
    private Timer? _pollTimer;
    private string _lastDialog = "";
    private bool _disposed;

    private IntPtr _cachedAddress = IntPtr.Zero;
    private IntPtr _cachedRegionBase = IntPtr.Zero;
    private long _cachedRegionSize;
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
        _pollTimer?.Dispose();
        _pollTimer = null;
    }

    private void Poll()
    {
        try
        {
            var h = EnsureProcessHandle();
            if (h == IntPtr.Zero) return;

            // Always scan the cached region for the longest ^0x string.
            // BG:EE reallocates the dialog string when it changes, so the exact
            // address moves, but it usually stays in the same memory region.
            string? dialog = null;

            // Tier 1+2: read cached region and find the longest dialog string (~1-5ms)
            if (_cachedRegionBase != IntPtr.Zero)
            {
                var buffer = new byte[Math.Min(_cachedRegionSize, 4_000_000)];
                if (ReadProcessMemory(h, _cachedRegionBase, buffer, buffer.Length, out var read) && read > 100)
                {
                    var (text, offset) = FindLongestColorString(buffer, read);
                    if (text != null)
                    {
                        _cachedAddress = _cachedRegionBase + offset;
                        dialog = text;
                    }
                }
                if (dialog == null)
                    _cachedRegionBase = IntPtr.Zero;
            }

            // Tier 3: full scan (slow, only when region cache is empty)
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
                var buffer = new byte[Math.Min(regionSize, 4_000_000)];
                if (ReadProcessMemory(h, mbi.BaseAddress, buffer, buffer.Length, out var read) && read > 100)
                {
                    var (text, offset) = FindLongestColorString(buffer, read);
                    if (text != null && text.Length > bestLen)
                    {
                        result = text;
                        bestLen = text.Length;
                        _cachedAddress = mbi.BaseAddress + offset;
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

    private static string? ReadStringAt(IntPtr h, IntPtr addr, int maxLen)
    {
        var buf = new byte[maxLen];
        if (!ReadProcessMemory(h, addr, buf, buf.Length, out var read) || read == 0)
            return null;
        int len = Array.IndexOf(buf, (byte)0, 0, read);
        if (len < 0) len = read;
        if (len < 10) return null;
        return Encoding.UTF8.GetString(buf, 0, len);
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
            _cachedAddress = IntPtr.Zero;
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
