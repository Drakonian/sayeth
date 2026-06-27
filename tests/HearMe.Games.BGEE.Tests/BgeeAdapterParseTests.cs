using HearMe.Games.BGEE;

namespace HearMe.Games.BGEE.Tests;

public class BgeeAdapterParseTests
{
    [Fact]
    public void GameName_ReflectsConfig()
    {
        var bg1 = new BgeeAdapter(new BgeeConfig());
        var bg2 = new BgeeAdapter(new BgeeConfig { GameName = "Baldur's Gate II: Enhanced Edition" });

        Assert.Equal("Baldur's Gate: Enhanced Edition", bg1.GameName);
        Assert.Equal("Baldur's Gate II: Enhanced Edition", bg2.GameName);
    }

    [Fact]
    public void ParseColorDialog_FullExchange_ReturnsAllPairsInOrder()
    {
        // Format as captured from live game memory
        var raw = "^0xff9aa2d5Drakonian^-: ^0xffd7c8a0A simple task.^-\n" +
                  "^0xff78c094Tutor^-: ^0xffbed7d7Hello, child. If you wish, I can advise you.^-";

        var lines = BgeeAdapter.ParseColorDialog(raw);

        Assert.Equal(2, lines.Count);
        Assert.Equal("Drakonian", lines[0].Speaker);
        Assert.Equal("A simple task.", lines[0].Text);
        Assert.Equal("Tutor", lines[1].Speaker);
        Assert.Equal("Hello, child. If you wish, I can advise you.", lines[1].Text);
    }

    [Fact]
    public void ParseColorDialog_CapturesSemanticTextColors()
    {
        var raw = "^0xff9aa2d5Drakonian^-: ^0xffd7c8a0A simple task.^-\n" +
                  "^0xff78c094Tutor^-: ^0xffbed7d7Hello, child!^-\n" +
                  "^0xffb7cadd" + "Gorion^-: ^0xffffb4b4Let's hurry, child! The night can only get worse.^-\n" +
                  "^0xffc8ffc8Journal updated:^- ^0xff96c8ffMy old friend Imoen pestered me today.^-";

        var lines = BgeeAdapter.ParseColorDialog(raw);

        Assert.Equal(4, lines.Count);
        Assert.Equal(BgeeAdapter.PlayerReplyTextColor, lines[0].TextColor);
        Assert.Equal("ffbed7d7", lines[1].TextColor);
        Assert.Equal(BgeeAdapter.OverheadTextColor, lines[2].TextColor);
        Assert.Equal(BgeeAdapter.JournalTextColor, lines[3].TextColor);
        Assert.Equal("Journal updated", lines[3].Speaker);
    }

    [Fact]
    public void ParseColorDialog_MultipleLinesFromOneSpeaker_AttributesAllToSpeaker()
    {
        var raw = "^0xff78c094Tutor^-: ^0xffbed7d7THAC0 is the number your attack roll must meet.^-" +
                  "^0xffbed7d7What more would you like to know?^-";

        var lines = BgeeAdapter.ParseColorDialog(raw);

        Assert.Equal(2, lines.Count);
        Assert.All(lines, l => Assert.Equal("Tutor", l.Speaker));
        Assert.Equal("What more would you like to know?", lines[1].Text);
    }

    [Fact]
    public void ParseColorDialog_SpeakerColon_IsStrippedForVoiceMapMatch()
    {
        var raw = "^0xff78c094Aribeth^-: ^0xffbed7d7Welcome, adventurer!^-";

        var lines = BgeeAdapter.ParseColorDialog(raw);

        Assert.Single(lines);
        Assert.Equal("Aribeth", lines[0].Speaker);
    }

    [Fact]
    public void ParseColorDialog_ShortTextAfterSpeaker_AttributedAsText()
    {
        var raw = "^0xff78c094Imoen^-: ^0xffbed7d7Hello there^-";

        var lines = BgeeAdapter.ParseColorDialog(raw);

        Assert.Single(lines);
        Assert.Equal("Imoen", lines[0].Speaker);
        Assert.Equal("Hello there", lines[0].Text);
    }

    [Fact]
    public void ParseColorDialog_ShortUnpunctuatedLine_FallsBackToText()
    {
        var raw = "^0xffbed7d7Hello there^-";

        var lines = BgeeAdapter.ParseColorDialog(raw, _ => false);

        Assert.Single(lines);
        Assert.Equal("", lines[0].Speaker);
        Assert.Equal("Hello there", lines[0].Text);
    }

    [Fact]
    public void ParseColorDialog_ShortLineMatchingKnownSpeaker_IsDropped()
    {
        var raw = "^0xff78c094Imoen^-";

        var lines = BgeeAdapter.ParseColorDialog(raw, name => name == "Imoen");

        Assert.Empty(lines);
    }

    [Fact]
    public void ParseColorDialog_DefiniteSpeakerAlone_DoesNotBecomeText()
    {
        // A trailing "Name:" with its text arriving in the next capture window
        var raw = "^0xff78c094Tutor^-: ";

        var lines = BgeeAdapter.ParseColorDialog(raw, _ => false);

        Assert.Empty(lines);
    }

    [Fact]
    public void ParseColorDialog_EmptyInput_ReturnsEmpty()
    {
        Assert.Empty(BgeeAdapter.ParseColorDialog(""));
    }
}

public class BgeeMechanicalLineTests
{
    [Theory]
    [InlineData("Priest of Oghma", "Cure Light Wounds : Drakonian")]
    [InlineData("", "Bless : Imoen")]
    [InlineData("Imoen", "Attacks Gibberling")]
    public void IsMechanicalLine_CombatAndCasting_Filtered(string speaker, string text)
    {
        Assert.True(BgeeTextParser.IsMechanicalLine(speaker, text));
    }

    [Theory]
    [InlineData("Gorion", "Listen carefully! If we ever become separated, go to the Friendly Arm Inn.")]
    [InlineData("Imoen", "You have time for a story today? No, I can tell you don't.")]
    [InlineData("", "Hello there")]
    // Dialogue ABOUT combat mechanics must not be eaten by the combat filter
    [InlineData("Tutor", "THAC0, or \"To Hit Armor Class Zero\", is the number your attack roll must meet or exceed to successfully hit a creature.")]
    [InlineData("Tutor", "Armor Class is your overall defensive rating. Your Armor Class is added to the attack roll of any creature attacking you.")]
    [InlineData("Tutor", "To attack friendly or neutral characters with blue or green foot circles, select your currently equipped weapon and then your desired target.")]
    public void IsMechanicalLine_RealDialog_NotFiltered(string speaker, string text)
    {
        Assert.False(BgeeTextParser.IsMechanicalLine(speaker, text));
    }
}
