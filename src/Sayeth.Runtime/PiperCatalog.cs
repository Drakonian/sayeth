using Sayeth.TTS.Piper;

namespace Sayeth.Runtime;

/// <summary>
/// Browsing/downloading Piper voice models for a language — the logic behind
/// the app's model browser, kept out of the ViewModel so it stays testable.
/// </summary>
public static class PiperCatalog
{
    public const string InstalledPrefix = "✓ ";

    public record ModelListing(IReadOnlyList<string> Items, int AvailableCount, int InstalledCount);

    /// <summary>
    /// Fetches the HuggingFace model list filtered to one language, installed
    /// models first (marked with <see cref="InstalledPrefix"/>).
    /// </summary>
    public static async Task<ModelListing> ListForLanguage(string? baseDir, string languageCode)
    {
        var manager = new PiperModelManager(baseDir);
        var models = await manager.GetAvailableModels();
        var installed = new HashSet<string>(manager.GetInstalledModels());

        // Piper keys start with the language code (e.g. "en_US-lessac-medium")
        var langPrefix = languageCode + "_";
        var filteredKeys = models.Keys
            .Where(k => k.StartsWith(langPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k)
            .ToList();
        var installedForLang = installed
            .Where(k => k.StartsWith(langPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k)
            .ToList();

        var items = new List<string>();
        foreach (var key in installedForLang)
            items.Add(InstalledPrefix + key);
        foreach (var key in filteredKeys)
            if (!installed.Contains(key))
                items.Add(key);

        return new ModelListing(items, filteredKeys.Count, installedForLang.Count);
    }

    /// <summary>Strips the installed-marker prefix from a listing item.</summary>
    public static string ToModelKey(string listingItem) =>
        listingItem.StartsWith(InstalledPrefix) ? listingItem[InstalledPrefix.Length..] : listingItem;

    /// <summary>
    /// The models to load so that every voice role can speak. Names that are
    /// not installed models (left over from another engine) are ignored; when
    /// none remain, <paramref name="fallbackModel"/> is used.
    /// </summary>
    public static IReadOnlyCollection<string> RequiredModelKeys(
        IEnumerable<string?> roleVoices, IEnumerable<string> installedModels, string? fallbackModel)
    {
        var installed = installedModels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var keys = roleVoices.OfType<string>().Where(installed.Contains)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Count == 0 && !string.IsNullOrEmpty(fallbackModel)) keys.Add(fallbackModel);
        return keys;
    }

    public static Task InstallPiper(string? baseDir) =>
        new PiperModelManager(baseDir).EnsurePiperInstalled();

    public static Task DownloadModel(string? baseDir, string modelKey) =>
        new PiperModelManager(baseDir).EnsureModel(modelKey);
}
