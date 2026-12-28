using System.Diagnostics;

namespace Sayeth.Runtime;

/// <summary>
/// The Microsoft Visual C++ runtime, which the native code of every engine but SAPI
/// needs. The installer brings it along, but a player can refuse it or copy the app over.
/// </summary>
public static class VisualCppRuntime
{
    // The runtime must be at least as new as the compiler of whatever uses it, or it can
    // crash the app: 14.40 built ONNX Runtime and 14.42 eSpeak. Same in installer/Sayeth.iss
    private static readonly Version MinVersion = new(14, 42);

    public static void EnsureInstalled(string engineName)
    {
        if (IsInstalled(Environment.SystemDirectory)) return;
        throw new InvalidOperationException(
            $"{engineName} needs the Microsoft Visual C++ Redistributable (x64), which is missing or too old on this PC. " +
            "Install it from https://aka.ms/vs/17/release/vc_redist.x64.exe, then try again.");
    }

    internal static bool IsInstalled(string systemDir)
    {
        var library = Path.Combine(systemDir, "msvcp140.dll");
        if (!File.Exists(library)) return false;
        var info = FileVersionInfo.GetVersionInfo(library);
        return new Version(info.FileMajorPart, info.FileMinorPart) >= MinVersion;
    }
}
