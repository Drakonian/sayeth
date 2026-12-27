using Sayeth.Core.TTS;

namespace Sayeth.Games.Fallout;

/// <summary>
/// Fallout 2 runs on a later version of the first game's engine, so one
/// adapter serves both; only what is set here differs.
/// </summary>
public class FalloutConfig
{
    public string GameName { get; set; } = "Fallout";

    /// <summary>Sayeth language code; decides the code page of the game's text.</summary>
    public string Language { get; set; } = "en";

    /// <summary>
    /// Candidate process names, tried in order: the Hi-Res Patch build
    /// (falloutwHR) then vanilla (falloutw).
    /// </summary>
    public IReadOnlyList<string> ProcessNames { get; set; } = ["falloutwHR", "falloutw", "fallout"];

    /// <summary>
    /// Builds whose memory layout is known. Any other build is refused:
    /// there the addresses hold unrelated data.
    /// </summary>
    public IReadOnlyList<FalloutBuild> Builds { get; set; } = FalloutBuild.Known;

    /// <summary>
    /// The game's folder name under steamapps/common, used to read the
    /// characters' genders before the game runs; null turns that reading off.
    /// </summary>
    public string? SteamFolder { get; set; }

    /// <summary>
    /// Voice when the speaker's gender is unknown, e.g. talking computers,
    /// which are scenery rather than characters.
    /// </summary>
    public VoiceType DialogueVoice { get; set; } = VoiceType.Male;
}
