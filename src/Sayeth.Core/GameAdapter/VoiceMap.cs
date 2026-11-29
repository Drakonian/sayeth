using System.Text.Json;
using Sayeth.Core.TTS;

namespace Sayeth.Core.GameAdapter;

public static class VoiceMap
{
    /// <summary>
    /// Loads a character-name → voice-type map from a JSON dictionary file
    /// ({"Aribeth": "Female", ...}). Lookups are case-insensitive; entries
    /// with unknown voice types are skipped.
    /// </summary>
    public static Dictionary<string, VoiceType> LoadFromJson(string jsonPath)
    {
        var json = File.ReadAllText(jsonPath);
        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
            ?? throw new InvalidOperationException($"Failed to parse voice map: {jsonPath}");

        var map = new Dictionary<string, VoiceType>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in raw)
        {
            if (Enum.TryParse<VoiceType>(value, ignoreCase: true, out var voiceType))
                map[name] = voiceType;
        }
        return map;
    }
}
