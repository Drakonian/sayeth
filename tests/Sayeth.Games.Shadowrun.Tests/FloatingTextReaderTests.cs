using Sayeth.Core.TTS;
using static Sayeth.Games.Shadowrun.ShadowrunLineKind;

namespace Sayeth.Games.Shadowrun.Tests;

public class FloatingTextReaderTests
{
    private readonly Game _game = new Game().Attached();

    [Fact]
    public void Bubble_IsReportedOnce_WithTheCharacterUnderIt()
    {
        _game.Character("Guard", gender: 1);
        var mage = _game.Character("Security Mage", gender: 2);
        var bubble = _game.Bubble("Who's there?", mage);
        _game.ShowBubbles(bubble);

        Assert.Equal(new ShadowrunLine(Remark, "Who's there?", new ShadowrunSpeaker("Security Mage", VoiceType.Female)), Assert.Single(_game.Look()));
        _game.SetBubble(bubble, "lifetime", 3f);
        Assert.Empty(_game.Look());
    }

    [Fact]
    public void ReusedBubble_IsReportedAgain_EvenWithTheSameText()
    {
        var bubble = _game.Bubble("Hoi.", lifetime: 5);
        _game.ShowBubbles(bubble);
        Assert.Single(_game.Look());
        _game.SetBubble(bubble, "lifetime", 0.5f);
        Assert.Empty(_game.Look());

        _game.SetBubble(bubble, "lifetime", 5f);
        Assert.Single(_game.Look());

        _game.ShowBubbles();
        Assert.Empty(_game.Look());
        _game.SetBubble(bubble, "lifetime", 2f);
        _game.ShowBubbles(bubble);
        Assert.Single(_game.Look());
    }

    [Fact]
    public void BubblesOverOneCharacter_AreReportedAsEachAppears()
    {
        var first = _game.Bubble("One.");
        var second = _game.Bubble("Two.");
        _game.SetBubble(first, "queuedChild", second);
        _game.ShowBubbles(first, second);
        Assert.Equal("One.", Assert.Single(_game.Look()).Text);

        _game.SetBubble(first, "queuedChild", 0u);
        _game.ShowBubbles(second);
        Assert.Equal("Two.", Assert.Single(_game.Look()).Text);
    }

    [Fact]
    public void DelayedBubble_WaitsUntilItAppears()
    {
        var bubble = _game.Bubble("Later.");
        _game.SetBubble(bubble, "delayTime", 1.5f);
        _game.ShowBubbles(bubble);
        Assert.Empty(_game.Look());

        _game.SetBubble(bubble, "delayTime", -0.01f);
        Assert.Single(_game.Look());
    }

    [Fact]
    public void Description_IsNarration()
    {
        _game.ShowDescriptions(_game.Bubble("A rusty valve."));
        Assert.Equal(new ShadowrunLine(Narration, "A rusty valve."), Assert.Single(_game.Look()));
    }

    [Fact]
    public void RemarksDuringAConversation_AreNotReported_NotEvenLater()
    {
        _game.Open();
        _game.Say("Listen carefully.");
        _game.ShowBubbles(_game.Bubble("Fresh soykaf!"));
        Assert.Equal("Listen carefully.", Assert.Single(_game.Look()).Text);

        _game.Close();
        Assert.Empty(_game.Look());
    }
}
