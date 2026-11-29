namespace Sayeth.Core.TTS;

public record VoiceProfile
{
    public required string VoiceName { get; init; }
    public int Rate { get; init; } = 0;       // -10 (slowest) to +10 (fastest); each engine maps this to its native speed scale
    public int Volume { get; init; } = 100;    // 0 to 100
}
