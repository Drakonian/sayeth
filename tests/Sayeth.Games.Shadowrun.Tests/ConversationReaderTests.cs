using Sayeth.Core.TTS;
using static Sayeth.Games.Shadowrun.ShadowrunLineKind;

namespace Sayeth.Games.Shadowrun.Tests;

public class ConversationReaderTests
{
    private static Game Talking(uint owner = 0)
    {
        var game = new Game().Attached();
        game.Open(owner);
        return game;
    }

    [Fact]
    public void NewLine_IsReportedOnce()
    {
        var game = Talking();
        game.Say("Eiger, are you in position?");

        Assert.Equal(new ShadowrunLine(Dialogue, "Eiger, are you in position?"), Assert.Single(game.Look()));
        Assert.Empty(game.Look());
    }

    [Fact]
    public void LineOnScreenWhenAttaching_IsNotReported()
    {
        var game = new Game();
        game.Open();
        game.Say("Old news.");

        Assert.Empty(game.Look());
        Assert.Empty(game.Look());

        game.Say("Something new.");
        Assert.Equal("Something new.", Assert.Single(game.Look()).Text);
    }

    [Fact]
    public void TranslatedText_IsReadAsDisplayed()
    {
        var game = Talking();
        game.Show(game.Node("Hello, Schäfer."), "Привіт, Schäfer. 你好");

        Assert.Equal("Привіт, Schäfer. 你好", Assert.Single(game.Look()).Text);
    }

    [Fact]
    public void LineLeadingBackToItself_IsReportedAgain()
    {
        var game = Talking();
        var question = game.Node("What do you need?", answers: 2);
        game.Show(question, "What do you need?", "Nothing.", "Repeat that.");
        Assert.Single(game.Look());

        game.Show(question, "What do you need?", "Nothing.", "Repeat that.");
        Assert.Single(game.Look());
    }

    [Fact]
    public void SameWordsInAnotherLine_AreReportedAgain()
    {
        var game = Talking();
        game.Say("Hm.");
        Assert.Single(game.Look());
        game.Say("Hm.");
        Assert.Single(game.Look());
    }

    [Fact]
    public void SameConversationStartedAgain_IsReportedAgain()
    {
        var game = Talking();
        var greeting = game.Node("Hoi.");
        game.Show(greeting, "Hoi.");
        Assert.Single(game.Look());

        game.Close();
        Assert.Empty(game.Look());
        game.Open();
        game.Show(greeting, "Hoi.");
        Assert.Single(game.Look());
    }

    [Fact]
    public void PreviousTextUnderTheNextLine_IsNotReported()
    {
        var game = Talking();
        game.Say("First.", "Go on.");
        Assert.Single(game.Look());

        // The game has moved on, but not put up the new text yet
        var next = game.Node("Second.");
        game.SetWindow("responseList", Array.Empty<uint>());
        game.SetWindow("currentNode", next);
        Assert.Empty(game.Look());

        game.SetWindow("waitForContinue", true);
        Assert.Empty(game.LookOnce());
        game.Show(next, "Second.");
        Assert.Empty(game.LookOnce());
        Assert.Equal("Second.", Assert.Single(game.LookOnce()).Text);
    }

    [Fact]
    public void LineWithoutText_LeavesThePreviousOneAlone()
    {
        var game = Talking();
        game.Say("Choose.", "Yes.");
        Assert.Single(game.Look());

        game.Show(game.Node("", answers: 1), "Choose.", "Really?");
        Assert.Empty(game.Look());
    }

    [Fact]
    public void AnswersDisappearing_DoNotRepeatTheLine()
    {
        var game = Talking();
        game.Say("Enter the code.", "Leave.");
        game.SetWindow("responseInput", 0x1234u);
        Assert.Single(game.Look());

        game.SetWindow("responseList", Array.Empty<uint>());
        Assert.Empty(game.Look());
    }

    [Theory]
    [InlineData(1, "", VoiceType.Male)]
    [InlineData(2, "", VoiceType.Female)]
    [InlineData(1, "npc_humanfemale_disguised", VoiceType.Male)]
    [InlineData(0, "npc_humanfemale_alicesim", VoiceType.Female)]
    [InlineData(0, "NPC_ElfMale_MagicDealer", VoiceType.Male)]
    [InlineData(0, "generic_drone_apex", VoiceType.Male)]
    [InlineData(0, "generic_static_blank", VoiceType.Narrator)]
    [InlineData(0, "", VoiceType.Narrator)]
    public void Speaker_VoiceComesFromTheBodyThenThePortrait(int gender, string portrait, VoiceType voice)
    {
        var game = new Game().Attached();
        game.Open(game.Character("Someone", gender, portrait));
        game.Say("Hoi, chummer.");

        Assert.Equal(new ShadowrunSpeaker("Someone", voice), Assert.Single(game.Look()).Speaker);
    }

    [Fact]
    public void Speaker_IsWhoeverTheLineNames()
    {
        var game = new Game().Attached();
        var monika = game.Character("Monika", gender: 2);
        game.Character("Dietrich", gender: 1, tag: "isDietrich");
        game.Character("Glory", gender: 2, id: "524b3b25");
        game.Open(monika);

        game.Show(game.Node("Ja.", sourceTag: "isDietrich"), "Ja.");
        Assert.Equal("Dietrich", Assert.Single(game.Look()).Speaker?.Name);
        game.Show(game.Node("Ready.", sourceId: "524b3b25"), "Ready.");
        Assert.Equal("Glory", Assert.Single(game.Look()).Speaker?.Name);
        game.Show(game.Node("Let's go.", sourceTag: "isNotHere"), "Let's go.");
        Assert.Equal("Monika", Assert.Single(game.Look()).Speaker?.Name);
    }

    [Fact]
    public void NarratorsLine_HasNoSpeaker_UnlessTheGameShowsAFace()
    {
        var game = new Game().Attached();
        game.Open(game.Character("Monika", gender: 2));

        game.Show(game.Node("The wall is crumbling.", Game.GmVoice), "{{EDD085}}[The wall is crumbling.]{{-}}");
        Assert.Null(Assert.Single(game.Look()).Speaker);
        game.Show(game.Node("{{GM}}A chirp.{{/GM}} Hurry!", Game.GmSpeakerVoice), "{{EDD085}}[{{EDD085}}A chirp.]{{-}} Hurry!{{-}}");
        Assert.Equal("Monika", Assert.Single(game.Look()).Speaker?.Name);
    }

    [Fact]
    public void PickedAnswer_ComesWithTheLineThatFollows()
    {
        var game = Talking();
        var question = game.Node("Ready?", answers: 3);
        var links = new MonoReader(game.Memory.Read).Items(question, "_branches");
        game.Show(question, "Ready?", "No.", "Yes.", "Maybe.");
        Assert.Single(game.Look());

        game.Pick(links[1]);
        Assert.Empty(game.Look());
        game.Say("Then we go.");

        Assert.Equal([new ShadowrunLine(PlayerReply, "Yes."), new ShadowrunLine(Dialogue, "Then we go.")], game.Look());
    }

    [Fact]
    public void AnswerThatEndsTheConversation_IsReportedWhenItCloses()
    {
        var game = Talking();
        var question = game.Node("Anything else?", answers: 1);
        game.Show(question, "Anything else?", "Goodbye.");
        Assert.Single(game.Look());

        game.Pick(new MonoReader(game.Memory.Read).Items(question, "_branches")[0]);
        Assert.Empty(game.Look());
        game.Close();

        Assert.Equal(new ShadowrunLine(PlayerReply, "Goodbye."), Assert.Single(game.Look()));
    }

    [Fact]
    public void WindowFromAnEarlierScene_IsIgnored()
    {
        var game = Talking();
        game.Say("From another scene.");
        var window = new MonoReader(game.Memory.Read).Static("ConversationManager", "_instance");
        game.Memory.Destroy(window, "ConversationManager");

        Assert.Empty(game.Look());
    }
}
