namespace Sayeth.TTS.Qwen3;

/// <summary>
/// The CustomVoice checkpoints' preset speakers. Every speaker can speak every
/// supported language, but each sounds most natural in its native one
/// (Ryan/Aiden English, Ono_Anna Japanese, Sohee Korean, the rest Chinese).
/// </summary>
public static class Qwen3Voices
{
    public static readonly string[] Male = ["Ryan", "Aiden", "Uncle_Fu", "Dylan", "Eric"];
    public static readonly string[] Female = ["Serena", "Vivian", "Ono_Anna", "Sohee"];
    public static readonly string[] All = [.. Male, .. Female];

    public const string DefaultMale = "Ryan";

    public static bool IsMale(string voice) => Male.Contains(voice, StringComparer.OrdinalIgnoreCase);
    public static bool IsFemale(string voice) => Female.Contains(voice, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Maps a profile's voice name to the model's speaker id. A name left
    /// over from another engine (e.g. "M1") falls back to the default male
    /// speaker instead of failing every line.
    /// </summary>
    public static string ToSpeakerId(string? voiceName)
    {
        var name = voiceName?.Trim() ?? "";
        var known = All.FirstOrDefault(v => v.Equals(name, StringComparison.OrdinalIgnoreCase));
        return (known ?? DefaultMale).ToLowerInvariant();
    }

    /// <summary>Sayeth language code to Qwen3-TTS language name; others use the model's auto-detection.</summary>
    public static string MapLanguage(string? code) => code?.ToLowerInvariant() switch
    {
        "en" => "english",
        "zh" => "chinese",
        "ja" => "japanese",
        "ko" => "korean",
        "de" => "german",
        "fr" => "french",
        "ru" => "russian",
        "pt" => "portuguese",
        "es" => "spanish",
        "it" => "italian",
        _ => "auto"
    };

    /// <summary>
    /// Qwen3-TTS has no numeric speed parameter; speaking rate is controlled
    /// through the natural-language instruction, which only the 1.7B
    /// checkpoint accepts. Small slider offsets are ignored so the default
    /// position never alters delivery.
    /// </summary>
    public static string? RateInstruction(int rate) => rate switch
    {
        <= -6 => "Speak very slowly.",
        <= -2 => "Speak slowly.",
        >= 6 => "Speak very quickly.",
        >= 2 => "Speak quickly.",
        _ => null
    };
}
