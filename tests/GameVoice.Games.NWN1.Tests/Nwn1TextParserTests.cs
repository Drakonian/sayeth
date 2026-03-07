using GameVoice.Core.GameAdapter;
using GameVoice.Core.TTS;
using GameVoice.Games.NWN1;

namespace GameVoice.Games.NWN1.Tests;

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

    [Fact]
    public void Parse_CustomIgnoredPrefix()
    {
        _config.IgnoredPrefixes.Add("[Party]");
        var result = Parser.Parse("[Party] Player has joined.");
        Assert.Null(result);
    }
}
