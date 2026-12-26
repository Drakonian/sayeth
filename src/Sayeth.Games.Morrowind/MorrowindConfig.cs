using Sayeth.Core.TTS;

namespace Sayeth.Games.Morrowind;

public class MorrowindConfig
{
    public string GameName { get; set; } = "The Elder Scrolls III: Morrowind";

    /// <summary>Sayeth language code; decides the code page of the game's text.</summary>
    public string Language { get; set; } = "en";

    /// <summary>
    /// Voice when the speaker's gender is unknown, e.g. talking creatures.
    /// </summary>
    public VoiceType DialogueVoice { get; set; } = VoiceType.Male;
}
