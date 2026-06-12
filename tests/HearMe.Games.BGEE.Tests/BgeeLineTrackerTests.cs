using HearMe.Games.BGEE;

namespace HearMe.Games.BGEE.Tests;

public class BgeeLineTrackerTests
{
    private long _now;
    private readonly BgeeLineTracker _tracker;

    public BgeeLineTrackerTests()
    {
        _tracker = new BgeeLineTracker(() => _now);
    }

    private void AdvanceTime(long ms) => _now += ms;

    private static BgeeDialogLine L(string speaker, string text) => new(speaker, text, "ffbed7d7");

    [Fact]
    public void TakeNew_FirstBlob_AllLinesAreNew()
    {
        var result = _tracker.TakeNew([L("Imoen", "Heya!"), L("Gorion", "We must go.")]);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void TakeNew_SameBlobAgain_NothingNew()
    {
        var blob = new[] { L("Imoen", "Heya!"), L("Gorion", "We must go.") };

        _tracker.TakeNew(blob);
        AdvanceTime(10_000);
        var result = _tracker.TakeNew(blob);

        Assert.Empty(result);
    }

    [Fact]
    public void TakeNew_StaleShorterCopy_NothingNew()
    {
        _tracker.TakeNew([L("Imoen", "Heya!"), L("Gorion", "We must go.")]);
        AdvanceTime(10_000);

        // An older copy of the history that's missing the last line
        var result = _tracker.TakeNew([L("Imoen", "Heya!")]);

        Assert.Empty(result);
    }

    [Fact]
    public void TakeNew_GrownCopy_OnlyAppendedLinesAreNew()
    {
        _tracker.TakeNew([L("Imoen", "Heya!")]);
        AdvanceTime(10_000);

        var result = _tracker.TakeNew([L("Imoen", "Heya!"), L("Gorion", "We must go.")]);

        Assert.Single(result);
        Assert.Equal("We must go.", result[0].Text);
    }

    [Fact]
    public void TakeNew_LegitimateRepeat_IsSpokenAgain()
    {
        var prompt = L("Tutor", "What more would you like to know?");
        var q1 = L("Drakonian", "Tell me about Armor Class.");
        var a1 = L("Tutor", "Armor Class is your overall defensive rating.");
        _tracker.TakeNew([q1, a1, prompt]);
        AdvanceTime(10_000);

        // The conversation continues and the prompt repeats — a real repeat
        var q2 = L("Drakonian", "Tell me about THAC0.");
        var a2 = L("Tutor", "THAC0 is the number your attack roll must meet.");
        var result = _tracker.TakeNew([q1, a1, prompt, q2, a2, prompt]);

        Assert.Equal(3, result.Count);
        Assert.Equal(q2.Text, result[0].Text);
        Assert.Equal(a2.Text, result[1].Text);
        Assert.Equal(prompt.Text, result[2].Text);
    }

    [Fact]
    public void TakeNew_AnswerHeardInEarlierConversation_IsSpokenAgain()
    {
        // The trimming case that broke occurrence counting: an answer consumed
        // many times before must still be spoken when it reappears after the
        // game trimmed old lines out of the history window
        var q = L("Drakonian", "What can you tell me about fighting?");
        var a = L("Tutor", "To attack, select your weapon and your target.");
        var prompt = L("Tutor", "What more would you like to know?");
        _tracker.TakeNew([q, a, prompt, q, a, prompt]);
        AdvanceTime(10_000);

        // History trimmed from the front; the same exchange happens again
        var result = _tracker.TakeNew([q, a, prompt, q, a, prompt, q, a, prompt]);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public void TakeNew_PhantomEchoWithinWindow_IsSuppressed()
    {
        var q = L("Drakonian", "Tell me about Saving Throws.");
        var prompt = L("Tutor", "What more would you like to know?");
        _tracker.TakeNew([q, prompt]);
        AdvanceTime(2_000);

        // A second copy briefly contains the dialog-box line one extra time
        var result = _tracker.TakeNew([q, prompt, prompt]);

        Assert.Empty(result);
    }

    [Fact]
    public void TakeNew_RepeatAfterEchoWindow_IsSpoken()
    {
        var q = L("Drakonian", "Tell me about Saving Throws.");
        var prompt = L("Tutor", "What more would you like to know?");
        _tracker.TakeNew([q, prompt]);
        AdvanceTime(5_000);

        var result = _tracker.TakeNew([q, prompt, prompt]);

        Assert.Single(result);
    }

    [Fact]
    public void TakeNew_TrimmedHistory_DoesNotRereadOldLines()
    {
        _tracker.TakeNew([L("A", "One."), L("B", "Two."), L("C", "Three.")]);
        AdvanceTime(10_000);

        // History trimmed from the front plus one new line
        var result = _tracker.TakeNew([L("B", "Two."), L("C", "Three."), L("D", "Four.")]);

        Assert.Single(result);
        Assert.Equal("Four.", result[0].Text);
    }

    [Fact]
    public void TakeNew_ShortDialogBoxCopy_DoesNotLoseContext()
    {
        // A short copy (the dialog box's own buffer) extends the stream...
        _tracker.TakeNew([L("A", "One."), L("B", "Two."), L("C", "Three."), L("D", "Four."), L("E", "Five.")]);
        AdvanceTime(10_000);
        var shortCopy = _tracker.TakeNew([L("E", "Five."), L("F", "Six.")]);
        Assert.Single(shortCopy);
        Assert.Equal("Six.", shortCopy[0].Text);
        AdvanceTime(10_000);

        // ...and an older full copy arriving afterwards must not re-read —
        // the tail still knows the full context including the short copy's line
        var result = _tracker.TakeNew([L("A", "One."), L("B", "Two."), L("C", "Three."), L("D", "Four."), L("E", "Five.")]);

        Assert.Empty(result);
    }

    [Fact]
    public void Reset_ClearsKnownHistory()
    {
        _tracker.TakeNew([L("Imoen", "Heya!")]);
        AdvanceTime(10_000);
        _tracker.Reset();

        var result = _tracker.TakeNew([L("Imoen", "Heya!")]);

        Assert.Single(result);
    }
}
