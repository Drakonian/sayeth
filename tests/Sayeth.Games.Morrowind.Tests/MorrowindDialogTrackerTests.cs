namespace Sayeth.Games.Morrowind.Tests;

public class MorrowindDialogTrackerTests
{
    private readonly GameMemory _memory = new();
    private readonly MorrowindDialogTracker _tracker = new();

    private string[] Look() => [.. _tracker.TakeNew(_memory.Reader().Read()).Select(r => r.Text)];

    [Fact]
    public void SameTopicAskedAgain_IsNewAgain()
    {
        var greeting = _memory.Reply("Hello.");
        var (_, pane) = _memory.OpenDialog("Fargoth", 0, greeting);
        Assert.Equal(["Hello."], Look());
        Assert.Empty(Look());

        var first = _memory.Reply("I am a commoner.");
        _memory.SetChildren(pane, greeting, _memory.Header("my trade"), first);
        Assert.Equal(["I am a commoner."], Look());

        _memory.SetChildren(pane, greeting, first, _memory.Header("my trade"), _memory.Reply("I am a commoner."));
        Assert.Equal(["I am a commoner."], Look());
        Assert.Empty(Look());
    }

    [Fact]
    public void ReopenedDialog_AtTheSameAddress_IsNew()
    {
        _memory.OpenDialog("Fargoth", 0, _memory.Reply("Hello."));
        Assert.Equal(["Hello."], Look());
        var open = _memory.Reader().Read();

        Assert.Empty(_tracker.TakeNew(null));
        Assert.Empty(_tracker.TakeNew(null));

        Assert.Single(_tracker.TakeNew(open));
    }

    [Fact]
    public void OneFailedRead_DoesNotRepeatTheConversation()
    {
        _memory.OpenDialog("Fargoth", 0, _memory.Reply("Hello."));
        Look();

        _tracker.TakeNew(null);

        Assert.Empty(Look());
    }

    [Fact]
    public void AnotherWindow_StartsOver()
    {
        _memory.OpenDialog("Fargoth", 0, _memory.Reply("Hello."));
        Look();
        _memory.OpenDialog("Eldafire", 0, _memory.Reply("Good day."));

        Assert.Equal(["Good day."], Look());
    }
}
