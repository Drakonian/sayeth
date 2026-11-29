using Sayeth.Core.TTS;

namespace Sayeth.Core.Config;

public class SayethConfig
{
    public string Language { get; set; } = "en";
    public string TtsEngine { get; set; } = "SAPI";
    public SpeakMode DefaultSpeakMode { get; set; } = SpeakMode.Interrupt;
    public Dictionary<VoiceType, VoiceProfile> VoiceProfiles { get; set; } = new();
    public string? GameAdapterName { get; set; }
    public Dictionary<string, string> PhoneticReplacements { get; set; } = new();
    public Dictionary<string, string> AdapterSettings { get; set; } = new();
}
