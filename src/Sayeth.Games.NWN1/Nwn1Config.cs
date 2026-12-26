namespace Sayeth.Games.NWN1;

public class Nwn1Config
{
    public string Language { get; set; } = "en";
    public string? LogDirectoryPath { get; set; }
    public string LogFileName { get; set; } = "nwclientLog1.txt";
    public string LogEncoding { get; set; } = "auto";

    /// <summary>Read the characters' genders from the installed game's files.</summary>
    public bool ReadGameFiles { get; set; }
    public bool ReadPlayerChoices { get; set; } = false;
    public bool ReadSystemMessages { get; set; } = false;
    public HashSet<string> IgnoredPrefixes { get; set; } = ["[Server]", "[Error]"];

    public string GetLogFilePath()
    {
        var dir = LogDirectoryPath ?? GetDefaultLogDirectory();
        return Path.Combine(dir, LogFileName);
    }

    public static string GetDefaultLogDirectory()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(docs, "Neverwinter Nights", "logs");
    }
}
