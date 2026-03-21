using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameVoice.Core.Config;

/// <summary>
/// Reads a Dictionary&lt;string, string&gt; where JSON values may be non-string types
/// (bool, number) from older config files. Converts them to strings on read.
/// </summary>
internal class LenientStringDictionaryConverter : JsonConverter<Dictionary<string, string>>
{
    public override Dictionary<string, string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            return new();

        var dict = new Dictionary<string, string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var key = reader.GetString()!;
            reader.Read();
            var value = reader.TokenType switch
            {
                JsonTokenType.String => reader.GetString() ?? "",
                JsonTokenType.True => "True",
                JsonTokenType.False => "False",
                JsonTokenType.Number when reader.TryGetInt64(out var l) => l.ToString(),
                JsonTokenType.Number => reader.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => ""
            };
            dict[key] = value;
        }
        return dict;
    }

    public override void Write(Utf8JsonWriter writer, Dictionary<string, string> value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var (k, v) in value)
        {
            writer.WritePropertyName(options.PropertyNamingPolicy?.ConvertName(k) ?? k);
            writer.WriteStringValue(v);
        }
        writer.WriteEndObject();
    }
}

public class ConfigManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(), new LenientStringDictionaryConverter() }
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
