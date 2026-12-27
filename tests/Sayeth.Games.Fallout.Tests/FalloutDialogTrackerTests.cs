using Sayeth.Games.Fallout;

namespace Sayeth.Games.Fallout.Tests;

/// <summary>Lines here are real ones captured from the live game.</summary>
public class FalloutDialogTrackerTests
{
    private const string Supplies = "You're welcome to take supplies if you need them.";
    private const string Nervous = "Well, everyone's pretty nervous, of course.";

    private readonly FalloutDialogTracker _tracker = new();

    private string? Show(int count, string text) =>
        _tracker.TryAccept(new FalloutReply(true, count, text), out var line) ? line : null;

    private void Close(int count, string text) =>
        Assert.False(_tracker.TryAccept(new FalloutReply(false, count, text), out _));

    [Fact]
    public void EachReply_IsSpokenOnce()
    {
        Assert.Equal(Supplies, Show(1, Supplies));
        Assert.Null(Show(1, Supplies));
        Assert.Equal(Nervous, Show(2, Nervous));
        Assert.Null(Show(2, Nervous));
    }

    [Fact]
    public void SameReplyAgain_IsSpokenAgainOnce()
    {
        Show(1, Supplies);

        Assert.Null(Show(2, ""));
        var spoken = Enumerable.Range(0, 5).Select(_ => Show(2, Supplies)).Where(l => l != null);

        Assert.Equal([Supplies], spoken);
    }

    [Fact]
    public void ReplyCountedBeforeItsTextArrives_OldTextIsNotRepeated()
    {
        Show(1, Supplies);

        Assert.Null(Show(2, Supplies));
        Assert.Equal(Nervous, Show(2, Nervous));
        Assert.Null(Show(3, Nervous));
        Assert.Equal(Nervous, Show(3, Nervous));
    }

    [Fact]
    public void SameGreetingInNextConversation_IsSpoken()
    {
        Show(1, Supplies);
        Close(1, Supplies);

        Assert.Equal(Supplies, Show(1, Supplies));
    }

    [Fact]
    public void TextLeftFromLastConversation_IsNotSpoken()
    {
        Close(4, Supplies);
        Assert.Null(Show(1, ""));
        Assert.Equal(Nervous, Show(1, Nervous));
    }

    [Fact]
    public void AboutAnswer_IsSpokenAndReturningToTheReplyIsNot()
    {
        Show(1, Supplies);

        Assert.Equal(Nervous, Show(1, Nervous));
        Assert.Null(Show(1, Supplies));
        Assert.Equal(Nervous, Show(1, Nervous));
    }

    [Fact]
    public void LineOnScreenAtAttach_IsNotSpoken()
    {
        _tracker.Prime(new FalloutReply(true, 2, Supplies));

        Assert.Null(Show(2, Supplies));
        Assert.Equal(Nervous, Show(3, Nervous));
    }

    [Fact]
    public void LineLeftOverAtAttach_IsSpokenWhenAConversationShowsIt()
    {
        _tracker.Prime(new FalloutReply(false, 1, Supplies));

        Assert.Equal(Supplies, Show(1, Supplies));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A")]
    [InlineData("123 456 789")]
    [InlineData("!!! ... ???")]
    public void InvalidText_IsIgnoredWithoutForgettingTheLine(string text)
    {
        Show(1, Supplies);

        Assert.Null(Show(1, text));
        Assert.Null(Show(1, Supplies));
    }

    [Fact]
    public void LeadingAndTrailingWhitespace_IsTrimmed() =>
        Assert.Equal("Good day, Max Stone.", Show(1, "   Good day, Max Stone.  "));
}
