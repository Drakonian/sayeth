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
    /// Planescape: Torment keeps its conversations apart from other messages,
    /// and mixes speech with description.
    /// </summary>
    public bool IsTorment { get; set; }

    /// <summary>Sayeth language code; decides how speech is marked in Planescape's text.</summary>
    public string Language { get; set; } = "en";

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
