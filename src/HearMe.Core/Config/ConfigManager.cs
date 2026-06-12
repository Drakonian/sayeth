using System.Text.Json;
using System.Text.Json.Serialization;

namespace HearMe.Core.Config;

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
            // Dictionary keys are data (regex patterns, setting names), not
            // properties — the naming policy must not rewrite them
            writer.WritePropertyName(k);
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

    public static HearMeConfig Load(string path)
    {
        if (!File.Exists(path))
            return new HearMeConfig();

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<HearMeConfig>(json, JsonOptions)
                ?? new HearMeConfig();
        }
        catch (JsonException)
        {
            // A corrupt config must not make the app unlaunchable; keep the bad
            // file for inspection and start from defaults
            try { File.Copy(path, path + ".corrupt.bak", overwrite: true); } catch { }
            return new HearMeConfig();
        }
    }

    public static void Save(HearMeConfig config, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (dir != null && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(path, json);
    }
}
