namespace Sayeth.Games.BGEE;

public class BgeeConfig
{
    /// <summary>
    /// Display name of the Infinity Engine game this config drives. BG:EE and
    /// BG2:EE share the same engine, message-window memory format, and
    /// "Baldur.exe" process, so one adapter serves both — only the name and
    /// voice map differ.
    /// </summary>
    public string GameName { get; set; } = "Baldur's Gate: Enhanced Edition";

    /// <summary>
    /// The game's folder name under steamapps/common, used to read the
    /// characters' genders before the game runs; null turns that reading off.
    /// </summary>
    public string? SteamFolder { get; set; }

    // Player phrases are skipped by default — the player just clicked the
    // reply, so hearing it again is usually noise
    public bool ReadPlayerChoices { get; set; } = false;
    public bool ReadJournalEntries { get; set; } = false;

    /// <summary>The protagonist's character name, for detecting the player's own dialog lines.</summary>
    public string PlayerName { get; set; } = "PlayerName";
}
