using System.Text.RegularExpressions;

namespace GameVoice.Core.TextPipeline;

public partial class WhitespaceNormalizer : ITextProcessor
{
    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();

    public string Process(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        return WhitespaceRegex().Replace(input, " ").Trim();
    }
}
