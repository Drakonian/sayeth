namespace Sayeth.Core.TTS;

/// <summary>
/// Maps the UI rate slider (<see cref="VoiceProfile.Rate"/>, -10..+10, 0 =
/// normal) onto the two speed conventions neural engines use. Both mappings
/// are reciprocal, so a given slider value sounds equally fast on every engine.
/// </summary>
public static class RateScale
{
    /// <summary>
    /// Duration multiplier (1.0 = normal, 2.0 = twice as long = slower).
    /// For engines whose parameter is a length scale, like Piper.
    /// </summary>
    public static double ToLengthScale(int rate) => Math.Clamp(1.0 - rate * 0.05, 0.5, 2.0);

    /// <summary>
    /// Speed multiplier (1.0 = normal, 2.0 = double speed = faster).
    /// For engines whose parameter is a speed factor, like Kokoro.
    /// </summary>
    public static double ToSpeedMultiplier(int rate) => Math.Clamp(1.0 / ToLengthScale(rate), 0.5, 2.0);
}
