using HearMe.Core.TTS;

namespace HearMe.Games.Morrowind;

public class MorrowindConfig
{
    public string GameName { get; set; } = "The Elder Scrolls III: Morrowind";

    /// <summary>
    /// Voice for spoken dialogue. Morrowind's on-screen text carries no speaker
    /// name, so every line uses one voice until per-NPC gender detection lands.
    /// </summary>
    public VoiceType DialogueVoice { get; set; } = VoiceType.Male;
}
