namespace HearMe.Games.BGEE;

public class BgeeConfig
{
    public string? GamePath { get; set; }
    public string? LogDirectoryPath { get; set; }
    public string LogFileName { get; set; } = "hearme_dialog.log";
    public bool ReadPlayerChoices { get; set; } = true;
    public bool ReadJournalEntries { get; set; } = false;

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
}
