using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Sayeth.Core.GameData;

/// <summary>Finds where a game is installed.</summary>
public static partial class GameFolder
{
    /// <summary>
    /// The folder of the running game, whatever store it came from, else its
    /// Steam folder; null when neither is found.
    /// </summary>
    public static string? Find(IEnumerable<string> processNames, string steamFolder, Predicate<string> isGameFolder) =>
        processNames.Select(name => FindRunning(name, isGameFolder)).FirstOrDefault(dir => dir != null)
        ?? SteamLibraries()
            .Select(library => Path.Combine(library, "steamapps", "common", steamFolder))
            .FirstOrDefault(dir => isGameFolder(dir));

    private static string? FindRunning(string processName, Predicate<string> isGameFolder)
    {
        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                string? exe;
                try { exe = process.MainModule?.FileName; }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { continue; }

                // The executable may sit in a subfolder (NWN: bin/win32)
                for (var dir = Path.GetDirectoryName(exe); dir != null; dir = Path.GetDirectoryName(dir))
                    if (isGameFolder(dir)) return dir;
            }
        }
        return null;
    }

    private static IEnumerable<string> SteamLibraries()
    {
        if (!OperatingSystem.IsWindows()
            || Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam)
            return [];

        var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        try { return ParseLibraryFolders(File.ReadAllText(list)).Prepend(steam); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return [steam]; }
    }

    [GeneratedRegex(@"""path""\s+""([^""]+)""")]
    private static partial Regex LibraryPathRegex();

    internal static IEnumerable<string> ParseLibraryFolders(string vdf) =>
        LibraryPathRegex().Matches(vdf).Select(m => m.Groups[1].Value.Replace(@"\\", @"\"));
}
