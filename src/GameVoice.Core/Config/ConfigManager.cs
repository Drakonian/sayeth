using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameVoice.Core.Config;

public class ConfigManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static GameVoiceConfig Load(string path)
    {
        if (!File.Exists(path))
            return new GameVoiceConfig();

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<GameVoiceConfig>(json, JsonOptions)
            ?? new GameVoiceConfig();
    }

    public static void Save(GameVoiceConfig config, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (dir != null && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(path, json);
    }
}
