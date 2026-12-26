using Sayeth.Core.TTS;

namespace Sayeth.Games.Fallout1;

public class Fallout1Config
{
    public string GameName { get; set; } = "Fallout";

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

    /// <summary>Read the characters' genders from the installed game's files.</summary>
    public bool ReadGameFiles { get; set; }

    /// <summary>
    /// Voice when the speaker's gender is unknown, e.g. talking computers,
    /// which are scenery rather than characters.
    /// </summary>
    public VoiceType DialogueVoice { get; set; } = VoiceType.Male;
}
