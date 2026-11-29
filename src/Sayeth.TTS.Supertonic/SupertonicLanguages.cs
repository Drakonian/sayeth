namespace Sayeth.TTS.Supertonic;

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
    /// Maps a Sayeth language code to a Supertonic language code. Languages the
    /// model wasn't trained on (e.g. Chinese, Norwegian) fall back to "na",
    /// Supertonic's language-agnostic mode.
    /// </summary>
    public static string Map(string? sayethLanguage)
    {
        if (string.IsNullOrWhiteSpace(sayethLanguage)) return "na";
        return Supported.Contains(sayethLanguage) ? sayethLanguage.ToLowerInvariant() : "na";
    }
}
