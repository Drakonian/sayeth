using Sayeth.Games.Fallout1;

namespace Sayeth.Games.Fallout1.Tests;

/// <summary>
/// The tracker turns raw reads of the fixed reply buffer into speak/skip
/// decisions. Strings here are real lines captured from the live game.
/// </summary>
public class FalloutDialogTrackerTests
{
    [Fact]
    public void FirstLine_IsAccepted()
    {
        var tracker = new FalloutDialogTracker();

        Assert.True(tracker.TryAccept("You're welcome to take supplies if you need them.", out var line));
        Assert.Equal("You're welcome to take supplies if you need them.", line);
    }

    [Fact]
    public void SameLineTwice_IsAcceptedOnce()
    {
        var tracker = new FalloutDialogTracker();
        tracker.TryAccept("Well, everyone's pretty nervous, of course.", out _);

        Assert.False(tracker.TryAccept("Well, everyone's pretty nervous, of course.", out _));
    }

    [Fact]
    public void ChangedLine_IsAccepted()
    {
        var tracker = new FalloutDialogTracker();
        tracker.TryAccept("You're welcome to take supplies if you need them.", out _);

        Assert.True(tracker.TryAccept("Well, everyone's pretty nervous, of course.", out var line));
        Assert.Equal("Well, everyone's pretty nervous, of course.", line);
    }

    [Fact]
    public void PrimedBaseline_IsNotSpoken()
    {
        var tracker = new FalloutDialogTracker();
        tracker.Prime("Hi. How have things been lately?");

        Assert.False(tracker.TryAccept("Hi. How have things been lately?", out _));
        Assert.True(tracker.TryAccept("You're welcome to take supplies.", out _));
    }

    [Fact]
    public void PrimingInvalidBaseline_StillSpeaksFirstRealLine()
    {
        var tracker = new FalloutDialogTracker();
        tracker.Prime("");

        Assert.True(tracker.TryAccept("First real dialogue line.", out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A")]
    [InlineData("123 456 789")]
    [InlineData("!!! ... ???")]
    public void InvalidReads_AreRejected(string? raw)
    {
        var tracker = new FalloutDialogTracker();

        Assert.False(tracker.TryAccept(raw, out _));
    }

    [Fact]
    public void GarbageReadBetweenIdenticalLines_DoesNotRepeat()
    {
        var tracker = new FalloutDialogTracker();
        Assert.True(tracker.TryAccept("You see the water guard.", out _));

        // A transient invalid read must not clear the baseline...
        Assert.False(tracker.TryAccept("", out _));
        // ...so the same line reappearing is still a re-read, not new speech
        Assert.False(tracker.TryAccept("You see the water guard.", out _));
    }

    [Fact]
    public void LeadingAndTrailingWhitespace_IsTrimmed()
    {
        var tracker = new FalloutDialogTracker();

        Assert.True(tracker.TryAccept("   Good day, Max Stone.  ", out var line));
        Assert.Equal("Good day, Max Stone.", line);
    }
}
