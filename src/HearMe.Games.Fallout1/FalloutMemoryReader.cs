using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HearMe.Games.Fallout1;

/// <summary>
/// Reads Fallout 1's fixed "current dialogue reply" buffer from the live game
/// process. The engine copies the on-screen NPC line, null-terminated, into a
/// static image buffer at a fixed module RVA (see <see cref="Fallout1Config"/>),
/// so no scanning is needed — one <c>ReadProcessMemory</c> per poll. Windows-only
/// (kernel32).
/// </summary>
internal sealed class FalloutMemoryReader : IDisposable
{
    private readonly IReadOnlyList<string> _processNames;
    private readonly long _replyRva;
    private readonly byte[] _buffer;

    private IntPtr _handle = IntPtr.Zero;
    private int _pid;
    private long _baseAddress;

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr baseAddress, byte[] buffer, int size, out int bytesRead);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    // Fallout is a fixed-base image; MainModule is only a sanity source and can
    // throw across bitness, so this is the fallback.
    private const long DEFAULT_IMAGE_BASE = 0x400000;

    public FalloutMemoryReader(IReadOnlyList<string> processNames, long replyRva, int maxBytes = 2048)
    {
        _processNames = processNames;
        _replyRva = replyRva;
        _buffer = new byte[maxBytes];
    }

    public Action<string>? OnStatus { get; set; }

    /// <summary>
    /// Bumped on each successful (re)attach so the watcher can re-baseline after
    /// a game restart. Zero until the first attach.
    /// </summary>
    public int AttachId { get; private set; }

    /// <summary>
    /// Reads the current reply buffer as a string (up to its null terminator).
    /// Returns null when no process is attached or the read fails; must not throw
    /// (it runs on a timer thread).
    /// </summary>
    public string? ReadCurrentReply()
    {
        var h = EnsureHandle();
        if (h == IntPtr.Zero) return null;

        if (!ReadProcessMemory(h, (IntPtr)(_baseAddress + _replyRva), _buffer, _buffer.Length, out var read) || read <= 0)
            return null;

        var len = Array.IndexOf(_buffer, (byte)0, 0, read);
        if (len < 0) len = read;
        return len == 0 ? string.Empty : Encoding.Latin1.GetString(_buffer, 0, len);
    }

    private IntPtr EnsureHandle()
    {
        if (_handle != IntPtr.Zero)
        {
            try { using var p = Process.GetProcessById(_pid); if (!p.HasExited) return _handle; }
            catch { /* GetProcessById throws when the pid is gone — treat as exited */ }
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }

        var proc = FindProcess();
        if (proc == null) return IntPtr.Zero;
        using (proc)
        {
            _pid = proc.Id;
            _baseAddress = ResolveBase(proc);
            _handle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, _pid);
            if (_handle == IntPtr.Zero)
                OnStatus?.Invoke($"Found {proc.ProcessName} but could not open its memory for reading");
            else
                AttachId++;
        }
        return _handle;
    }

    private Process? FindProcess()
    {
        foreach (var name in _processNames)
        {
            var procs = Process.GetProcessesByName(name);
            if (procs.Length == 0) continue;
            for (var i = 1; i < procs.Length; i++) procs[i].Dispose();
            return procs[0];
        }
        return null;
    }

    private static long ResolveBase(Process proc)
    {
        try
        {
            var b = (long)proc.MainModule!.BaseAddress;
            if (b != 0) return b;
        }
        catch { /* cross-bitness or access denied — Fallout is always 0x400000 */ }
        return DEFAULT_IMAGE_BASE;
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }
        GC.SuppressFinalize(this);
    }
}
