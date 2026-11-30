namespace Sayeth.TTS.Audio;

internal static class Pcm16
{
    /// <summary>Mono float samples in [-1, 1] to 16-bit little-endian PCM.</summary>
    public static byte[] FromFloat(ReadOnlySpan<float> samples)
    {
        var pcm = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            var s = (short)(Math.Clamp(samples[i], -1f, 1f) * 32767);
            pcm[i * 2] = (byte)(s & 0xFF);
            pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return pcm;
    }
}
