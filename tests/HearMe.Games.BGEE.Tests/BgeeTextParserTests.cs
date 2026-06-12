using HearMe.Core.GameAdapter;
using HearMe.Core.TTS;
using HearMe.Games.BGEE;

namespace HearMe.Games.BGEE.Tests;

public class BgeeTextParserTests
{
    private readonly BgeeConfig _config = new();
    private BgeeTextParser Parser => new(_config);

    private BgeeTextParser ParserWithVoiceMap => new(_config, new Dictionary<string, VoiceType>
    {
        ["Imoen"] = VoiceType.Female,
        ["Minsc"] = VoiceType.Male,
        ["Jaheira"] = VoiceType.Female,
        ["Viconia"] = VoiceType.Female,
        ["Edwin"] = VoiceType.Male
    });

    // --- Dialog parsing ---

    [Fact]
    public void Parse_NpcDialog()
    {
        var result = Parser.Parse("[2026-03-22 12:00:00] [DIALOG] Imoen: Heya! It's me, Imoen!");
        Assert.NotNull(result);
        Assert.Equal("Heya! It's me, Imoen!", result.Text);
        Assert.Equal(TextEventType.Dialog, result.Type);
    }

    [Fact]
    public void Parse_NpcDialog_WithVoiceMap()
    {
        var result = ParserWithVoiceMap.Parse("[2026-03-22 12:00:00] [DIALOG] Imoen: Heya!");
        Assert.NotNull(result);
        Assert.Equal(VoiceType.Female, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_NpcDialog_UnknownSpeaker_DefaultsMale()
    {
        var result = ParserWithVoiceMap.Parse("[2026-03-22 12:00:00] [DIALOG] Gorion: Run child!");
        Assert.NotNull(result);
        Assert.Equal(VoiceType.Male, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_DialogWithoutSpeaker()
    {
        var result = Parser.Parse("[2026-03-22 12:00:00] [DIALOG] The door is locked.");
        Assert.NotNull(result);
        Assert.Equal("The door is locked.", result.Text);
        Assert.Equal(VoiceType.Narrator, result.SuggestedVoice);
    }

    // --- Player choices ---

    [Fact]
    public void Parse_PlayerReply()
    {
        _config.ReadPlayerChoices = true;
        var parser = new BgeeTextParser(_config);
        var result = parser.Parse("[2026-03-22 12:00:00] [REPLY] I will help you.");
        Assert.NotNull(result);
        Assert.Equal("I will help you.", result.Text);
        Assert.Equal(VoiceType.Protagonist, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_PlayerReply_DisabledByConfig()
    {
        _config.ReadPlayerChoices = false;
        var parser = new BgeeTextParser(_config);
        var result = parser.Parse("[2026-03-22 12:00:00] [REPLY] I will help you.");
        Assert.Null(result);
    }

    // --- Narration ---

    [Fact]
    public void Parse_Narration()
    {
        var result = Parser.Parse("[2026-03-22 12:00:00] [NARRATOR] The wind howls through the trees.");
        Assert.NotNull(result);
        Assert.Equal("The wind howls through the trees.", result.Text);
        Assert.Equal(TextEventType.Narration, result.Type);
        Assert.Equal(VoiceType.Narrator, result.SuggestedVoice);
    }

    // --- Journal ---

    [Fact]
    public void Parse_Journal_DisabledByDefault()
    {
        var result = Parser.Parse("[2026-03-22 12:00:00] [JOURNAL] Quest updated: Find the missing caravan.");
        Assert.Null(result);
    }

    [Fact]
    public void Parse_Journal_WhenEnabled()
    {
        _config.ReadJournalEntries = true;
        var parser = new BgeeTextParser(_config);
        var result = parser.Parse("[2026-03-22 12:00:00] [JOURNAL] Quest updated: Find the missing caravan.");
        Assert.NotNull(result);
        Assert.Equal(TextEventType.Journal, result.Type);
    }

    // --- Combat filtering ---

    [Theory]
    [InlineData("[2026-03-22 12:00:00] [DIALOG] Minsc: attack roll 15")]
    [InlineData("[2026-03-22 12:00:00] [DISPLAY] 6 damage")]
    [InlineData("[2026-03-22 12:00:00] [DISPLAY] Imoen has died")]
    [InlineData("[2026-03-22 12:00:00] [DISPLAY] saving throw")]
    [InlineData("[2026-03-22 12:00:00] [DISPLAY] Acquired Item: Potion of Healing")]
    [InlineData("[2026-03-22 12:00:00] [DISPLAY] Resting for 8 hours")]
    [InlineData("[2026-03-22 12:00:00] [DISPLAY] Spell disrupted")]
    [InlineData("[2026-03-22 12:00:00] [DISPLAY] You cannot rest here")]
    public void Parse_CombatLine_ReturnsNull(string line)
    {
        var result = Parser.Parse(line);
        Assert.Null(result);
    }

    // --- Edge cases ---

    [Fact]
    public void Parse_EmptyLine_ReturnsNull()
    {
        Assert.Null(Parser.Parse(""));
        Assert.Null(Parser.Parse("   "));
        Assert.Null(Parser.Parse(null!));
    }

    [Fact]
    public void Parse_InvalidFormat_ReturnsNull()
    {
        Assert.Null(Parser.Parse("Just some random text"));
        Assert.Null(Parser.Parse("[no timestamp] [DIALOG] text"));
    }

    [Fact]
    public void Parse_UnknownLineType_ReturnsNull()
    {
        var result = Parser.Parse("[2026-03-22 12:00:00] [UNKNOWN] Something happened.");
        Assert.Null(result);
    }

    // --- Display/bark text ---

    [Fact]
    public void Parse_DisplayText()
    {
        var result = Parser.Parse("[2026-03-22 12:00:00] [DISPLAY] Minsc: Go for the eyes, Boo!");
        Assert.NotNull(result);
        Assert.Equal("Go for the eyes, Boo!", result.Text);
        Assert.Equal(TextEventType.Bark, result.Type);
    }
}
