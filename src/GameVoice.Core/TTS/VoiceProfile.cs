namespace GameVoice.Core.TTS;

public record VoiceProfile
{
    public required string VoiceName { get; init; }
    public int Rate { get; init; } = 0;       // -10 to 10 (SAPI range)
    public int Volume { get; init; } = 100;    // 0 to 100
    public int Pitch { get; init; } = 0;       // -10 to 10
    public VoiceType Type { get; init; } = VoiceType.Narrator;
}
