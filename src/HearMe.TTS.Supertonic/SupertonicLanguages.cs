namespace HearMe.TTS.Supertonic;

public static class SupertonicLanguages
{
    /// <summary>Language codes accepted by the Supertonic 3 model, plus "na" (language-agnostic).</summary>
    public static readonly HashSet<string> Supported = new(StringComparer.OrdinalIgnoreCase)
    {
        "en", "ko", "ja", "ar", "bg", "cs", "da", "de", "el", "es", "et", "fi", "fr", "hi",
        "hr", "hu", "id", "it", "lt", "lv", "nl", "pl", "pt", "ro", "ru", "sk", "sl", "sv",
        "tr", "uk", "vi", "na"
    };

    /// <summary>
    /// Maps a HearMe language code to a Supertonic language code. Languages the
    /// model wasn't trained on (e.g. Chinese, Norwegian) fall back to "na",
    /// Supertonic's language-agnostic mode.
    /// </summary>
    public static string Map(string? hearMeLanguage)
    {
        if (string.IsNullOrWhiteSpace(hearMeLanguage)) return "na";
        return Supported.Contains(hearMeLanguage) ? hearMeLanguage.ToLowerInvariant() : "na";
    }
}
