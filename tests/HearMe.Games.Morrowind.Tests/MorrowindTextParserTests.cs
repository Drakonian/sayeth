using HearMe.Games.Morrowind;

namespace HearMe.Games.Morrowind.Tests;

public class MorrowindTextParserTests
{
    // Real rendered copy captured from Morrowind memory: leading topic linked,
    // newline mid-sentence
    private const string RenderedDaedra =
        "@Daedra#? You know what they are, right? Well, @Daedric# @shrines# are where " +
        "@Daedra cults# worship @Daedra#. @Bad people# who summon @bad Daedra#. Stay away from\n" +
        "them. Why? Because @Daedra# are nasty. And the folks that worship them are even nastier.";

    private const string DaedraNormalized =
        "Daedra? You know what they are, right? Well, Daedric shrines are where " +
        "Daedra cults worship Daedra. Bad people who summon bad Daedra. Stay away from " +
        "them. Why? Because Daedra are nasty. And the folks that worship them are even nastier.";

    [Fact]
    public void StripsHyperlinkMarkupAndCollapsesWhitespace()
    {
        Assert.True(MorrowindTextParser.TryNormalizeDialog(RenderedDaedra, out var norm));
        Assert.Equal(DaedraNormalized, norm);
    }

    [Fact]
    public void NearDuplicateCopies_NormalizeToSameDedupKey()
    {
        // The engine keeps several processing-stage copies with different amounts
        // of markup; all must collapse to one key so a response is spoken once
        const string partialMarkup =
            "Daedra? You know what they are, right? Well, @Daedric# shrines are where " +
            "@Daedra cults# worship Daedra. @Bad people# who summon @bad Daedra#. Stay away from " +
            "them. Why? Because Daedra are nasty. And the folks that worship them are even nastier.";

        Assert.True(MorrowindTextParser.TryNormalizeDialog(RenderedDaedra, out var a));
        Assert.True(MorrowindTextParser.TryNormalizeDialog(partialMarkup, out var b));
        Assert.Equal(a, b);
    }

    [Fact]
    public void MultiWordTopicLink_KeepsInnerWords()
    {
        Assert.True(MorrowindTextParser.TryNormalizeDialog(
            "You should report to @Caius Cosades# over in @Balmora# right away.", out var norm));
        Assert.Contains("report to Caius Cosades over in Balmora", norm);
    }

    [Fact]
    public void PlainEsmText_WithoutMarkup_IsRejected()
    {
        // The raw ESM response (no @...# markup) is always resident; it must not
        // leak, or every loaded dialogue line would be spoken
        const string plain =
            "Daedra? You know what they are, right? Well, Daedric shrines are where Daedra cults worship Daedra.";
        Assert.False(MorrowindTextParser.TryNormalizeDialog(plain, out _));
    }

    [Fact]
    public void JournalOrBookHtml_IsRejected()
    {
        const string journal = "My @orders# are to go to the town of @Balmora#<BR>in @Vvardenfell District#.";
        Assert.False(MorrowindTextParser.TryNormalizeDialog(journal, out _));
    }

    [Fact]
    public void BinaryNoise_WithLinkPattern_IsRejected()
    {
        // Texture/colour data is full of 0xFF and can contain a stray "@..#"
        const string noise = "aa bb cc dd @xx# ÿÿÿÿÿÿÿÿÿÿÿÿÿÿÿÿÿÿÿÿ";
        Assert.False(MorrowindTextParser.TryNormalizeDialog(noise, out _));
    }

    [Fact]
    public void TooShort_IsRejected()
    {
        Assert.False(MorrowindTextParser.TryNormalizeDialog("@Yes# indeed.", out _));
    }

    [Fact]
    public void ShortGreetingWithLink_IsAccepted()
    {
        Assert.True(MorrowindTextParser.TryNormalizeDialog(
            "I'm an officer of the @Imperial Legion#. Move along.", out var norm));
        Assert.Equal("I'm an officer of the Imperial Legion. Move along.", norm);
    }

    private const string FullDaedra =
        "Daedra? You know what they are, right? Well, Daedric shrines are where Daedra cults worship Daedra.";

    [Fact]
    public void IsFragment_LeadingTruncatedSuffix_IsFragment()
    {
        // The exact fragments seen in memory: same line missing its first chars
        Assert.True(MorrowindTextParser.IsFragment(
            "You know what they are, right? Well, Daedric shrines are where Daedra cults worship Daedra.",
            new[] { FullDaedra }));
        Assert.True(MorrowindTextParser.IsFragment(
            "u know what they are, right? Well, Daedric shrines are where Daedra cults worship Daedra.",
            new[] { FullDaedra }));
    }

    [Fact]
    public void IsFragment_TrailingTruncatedPrefix_IsFragment()
    {
        Assert.True(MorrowindTextParser.IsFragment("Daedra? You know what they are, right?", new[] { FullDaedra }));
    }

    [Fact]
    public void IsFragment_DistinctLine_IsNotFragment()
    {
        Assert.False(MorrowindTextParser.IsFragment(
            "I'm an officer of the Imperial Legion. Move along.", new[] { FullDaedra }));
    }

    [Fact]
    public void IsFragment_EqualOrLonger_IsNotFragment()
    {
        Assert.False(MorrowindTextParser.IsFragment(FullDaedra, new[] { FullDaedra }));
        Assert.False(MorrowindTextParser.IsFragment(FullDaedra + " More text here for length.", new[] { FullDaedra }));
    }
}
