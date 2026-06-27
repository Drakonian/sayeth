namespace HearMe.Games.BGEE;

public class BgeeConfig
{
    /// <summary>
    /// Display name of the Infinity Engine game this config drives. BG:EE and
    /// BG2:EE share the same engine, message-window memory format, and
    /// "Baldur.exe" process, so one adapter serves both — only the name, voice
    /// map, and default install path differ.
    /// </summary>
    public string GameName { get; set; } = "Baldur's Gate: Enhanced Edition";
    public string? GamePath { get; set; }
    public string? LogDirectoryPath { get; set; }
    public string LogFileName { get; set; } = "hearme_dialog.log";
    // Player phrases are skipped by default — the player just clicked the
    // reply, so hearing it again is usually noise
    public bool ReadPlayerChoices { get; set; } = false;
    public bool ReadJournalEntries { get; set; } = false;
    /// <summary>The protagonist's character name, for detecting the player's own dialog lines.</summary>
    public string PlayerName { get; set; } = "PlayerName";

    public string GetLogFilePath()
    {
        var dir = LogDirectoryPath ?? GetDefaultLogDirectory();
        return Path.Combine(dir, LogFileName);
    }

    public static string GetDefaultLogDirectory()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(docs, "Baldur's Gate - Enhanced Edition");
    }

    public static string? DetectGamePath()
    {
        // Common Steam installation paths
        string[] candidates =
        [
            @"C:\Program Files (x86)\Steam\steamapps\common\Baldur's Gate Enhanced Edition",
            @"D:\SteamLibrary\steamapps\common\Baldur's Gate Enhanced Edition",
            @"D:\Steam\steamapps\common\Baldur's Gate Enhanced Edition",
            @"E:\SteamLibrary\steamapps\common\Baldur's Gate Enhanced Edition",
        ];

        foreach (var path in candidates)
        {
            if (File.Exists(Path.Combine(path, "Baldur.exe")))
                return path;
        }

        // Check GOG default
        var gogPath = @"C:\GOG Games\Baldur's Gate Enhanced Edition";
        if (File.Exists(Path.Combine(gogPath, "Baldur.exe")))
            return gogPath;

        return null;
    }

    /// <summary>Locates a Baldur's Gate II: Enhanced Edition install. Same engine and
    /// "Baldur.exe" as BG:EE, but a different folder name.</summary>
    public static string? DetectGamePath2()
    {
        string[] candidates =
        [
            @"C:\Program Files (x86)\Steam\steamapps\common\Baldur's Gate II Enhanced Edition",
            @"D:\SteamLibrary\steamapps\common\Baldur's Gate II Enhanced Edition",
            @"D:\Steam\steamapps\common\Baldur's Gate II Enhanced Edition",
            @"E:\SteamLibrary\steamapps\common\Baldur's Gate II Enhanced Edition",
            @"C:\GOG Games\Baldur's Gate II Enhanced Edition",
        ];

        foreach (var path in candidates)
        {
            if (File.Exists(Path.Combine(path, "Baldur.exe")))
                return path;
        }

        return null;
    }
}
