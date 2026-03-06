using GameVoice.Core.TextPipeline;

namespace GameVoice.Core.Tests;

public class TextPipelineTests
{
    [Theory]
    [InlineData("<b>Hello</b>", "Hello")]
    [InlineData("<color=#FF0000>Red text</color>", "Red text")]
    [InlineData("No tags here", "No tags here")]
    [InlineData("<i>Nested <b>tags</b></i>", "Nested tags")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void HtmlStripper_RemovesTags(string? input, string? expected)
    {
        var stripper = new HtmlStripper();
        Assert.Equal(expected, stripper.Process(input!));
    }

    [Theory]
    [InlineData("Hello   World", "Hello World")]
    [InlineData("  leading and trailing  ", "leading and trailing")]
    [InlineData("line\n\nbreak", "line break")]
    [InlineData("tabs\t\there", "tabs here")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void WhitespaceNormalizer_CollapsesWhitespace(string? input, string? expected)
    {
        var normalizer = new WhitespaceNormalizer();
        Assert.Equal(expected, normalizer.Process(input!));
    }

    [Fact]
    public void PhoneticReplacer_AppliesReplacements()
    {
        var replacer = new PhoneticReplacer(new Dictionary<string, string>
        {
            { @"\bNasher\b", "Nash-er" },
            { @"\bAribeth\b", "Ah-ri-beth" }
        });

        Assert.Equal("Nash-er said hello", replacer.Process("Nasher said hello"));
        Assert.Equal("Ah-ri-beth is here", replacer.Process("Aribeth is here"));
        Assert.Equal("No match", replacer.Process("No match"));
    }

    [Fact]
    public void PhoneticReplacer_CaseInsensitive()
    {
        var replacer = new PhoneticReplacer(new Dictionary<string, string>
        {
            { @"\bNasher\b", "Nash-er" }
        });

        Assert.Equal("Nash-er", replacer.Process("nasher"));
        Assert.Equal("Nash-er", replacer.Process("NASHER"));
    }

    [Fact]
    public void TextPipeline_ChainsProcessors()
    {
        var pipeline = new TextPipeline.TextPipeline(
            new HtmlStripper(),
            new WhitespaceNormalizer()
        );

        var result = pipeline.Process("<b>Hello</b>   <i>World</i>");
        Assert.Equal("Hello World", result);
    }

    [Fact]
    public void TextPipeline_FullChain()
    {
        var pipeline = new TextPipeline.TextPipeline(
            new HtmlStripper(),
            new PhoneticReplacer(new Dictionary<string, string>
            {
                { @"\bNasher\b", "Nash-er" }
            }),
            new WhitespaceNormalizer()
        );

        var result = pipeline.Process("<color=#FF0000>Nasher</color>   says  hello");
        Assert.Equal("Nash-er says hello", result);
    }
}
