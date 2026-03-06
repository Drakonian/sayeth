using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameVoice.Core.TextPipeline;

public class PhoneticReplacer : ITextProcessor
{
    private readonly List<(Regex Pattern, string Replacement)> _rules = [];

    public PhoneticReplacer(Dictionary<string, string> replacements)
    {
        foreach (var (pattern, replacement) in replacements)
        {
            _rules.Add((new Regex(pattern, RegexOptions.Compiled | RegexOptions.IgnoreCase), replacement));
        }
    }

    public static PhoneticReplacer FromJsonFile(string path)
    {
        var json = File.ReadAllText(path);
        var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
            ?? throw new InvalidOperationException($"Failed to parse phonetic dictionary: {path}");
        return new PhoneticReplacer(dict);
    }

    public string Process(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var result = input;
        foreach (var (pattern, replacement) in _rules)
        {
            result = pattern.Replace(result, replacement);
        }
        return result;
    }
}
