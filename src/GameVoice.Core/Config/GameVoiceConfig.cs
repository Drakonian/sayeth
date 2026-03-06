using GameVoice.Core.TTS;

namespace GameVoice.Core.Config;

public class GameVoiceConfig
{
    public string Language { get; set; } = "en";
    public string TtsEngine { get; set; } = "SAPI";
    public SpeakMode DefaultSpeakMode { get; set; } = SpeakMode.Interrupt;
    public Dictionary<VoiceType, VoiceProfile> VoiceProfiles { get; set; } = new();
    public string? GameAdapterName { get; set; }
    public Dictionary<string, string> PhoneticReplacements { get; set; } = new();
    public Dictionary<string, object?> AdapterSettings { get; set; } = new();
}
