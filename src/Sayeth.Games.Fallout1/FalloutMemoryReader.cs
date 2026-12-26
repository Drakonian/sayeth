using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Sayeth.Games.Fallout1;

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
    private readonly uint _buildTimestamp;
    private readonly byte[] _buffer;

    private IntPtr _handle = IntPtr.Zero;
    private int _pid;
    private long _baseAddress;
    private int _rejectedPid;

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

    public FalloutMemoryReader(IReadOnlyList<string> processNames, long replyRva, uint buildTimestamp, int maxBytes = 2048)
    {
        _processNames = processNames;
        _replyRva = replyRva;
        _buildTimestamp = buildTimestamp;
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
            if (proc.Id == _rejectedPid) return IntPtr.Zero;

            var baseAddress = ResolveBase(proc);
            var handle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, proc.Id);
            if (handle == IntPtr.Zero)
            {
                OnStatus?.Invoke($"Found {proc.ProcessName} but could not open its memory for reading");
                return IntPtr.Zero;
            }

            // Unreadable while the game is still starting: the next poll retries
            if (ReadBuildTimestamp(handle, baseAddress) is not { } timestamp)
            {
                CloseHandle(handle);
                return IntPtr.Zero;
            }

            if (timestamp != _buildTimestamp)
            {
                CloseHandle(handle);
                _rejectedPid = proc.Id;
                OnStatus?.Invoke($"Unsupported Fallout build ({proc.ProcessName}, 0x{timestamp:X8}): only the Hi-Res Patch 4.1.8 build (falloutwHR.exe) can be read");
                return IntPtr.Zero;
            }

            _pid = proc.Id;
            _baseAddress = baseAddress;
            _handle = handle;
            AttachId++;
        }
        return _handle;
    }

    private static uint? ReadBuildTimestamp(IntPtr handle, long baseAddress)
    {
        var header = new byte[1024];
        return ReadProcessMemory(handle, (IntPtr)baseAddress, header, header.Length, out var read)
            ? ParseBuildTimestamp(header.AsSpan(0, read))
            : null;
    }

    /// <summary>TimeDateStamp from the start of a PE image; null when it isn't one.</summary>
    internal static uint? ParseBuildTimestamp(ReadOnlySpan<byte> image)
    {
        if (image.Length < 0x40 || image[0] != 'M' || image[1] != 'Z') return null;
        var pe = BinaryPrimitives.ReadInt32LittleEndian(image[0x3C..]);
        if (pe < 0 || pe > image.Length - 12 || !image.Slice(pe, 4).SequenceEqual("PE\0\0"u8)) return null;
        return BinaryPrimitives.ReadUInt32LittleEndian(image[(pe + 8)..]);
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
