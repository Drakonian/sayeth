using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Sayeth.Core.GameAdapter;

/// <summary>
/// Read-only access to a running game at known addresses. Attaches
/// when the game starts and again after a restart. Windows-only.
/// </summary>
/// <param name="probeAddress">
/// An address that is readable in the real game. A crashed process can linger
/// under the same name with its memory gone, and must not be picked.
/// </param>
public sealed class GameProcess(string processName, long probeAddress) : IDisposable
{
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const int ERROR_ACCESS_DENIED = 5;

    public const string AccessDenied =
        "Windows doesn't let Sayeth read the game, most likely because the game runs as administrator. " +
        "Close Sayeth and run it as administrator too.";

    private readonly byte[] _probe = new byte[4];
    private IntPtr _handle;
    private bool _deniedReported;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>Reports <see cref="AccessDenied"/>, once until the next attach.</summary>
    public Action<string>? OnProblem { get; set; }

    /// <summary>Bumped on each attach; zero until the first.</summary>
    public int AttachId { get; private set; }

    /// <summary>True while attached; attaches first when the game is running.</summary>
    public bool EnsureAttached()
    {
        if (_handle != IntPtr.Zero)
        {
            if (Read(probeAddress, _probe, _probe.Length)) return true;
            Detach();
        }

        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                if (_handle != IntPtr.Zero) continue;
                _handle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, process.Id);
                if (_handle == IntPtr.Zero)
                {
                    if (Marshal.GetLastWin32Error() != ERROR_ACCESS_DENIED || _deniedReported) continue;
                    _deniedReported = true;
                    OnProblem?.Invoke(AccessDenied);
                }
                else if (!Read(probeAddress, _probe, _probe.Length))
                {
                    Detach();
                }
            }
        }
        if (_handle == IntPtr.Zero) return false;
        _deniedReported = false;
        AttachId++;
        return true;
    }

    public bool Read(long address, byte[] buffer, int size) =>
        ReadProcessMemory(_handle, (IntPtr)address, buffer, size, out var read) && read == size;

    private void Detach()
    {
        CloseHandle(_handle);
        _handle = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero) Detach();
    }
}
