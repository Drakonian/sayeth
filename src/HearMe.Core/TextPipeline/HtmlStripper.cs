using System.Text.RegularExpressions;

namespace HearMe.Core.TextPipeline;

public partial class HtmlStripper : ITextProcessor
{
    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    public string Process(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        return HtmlTagRegex().Replace(input, string.Empty);
    }
}
