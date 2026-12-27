namespace Sayeth.Games.BGEE;

/// <summary>
/// The Enhanced Editions share the Infinity Engine, so one adapter serves all
/// of them; only what is set here differs.
/// </summary>
public class BgeeConfig
{
    public string GameName { get; set; } = "Baldur's Gate: Enhanced Edition";

    public string ProcessName { get; set; } = "Baldur";

    /// <summary>
    /// The game's folder name under steamapps/common, used to read the
    /// characters' genders before the game runs; null turns that reading off.
    /// </summary>
    public string? SteamFolder { get; set; }

    // Player phrases are skipped by default — the player just clicked the
    // reply, so hearing it again is usually noise
    public bool ReadPlayerChoices { get; set; } = false;
    public bool ReadJournalEntries { get; set; } = false;
}
