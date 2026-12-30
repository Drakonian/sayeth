namespace Sayeth.TTS.Qwen3;

public sealed record Qwen3ModelFile(string Name, long Size, string Sha256);

/// <summary>
/// A Qwen3-TTS CustomVoice checkpoint in qwentts.cpp's GGUF format, from
/// Serveurperso/Qwen3-TTS-GGUF. Each checkpoint is a talker GGUF plus the
/// 12 Hz codec GGUF, which every checkpoint shares.
/// </summary>
public sealed record Qwen3Model(string Key, Qwen3ModelFile Talker, bool SupportsInstruct)
{
    // Sizes and hashes from the HF repo listing at the pinned revision. Q8_0 is the repo's
    // recommended quantization
    public static readonly Qwen3ModelFile Codec = new("qwen-tokenizer-12hz-Q8_0.gguf", 291_150_624,
        "1883beeed99348fc35e23dd225e9082f93f6f8c109330a33d935baa8acdbfd94");

    public static readonly Qwen3Model Small = new(
        "0.6B",
        new Qwen3ModelFile("qwen-talker-0.6b-customvoice-Q8_0.gguf", 968_588_544,
            "4eb38675c736ed6ac72012846ac8d6ef80e5af8bc05726870f0b3a6569588519"),
        // Upstream qwen-tts drops the instruction for the 0.6B CustomVoice
        // checkpoint: it was not trained to follow one
        SupportsInstruct: false);

    public static readonly Qwen3Model Large = new(
        "1.7B",
        new Qwen3ModelFile("qwen-talker-1.7b-customvoice-Q8_0.gguf", 2_042_834_304,
            "cab2cff67a0a557310febe558dc83076b28ed790e491867eb2751759f4cd89fa"),
        SupportsInstruct: true);

    public static readonly Qwen3Model[] All = [Small, Large];

    public IReadOnlyList<Qwen3ModelFile> Files => [Talker, Codec];
    public long DownloadBytes => Talker.Size + Codec.Size;

    /// <summary>Resolves a config key ("0.6B"/"1.7B"); unknown keys fall back to the small model.</summary>
    public static Qwen3Model FromKey(string? key) =>
        All.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Small;
}
