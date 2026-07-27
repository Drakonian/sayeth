using HearMe.Core.TTS;

namespace HearMe.Games.Fallout1;

public class Fallout1Config
{
    public string GameName { get; set; } = "Fallout";

    /// <summary>
    /// Candidate process names, tried in order: the Hi-Res Patch build
    /// (falloutwHR) then vanilla (falloutw).
    /// </summary>
    public IReadOnlyList<string> ProcessNames { get; set; } = ["falloutwHR", "falloutw", "fallout"];

    /// <summary>
    /// Module RVA of the engine's fixed "current NPC reply" buffer — the engine
    /// copies the on-screen line here, null-terminated, on every dialogue turn.
    /// Default is for the Steam + Hi-Res Patch 4.1.8 build (falloutwHR.exe, image
    /// base 0x400000, so absolute 0x58DAF8). Vanilla FALLOUTW.EXE / FIXT / Fallout
    /// et tu place it elsewhere; override for those builds.
    /// </summary>
    public long ReplyBufferRva { get; set; } = 0x18DAF8;

    /// <summary>
    /// Voice for spoken dialogue. Fallout's reply buffer carries no speaker name,
    /// so every line uses one voice until per-NPC gender detection lands.
    /// </summary>
    public VoiceType DialogueVoice { get; set; } = VoiceType.Male;
}
