using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;
using Sayeth.Games.NWN1;

namespace Sayeth.Games.NWN1.Tests;

public class Nwn1TextParserTests
{
    private readonly Nwn1Config _config = new();
    private Nwn1TextParser Parser => new(_config);

    private Nwn1TextParser ParserWithVoiceMap => new(_config, new Dictionary<string, VoiceType>
    {
        ["Aribeth"] = VoiceType.Female,
        ["Lady Aribeth"] = VoiceType.Female,
        ["Арибет"] = VoiceType.Female,
        ["Nasher"] = VoiceType.Male,
        ["Нашер"] = VoiceType.Male,
        ["Sharwyn"] = VoiceType.Female
    });

    [Fact]
    public void Parse_NpcDialog_WithTimestamp()
    {
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:00] Aribeth: Welcome to Neverwinter, adventurer.");

        Assert.NotNull(result);
        Assert.Equal("Welcome to Neverwinter, adventurer.", result.Text);
        Assert.Equal(TextEventType.Dialog, result.Type);
    }

    [Fact]
    public void Parse_NpcDialog_WithoutTimestamp()
    {
        var result = Parser.Parse("Aribeth: Welcome to Neverwinter, adventurer.");

        Assert.NotNull(result);
        Assert.Equal("Welcome to Neverwinter, adventurer.", result.Text);
        Assert.Equal(TextEventType.Dialog, result.Type);
    }

    [Fact]
    public void Parse_PlayerChoice_Ignored_ByDefault()
    {
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:05] You chose: I'm here to help.");

        Assert.Null(result);
    }

    [Fact]
    public void Parse_PlayerChoice_WhenEnabled()
    {
        _config.ReadPlayerChoices = true;
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:05] You chose: I'm here to help.");

        Assert.NotNull(result);
        Assert.Equal("I'm here to help.", result.Text);
        Assert.Equal(TextEventType.Dialog, result.Type);
        Assert.Equal(VoiceType.Protagonist, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_DmNarration()
    {
        var result = Parser.Parse("[DM] The door creaks open slowly.");

        Assert.NotNull(result);
        Assert.Equal("The door creaks open slowly.", result.Text);
        Assert.Equal(TextEventType.Narration, result.Type);
        Assert.Equal(VoiceType.Narrator, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_EmoteText()
    {
        var result = Parser.Parse("*The guard looks at you suspiciously*");

        Assert.NotNull(result);
        Assert.Equal("The guard looks at you suspiciously", result.Text);
        Assert.Equal(TextEventType.Bark, result.Type);
    }

    [Fact]
    public void Parse_IgnoredPrefix_Server()
    {
        var result = Parser.Parse("[Server] Player joined the game.");
        Assert.Null(result);
    }

    [Fact]
    public void Parse_IgnoredPrefix_Error()
    {
        var result = Parser.Parse("[Error] Something went wrong.");
        Assert.Null(result);
    }

    [Fact]
    public void Parse_SystemMessage_Ignored_ByDefault()
    {
        var result = Parser.Parse("Resting...");
        Assert.Null(result);
    }

    [Fact]
    public void Parse_SystemMessage_WhenEnabled()
    {
        _config.ReadSystemMessages = true;
        var result = Parser.Parse("Resting...");

        Assert.NotNull(result);
        Assert.Equal("Resting...", result.Text);
        Assert.Equal(TextEventType.System, result.Type);
    }

    [Fact]
    public void Parse_EmptyLine_ReturnsNull()
    {
        Assert.Null(Parser.Parse(""));
        Assert.Null(Parser.Parse("   "));
        Assert.Null(Parser.Parse(null!));
    }

    [Fact]
    public void Parse_DialogWithColonInText()
    {
        var result = Parser.Parse("Nasher: Listen: the city needs your help.");

        Assert.NotNull(result);
        Assert.Equal("Listen: the city needs your help.", result.Text);
    }

    // --- Voice map / gender detection ---

    [Fact]
    public void Parse_VoiceMap_FemaleNpc()
    {
        var result = ParserWithVoiceMap.Parse("Aribeth: Welcome to Neverwinter.");

        Assert.NotNull(result);
        Assert.Equal(VoiceType.Female, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_VoiceMap_MaleNpc()
    {
        var result = ParserWithVoiceMap.Parse("Nasher: The city is under attack.");

        Assert.NotNull(result);
        Assert.Equal(VoiceType.Male, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_VoiceMap_UnknownSpeaker_DefaultsMale()
    {
        var result = ParserWithVoiceMap.Parse("RandomGuard: Halt!");

        Assert.NotNull(result);
        Assert.Equal(VoiceType.Male, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_VoiceMap_CaseInsensitive()
    {
        var result = ParserWithVoiceMap.Parse("ARIBETH: Greetings.");

        Assert.NotNull(result);
        Assert.Equal(VoiceType.Female, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_VoiceMap_MultiWordName()
    {
        var result = ParserWithVoiceMap.Parse("Lady Aribeth: Follow me.");

        Assert.NotNull(result);
        Assert.Equal(VoiceType.Female, result.SuggestedVoice);
    }

    // --- Cyrillic dialog ---

    [Fact]
    public void Parse_CyrillicSpeaker()
    {
        var result = ParserWithVoiceMap.Parse("Арибет: Добро пожаловать в Невервинтер.");

        Assert.NotNull(result);
        Assert.Equal("Добро пожаловать в Невервинтер.", result.Text);
        Assert.Equal(VoiceType.Female, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_CyrillicMaleSpeaker()
    {
        var result = ParserWithVoiceMap.Parse("Нашер: Город в опасности.");

        Assert.NotNull(result);
        Assert.Equal("Город в опасности.", result.Text);
        Assert.Equal(VoiceType.Male, result.SuggestedVoice);
    }

    // --- Combat filtering (English) ---

    [Theory]
    [InlineData("[CHAT WINDOW TEXT] [Sat Mar  7 00:47:56] Eayle Smithdaughter attacks Aarin Gend : *hit* : (14 + 15 = 29)")]
    [InlineData("[CHAT WINDOW TEXT] [Sat Mar  7 00:47:56] Eayle Smithdaughter attacks Aarin Gend : *miss* : (9 + 5 = 14)")]
    [InlineData("[CHAT WINDOW TEXT] [Sat Mar  7 00:47:56] Eayle Smithdaughter damages Aarin Gend: 0 (0 Physical)")]
    [InlineData("[CHAT WINDOW TEXT] [Sat Mar  7 00:47:54] Eayle Smithdaughter : Initiative Roll : 9 : (10 - 1 = 9)")]
    [InlineData("You cannot damage your target with your currently equipped weapon!")]
    [InlineData("Saving Throw : Fortitude : *success* : (18 + 5 = 23)")]
    [InlineData("Cast Spell: Magic Missile")]
    [InlineData("Counterspell attempt")]
    [InlineData("Goblin : Immune to Critical Hits")]
    [InlineData("Dragon : Resisted Fire")]
    [InlineData("Acquired Item: Gold Necklace")]
    [InlineData("Acquired Item: Potion of Healing")]
    public void Parse_CombatLine_English_ReturnsNull(string line)
    {
        var result = Parser.Parse(line);
        Assert.Null(result);
    }

    // --- Combat filtering (Russian) ---

    [Theory]
    [InlineData("Игрок атакует Гоблина : *попадание* : (18 + 5 = 23)")]
    [InlineData("Игрок атакует Гоблина : *промах* : (5 + 3 = 8)")]
    [InlineData("Игрок наносит Гоблину урон: 12 (8 Физический)")]
    [InlineData("Бросок инициативы : 15 : (12 + 3 = 15)")]
    [InlineData("Спасбросок : Стойкость : *успех*")]
    [InlineData("Проверка навыка : Скрытность")]
    public void Parse_CombatLine_Russian_ReturnsNull(string line)
    {
        var config = new Nwn1Config { Language = "ru" };
        var parser = new Nwn1TextParser(config);
        var result = parser.Parse(line);
        Assert.Null(result);
    }

    // --- Combat filtering (Ukrainian) ---

    [Theory]
    [InlineData("Гравець атакує Гобліна : *влучення* : (18 + 5 = 23)")]
    [InlineData("Гравець атакує Гобліна : *промах* : (5 + 3 = 8)")]
    [InlineData("Гравець завдає Гобліну шкод: 12")]
    [InlineData("Кидок ініціативи : 15")]
    [InlineData("Рятівний кидок : Стійкість")]
    [InlineData("Перевірка навички : Непомітність")]
    public void Parse_CombatLine_Ukrainian_ReturnsNull(string line)
    {
        var config = new Nwn1Config { Language = "uk" };
        var parser = new Nwn1TextParser(config);
        var result = parser.Parse(line);
        Assert.Null(result);
    }

    // --- Dialog should NOT be filtered ---

    [Theory]
    [InlineData("Guard: You shall not pass!")]
    [InlineData("Aribeth: The plague attacks the city.")]  // contains "attacks" but not combat pattern
    [InlineData("[CHAT WINDOW TEXT] [Sat Mar  7 01:00:00] Nasher: We must save the city.")]
    public void Parse_RealDialog_NotFiltered(string line)
    {
        var result = Parser.Parse(line);
        Assert.NotNull(result);
        Assert.Equal(TextEventType.Dialog, result.Type);
    }

    // --- Real NWN1 log format ---

    [Fact]
    public void Parse_RealNwn1Timestamp_Format()
    {
        // Actual format observed in NWN1 EE logs
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Fri Mar  6 23:40:30] Fenthick: Praise Tyr for your arrival!");

        Assert.NotNull(result);
        Assert.Equal("Praise Tyr for your arrival!", result.Text);
        Assert.Equal(TextEventType.Dialog, result.Type);
    }

    [Fact]
    public void Parse_DmNarration_WithTimestamp()
    {
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Sat Mar  7 00:10:00] [DM] A cold wind sweeps through the hall.");

        Assert.NotNull(result);
        Assert.Equal("A cold wind sweeps through the hall.", result.Text);
        Assert.Equal(TextEventType.Narration, result.Type);
    }

    [Fact]
    public void Parse_Emote_WithTimestamp()
    {
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Sat Mar  7 00:12:00] *The merchant sighs heavily*");

        Assert.NotNull(result);
        Assert.Equal("The merchant sighs heavily", result.Text);
        Assert.Equal(TextEventType.Bark, result.Type);
    }

    // --- Edge cases ---

    [Fact]
    public void Parse_SpeakerNameWithSpaces()
    {
        var result = Parser.Parse("Aarin Gend: Report to me at the academy.");

        Assert.NotNull(result);
        Assert.Equal("Report to me at the academy.", result.Text);
    }

    [Fact]
    public void Parse_VeryLongDialogLine()
    {
        var longText = new string('A', 2000);
        var result = Parser.Parse($"Narrator: {longText}");

        Assert.NotNull(result);
        Assert.Equal(longText, result.Text);
    }

    [Theory]
    [InlineData("--------------------------------------")]
    [InlineData("Messages for: Mon Dec 28 11:57:12 2026")]
    [InlineData("[Mon Dec 28 11:57:23] ---- Server Options ----")]
    [InlineData("[Mon Dec 28 11:57:23] Max Players: 6")]
    [InlineData("[Mon Dec 28 11:57:23]  () Joined as Player 1")]
    [InlineData(@"[Mon Dec 28 11:57:23] Loading Module: 000003 - 444\Chapter 1")]
    [InlineData("[CHAT WINDOW TEXT] [Mon Dec 28 11:57:24] Loading Screen: Don't forget to stock up on ammunition.")]
    public void Parse_LinesLoggedWhileLoading_AreNotRead(string line)
    {
        var parser = new Nwn1TextParser(new Nwn1Config { ReadSystemMessages = true });

        Assert.Null(parser.Parse(line));
    }

    [Fact]
    public void Parse_CustomIgnoredPrefix()
    {
        _config.IgnoredPrefixes.Add("[Party]");
        var result = Parser.Parse("[Party] Player has joined.");
        Assert.Null(result);
    }

    // --- Mixed dialog/narration segment parsing ---

    [Fact]
    public void SplitSegments_PureText_NoQuotes_SingleSegment()
    {
        var segments = Nwn1TextParser.SplitSegments("Hello adventurer", VoiceType.Male);

        Assert.Single(segments);
        Assert.Equal("Hello adventurer", segments[0].Text);
        Assert.Equal(VoiceType.Male, segments[0].VoiceType);
    }

    [Fact]
    public void SplitSegments_SingleQuoted_SingleSegment()
    {
        // Entire text is quoted — still returns one segment (no narration)
        var segments = Nwn1TextParser.SplitSegments("\"I know the way\"", VoiceType.Female);

        Assert.Single(segments);
        Assert.Equal("I know the way", segments[0].Text);
        Assert.Equal(VoiceType.Female, segments[0].VoiceType);
    }

    [Fact]
    public void SplitSegments_MixedQuotedAndNarration()
    {
        // "I know" she smiles "so what?"
        var segments = Nwn1TextParser.SplitSegments(
            "\"I know\" she smiles \"so what?\"", VoiceType.Female);

        Assert.Equal(3, segments.Count);

        Assert.Equal("I know", segments[0].Text);
        Assert.Equal(VoiceType.Female, segments[0].VoiceType);

        Assert.Equal("she smiles", segments[1].Text);
        Assert.Equal(VoiceType.Narrator, segments[1].VoiceType);

        Assert.Equal("so what?", segments[2].Text);
        Assert.Equal(VoiceType.Female, segments[2].VoiceType);
    }

    [Fact]
    public void SplitSegments_NarrationBeforeAndAfterQuote()
    {
        // She looks at you "hello" and walks away
        var segments = Nwn1TextParser.SplitSegments(
            "She looks at you \"hello\" and walks away", VoiceType.Male);

        Assert.Equal(3, segments.Count);

        Assert.Equal("She looks at you", segments[0].Text);
        Assert.Equal(VoiceType.Narrator, segments[0].VoiceType);

        Assert.Equal("hello", segments[1].Text);
        Assert.Equal(VoiceType.Male, segments[1].VoiceType);

        Assert.Equal("and walks away", segments[2].Text);
        Assert.Equal(VoiceType.Narrator, segments[2].VoiceType);
    }

    [Fact]
    public void SplitSegments_MultipleQuotedNoNarration()
    {
        // "first" "second" — no narration between (just whitespace)
        var segments = Nwn1TextParser.SplitSegments(
            "\"first\" \"second\"", VoiceType.Male);

        Assert.Equal(2, segments.Count);
        Assert.Equal("first", segments[0].Text);
        Assert.Equal("second", segments[1].Text);
    }

    [Fact]
    public void Parse_MixedDialog_HasSegments()
    {
        var result = ParserWithVoiceMap.Parse(
            "Aribeth: \"I know\" she smiles \"so what?\"");

        Assert.NotNull(result);
        Assert.NotNull(result.Segments);
        Assert.Equal(3, result.Segments.Count);
        Assert.Equal(VoiceType.Female, result.Segments[0].VoiceType);
        Assert.Equal(VoiceType.Narrator, result.Segments[1].VoiceType);
        Assert.Equal(VoiceType.Female, result.Segments[2].VoiceType);
    }

    [Fact]
    public void Parse_PlainDialog_NoSegments()
    {
        // No quotes → no segments (null)
        var result = Parser.Parse("Guard: Halt, who goes there?");

        Assert.NotNull(result);
        Assert.Null(result.Segments);
    }

    [Fact]
    public void Parse_FullyQuotedDialog_NoSegments()
    {
        // Entire text is one quote → single segment, so Segments is null
        var result = Parser.Parse("Guard: \"Halt, who goes there?\"");

        Assert.NotNull(result);
        Assert.Null(result.Segments);
    }
}
