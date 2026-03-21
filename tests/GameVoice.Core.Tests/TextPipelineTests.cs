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

    // --- HtmlStripper edge cases ---

    [Theory]
    [InlineData("<br/>Line break", "Line break")]
    [InlineData("<img src='test.png'/>Text", "Text")]
    [InlineData("Text<", "Text<")]
    [InlineData("<>Empty tag</>more", "<>Empty tagmore")]
    [InlineData("&amp; &lt; &gt;", "&amp; &lt; &gt;")]  // doesn't decode entities
    public void HtmlStripper_EdgeCases(string input, string expected)
    {
        var stripper = new HtmlStripper();
        Assert.Equal(expected, stripper.Process(input));
    }

    [Fact]
    public void HtmlStripper_ComplexNestedTags()
    {
        var stripper = new HtmlStripper();
        var result = stripper.Process("<div class='dialog'><span style='color:red'><b>Bold text</b></span></div>");
        Assert.Equal("Bold text", result);
    }

    // --- PhoneticReplacer edge cases ---

    [Fact]
    public void PhoneticReplacer_MultipleReplacementsInOneLine()
    {
        var replacer = new PhoneticReplacer(new Dictionary<string, string>
        {
            { @"\bNasher\b", "Nash-er" },
            { @"\bAribeth\b", "Ah-ri-beth" },
            { @"\bTyr\b", "Teer" }
        });

        var result = replacer.Process("Nasher and Aribeth pray to Tyr");
        Assert.Equal("Nash-er and Ah-ri-beth pray to Teer", result);
    }

    [Fact]
    public void PhoneticReplacer_DoesNotReplacePartialMatch()
    {
        var replacer = new PhoneticReplacer(new Dictionary<string, string>
        {
            { @"\bHelm\b", "Helm" }
        });

        // "Helmite" should not be affected by \bHelm\b because of word boundary
        var result = replacer.Process("The Helmite priest");
        Assert.Equal("The Helmite priest", result);
    }

    [Fact]
    public void PhoneticReplacer_EmptyDictionary()
    {
        var replacer = new PhoneticReplacer(new Dictionary<string, string>());
        Assert.Equal("Unchanged text", replacer.Process("Unchanged text"));
    }

    [Fact]
    public void PhoneticReplacer_NullInput_ReturnsNull()
    {
        var replacer = new PhoneticReplacer(new Dictionary<string, string>
        {
            { @"\bTest\b", "Replaced" }
        });
        Assert.Null(replacer.Process(null!));
    }

    [Fact]
    public void PhoneticReplacer_CyrillicText_Passthrough()
    {
        var replacer = new PhoneticReplacer(new Dictionary<string, string>
        {
            { @"\bNasher\b", "Nash-er" }
        });

        // Cyrillic text should pass through unmodified
        Assert.Equal("Арибет: Добро пожаловать", replacer.Process("Арибет: Добро пожаловать"));
    }

    // --- WhitespaceNormalizer edge cases ---

    [Theory]
    [InlineData("\r\n\r\nWindows newlines\r\n", "Windows newlines")]
    [InlineData("mixed\r\nnew\nlines", "mixed new lines")]
    [InlineData("   ", "")]
    [InlineData("single", "single")]
    public void WhitespaceNormalizer_EdgeCases(string input, string expected)
    {
        var normalizer = new WhitespaceNormalizer();
        Assert.Equal(expected, normalizer.Process(input));
    }

    // --- Pipeline ordering ---

    [Fact]
    public void TextPipeline_EmptyProcessors_PassesThrough()
    {
        var pipeline = new TextPipeline.TextPipeline();
        Assert.Equal("Hello World", pipeline.Process("Hello World"));
    }

    [Fact]
    public void TextPipeline_SingleProcessor()
    {
        var pipeline = new TextPipeline.TextPipeline(new HtmlStripper());
        Assert.Equal("Hello", pipeline.Process("<b>Hello</b>"));
    }

    [Fact]
    public void TextPipeline_NullInput_ReturnsNull()
    {
        var pipeline = new TextPipeline.TextPipeline(
            new HtmlStripper(),
            new WhitespaceNormalizer()
        );
        Assert.Null(pipeline.Process(null!));
    }

    [Fact]
    public void TextPipeline_ProcessorOrder_Matters()
    {
        // PhoneticReplacer first, then HtmlStripper — the tag in replacement survives
        var pipeline1 = new TextPipeline.TextPipeline(
            new PhoneticReplacer(new Dictionary<string, string> { { @"\bX\b", "<replaced>" } }),
            new HtmlStripper()
        );
        // The replacement "<replaced>" gets stripped by HtmlStripper
        Assert.Equal("", pipeline1.Process("X"));

        // HtmlStripper first, then PhoneticReplacer — replacement doesn't get stripped
        var pipeline2 = new TextPipeline.TextPipeline(
            new HtmlStripper(),
            new PhoneticReplacer(new Dictionary<string, string> { { @"\bX\b", "<replaced>" } })
        );
        Assert.Equal("<replaced>", pipeline2.Process("X"));
    }

    // --- #4: PhoneticReplacer.FromJsonFile ---

    [Fact]
    public void PhoneticReplacer_FromJsonFile_LoadsAndApplies()
    {
        var jsonFile = Path.Combine(Path.GetTempPath(), $"gv_phonetic_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(jsonFile, """
            {
                "\\bNasher\\b": "Nash-er",
                "\\bTyr\\b": "Teer"
            }
            """);

            var replacer = PhoneticReplacer.FromJsonFile(jsonFile);

            Assert.Equal("Nash-er prays to Teer", replacer.Process("Nasher prays to Tyr"));
        }
        finally
        {
            File.Delete(jsonFile);
        }
    }

    [Fact]
    public void PhoneticReplacer_FromJsonFile_EmptyDict()
    {
        var jsonFile = Path.Combine(Path.GetTempPath(), $"gv_phonetic_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(jsonFile, "{}");
            var replacer = PhoneticReplacer.FromJsonFile(jsonFile);
            Assert.Equal("Unchanged", replacer.Process("Unchanged"));
        }
        finally
        {
            File.Delete(jsonFile);
        }
    }

    [Fact]
    public void PhoneticReplacer_FromJsonFile_MissingFile_Throws()
    {
        Assert.ThrowsAny<Exception>(() =>
            PhoneticReplacer.FromJsonFile("nonexistent_file.json"));
    }

    [Fact]
    public void PhoneticReplacer_FromJsonFile_InvalidJson_Throws()
    {
        var jsonFile = Path.Combine(Path.GetTempPath(), $"gv_phonetic_{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(jsonFile, "not valid json {{{");
            Assert.ThrowsAny<Exception>(() => PhoneticReplacer.FromJsonFile(jsonFile));
        }
        finally
        {
            File.Delete(jsonFile);
        }
    }
}
