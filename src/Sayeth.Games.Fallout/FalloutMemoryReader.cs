using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Sayeth.Core.GameAdapter;

namespace Sayeth.Games.Fallout;

/// <param name="Shown">Whether a conversation is on screen; if not, the text is left over from the last one.</param>
/// <param name="Count">Changes with every reply, even when the text repeats.</param>
internal sealed record FalloutReply(bool Shown, int Count, string Text);

/// <summary>
/// Reads Fallout's fixed "current dialogue reply" buffer from the live game
/// process. The engine copies the on-screen NPC line, null-terminated, into a
/// static image buffer at a fixed module RVA (see <see cref="FalloutBuild"/>),
/// so no scanning is needed. Windows-only
/// (kernel32).
/// </summary>
internal sealed class FalloutMemoryReader : IDisposable
{
    private readonly Func<Process?> _findProcess;
    private readonly IReadOnlyList<FalloutBuild> _builds;
    private readonly Encoding _encoding;
    private readonly byte[] _buffer;
    private readonly byte[] _word = new byte[4];

    private IntPtr _handle = IntPtr.Zero;
    private int _pid;
    private long _baseAddress;
    private int _rejectedPid;
    private bool _deniedReported;
    private FalloutBuild? _build;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr baseAddress, byte[] buffer, int size, out int bytesRead);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const int ERROR_ACCESS_DENIED = 5;
    // Fallout is a fixed-base image; MainModule is only a sanity source and can
    // throw across bitness, so this is the fallback.
    private const long DEFAULT_IMAGE_BASE = 0x400000;
    private const int OBJECT_PROTOTYPE_OFFSET = 0x64;
    private const int NO_WINDOW = -1;

    public FalloutMemoryReader(IReadOnlyList<string> processNames, IReadOnlyList<FalloutBuild> builds, Encoding encoding)
        : this(() => FindProcess(processNames), builds, encoding) { }

    internal FalloutMemoryReader(Func<Process?> findProcess, IReadOnlyList<FalloutBuild> builds, Encoding encoding, int maxBytes = 2048)
    {
        _findProcess = findProcess;
        _builds = builds;
        _encoding = encoding;
        _buffer = new byte[maxBytes];
    }

    /// <summary>Why the running game can't be read; each reason is reported once, not on every poll.</summary>
    public Action<string>? OnProblem { get; set; }

    /// <summary>
    /// Bumped on each successful (re)attach so the watcher can re-baseline after
    /// a game restart. Zero until the first attach.
    /// </summary>
    public int AttachId { get; private set; }

    /// <summary>
    /// Reads the current reply. Returns null when no process is attached, the
    /// read fails, or the game is just changing the reply; must not throw (it
    /// runs on a timer thread).
    /// </summary>
    public FalloutReply? ReadCurrentReply()
    {
        var h = EnsureHandle();
        if (h == IntPtr.Zero) return null;

        var build = _build!;
        if (ReadInt32(_baseAddress + build.ReplyWindowRva) is not { } window
            || ReadInt32(_baseAddress + build.ReplyCountRva) is not { } count) return null;
        if (!ReadProcessMemory(h, (IntPtr)(_baseAddress + build.ReplyBufferRva), _buffer, _buffer.Length, out var read) || read <= 0)
            return null;

        var len = Array.IndexOf(_buffer, (byte)0, 0, read);
        if (len < 0) len = read;
        return ReadInt32(_baseAddress + build.ReplyCountRva) == count
            ? new FalloutReply(window != NO_WINDOW, count, _encoding.GetString(_buffer, 0, len))
            : null;
    }

    /// <summary>
    /// Prototype id of whoever the player is talking to; null when it can't be
    /// read. The game sets it before the first reply of a conversation, so read
    /// it after the reply it belongs to.
    /// </summary>
    public int? ReadSpeakerPrototype()
    {
        if (_handle == IntPtr.Zero || _build == null) return null;
        return ReadInt32(_baseAddress + _build.DialogTargetRva) is { } target && target != 0
            ? ReadInt32((uint)target + OBJECT_PROTOTYPE_OFFSET)
            : null;
    }

    private int? ReadInt32(long address) =>
        ReadProcessMemory(_handle, (IntPtr)address, _word, _word.Length, out var read) && read == _word.Length
            ? BinaryPrimitives.ReadInt32LittleEndian(_word)
            : null;

    private IntPtr EnsureHandle()
    {
        if (_handle != IntPtr.Zero)
        {
            try { using var p = Process.GetProcessById(_pid); if (!p.HasExited) return _handle; }
            catch { /* GetProcessById throws when the pid is gone — treat as exited */ }
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }

        var proc = _findProcess();
        if (proc == null) return IntPtr.Zero;
        using (proc)
        {
            if (proc.Id == _rejectedPid) return IntPtr.Zero;

            var baseAddress = ResolveBase(proc);
            var handle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, proc.Id);
            if (handle == IntPtr.Zero)
            {
                if (Marshal.GetLastWin32Error() != ERROR_ACCESS_DENIED || _deniedReported) return IntPtr.Zero;
                _deniedReported = true;
                OnProblem?.Invoke(GameProcess.AccessDenied);
                return IntPtr.Zero;
            }

            // Unreadable while the game is still starting: the next poll retries
            if (ReadBuildTimestamp(handle, baseAddress) is not { } timestamp)
            {
                CloseHandle(handle);
                return IntPtr.Zero;
            }

            var build = _builds.FirstOrDefault(b => b.Timestamp == timestamp);
            if (build == null)
            {
                CloseHandle(handle);
                _rejectedPid = proc.Id;
                OnProblem?.Invoke($"This version of the game is not supported ({proc.ProcessName}, 0x{timestamp:X8}). Supported: {string.Join("; ", _builds.Select(b => b.Name))}.");
                return IntPtr.Zero;
            }

            _pid = proc.Id;
            _build = build;
            _baseAddress = baseAddress;
            _handle = handle;
            _deniedReported = false;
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

    private static Process? FindProcess(IReadOnlyList<string> processNames)
    {
        foreach (var name in processNames)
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
