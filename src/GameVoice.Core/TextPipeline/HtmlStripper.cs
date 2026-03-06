using System.Text.RegularExpressions;

namespace GameVoice.Core.TextPipeline;

public partial class HtmlStripper : ITextProcessor
{
    [GeneratedRegex(@"<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    public string Process(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        return HtmlTagRegex().Replace(input, string.Empty);
    }
}
