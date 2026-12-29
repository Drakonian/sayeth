using System.Text;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;
using Sayeth.Games.NWN1;
using static Sayeth.Games.NWN1.Tests.GameFiles;

namespace Sayeth.Games.NWN1.Tests;

public sealed class GameLinesTests : IDisposable
{
    private const ushort ConversationType = 2029;

    private readonly string _game = Directory.CreateTempSubdirectory("sayeth_nwn_").FullName;
    private readonly string _user = Directory.CreateTempSubdirectory("sayeth_nwnuser_").FullName;
    private readonly SpeakerVoices _voices = new(new Dictionary<string, VoiceType>
    {
        ["Tanarell"] = VoiceType.Male,
        ["Refugee"] = VoiceType.Female,
        ["Wolf"] = VoiceType.Male
    });

    static GameLinesTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public void Dispose()
    {
        Directory.Delete(_game, true);
        Directory.Delete(_user, true);
    }

    private void WriteCampaign(string file, params byte[][] conversations) =>
        Write(Module([.. conversations.Select(c => (ConversationType, c))]), _game, "data", "nwm", file);

    private void WriteTexts(string language, Encoding encoding, params string[] texts) =>
        Write(Tlk(encoding, texts), _game, "lang", language, "data", "dialog.tlk");

    private TextEvent? Parse(string line, string language = "en")
    {
        var parser = new Nwn1TextParser(new Nwn1Config { ReadSystemMessages = true }, _voices);
        parser.UseGameData(GameLines.Read(_game, _user, language));
        return parser.Parse($"[CHAT WINDOW TEXT] [Mon Dec 28 11:58:03] {line}");
    }

    private void WriteQuotingCampaign()
    {
        WriteTexts("en", Encoding.ASCII, "unused");
        WriteCampaign("XP2_Chapter1.nwm",
            Conversation(
                "This ancient-looking man appears ready for battle.",
                "\"Am I so old that I am of no use to anyone?\"",
                "\"Bah!\" He turns away.",
                "\"Leave me.\"",
                "<StartCheck>[Failure]</Start> He does not  believe you.",
                "He nods at <FirstName>."),
            Conversation("Where did my mommy go?"),
            Conversation("A large lever sits on the floor before you."),
            Conversation([.. Enumerable.Repeat<Name>("\"Well met.\"", 10)]));
    }

    [Theory]
    [InlineData("Tanarell: This ancient-looking man appears ready for battle.")]
    [InlineData("Tanarell: [Failure] He does not believe you.")]
    [InlineData("Tanarell: He does not believe you.")]
    [InlineData("Floor Lever: A large lever sits on the floor before you.")]
    [InlineData("Wolf Den: A large lever sits on the floor before you.")]
    public void Description_InACampaignThatQuotesSpeech_IsForTheNarrator(string line)
    {
        WriteQuotingCampaign();

        var result = Parse(line);

        Assert.Equal(VoiceType.Narrator, result!.SuggestedVoice);
        Assert.Equal(TextEventType.Narration, result.Type);
    }

    [Theory]
    [InlineData("Tanarell: \"Am I so old that I am of no use to anyone?\"", VoiceType.Male)]
    [InlineData("Refugee: Where did my mommy go?", VoiceType.Female)]
    [InlineData("Refugee: A line that is in none of the game's files.", VoiceType.Female)]
    public void Speech_KeepsTheCharactersVoice(string line, VoiceType voice)
    {
        WriteQuotingCampaign();

        Assert.Equal(voice, Parse(line)!.SuggestedVoice);
    }

    [Fact]
    public void CampaignThatDoesNotQuoteSpeech_KeepsTheCharactersVoice()
    {
        WriteTexts("en", Encoding.ASCII, "unused");
        WriteCampaign("Chapter1.nwm",
            Conversation("The \"justice\" of Tyr grips this city.", "I must go."),
            Conversation("Welcome.", "Who are you?", "Farewell."));

        Assert.Equal(VoiceType.Male, Parse("Tanarell: I must go.")!.SuggestedVoice);
    }

    [Fact]
    public void Description_IsRecognised_InHaksPlayerModulesAndTranslations()
    {
        var cp1251 = Encoding.GetEncoding(1251);
        WriteTexts("en", cp1251, "Старик готов к бою.", "\"Уходи.\"", "\"Прощай.\"");
        Write(Module((ConversationType, Conversation(0, 1, 2))), _game, "data", "hk", "km_resources.hak");
        Write(Module((ConversationType, Conversation("The door creaks.", "\"Go.\"", "\"Now.\""))), _user, "modules", "mine.mod");

        Assert.Equal(VoiceType.Narrator, Parse("Tanarell: Старик готов к бою.", "ru")!.SuggestedVoice);
        Assert.Equal(VoiceType.Narrator, Parse("Tanarell: The door creaks.")!.SuggestedVoice);
    }

    [Fact]
    public void PauseNotice_IsNotRead_EvenWithSystemMessagesOn()
    {
        var parser = new Nwn1TextParser(new Nwn1Config { ReadSystemMessages = true });

        Assert.Null(parser.Parse("[CHAT WINDOW TEXT] [Mon Dec 28 11:57:26] PAUSED"));
        Assert.Null(parser.Parse("[CHAT WINDOW TEXT] [Mon Dec 28 11:57:34] UNPAUSED"));
        Assert.NotNull(parser.Parse("[CHAT WINDOW TEXT] [Mon Dec 28 11:57:24] Weapon equipped as a one-handed weapon."));
        Assert.NotNull(parser.Parse("[CHAT WINDOW TEXT] [Mon Dec 28 11:57:24] Guard: PAUSED"));
    }

    [Theory]
    [InlineData(" has joined as a player..")]
    [InlineData("Drakonian has joined as a player..")]
    [InlineData("Drakonian has joined as a game master.")]
    [InlineData("Drakonian has left as a player..")]
    [InlineData("Drakonian has left as a game master..")]
    public void PlayerNotice_IsNotRead_EvenWithSystemMessagesOn(string line)
    {
        var parser = new Nwn1TextParser(new Nwn1Config { ReadSystemMessages = true });

        Assert.Null(parser.Parse($"[CHAT WINDOW TEXT] [Tue Dec 29 07:15:11] {line}"));
    }

    [Fact]
    public void SpeechThatEndsLikeAPlayerNotice_IsRead()
    {
        var parser = new Nwn1TextParser(new Nwn1Config());

        Assert.NotNull(parser.Parse("[CHAT WINDOW TEXT] [Tue Dec 29 07:15:11] Guard: He has joined as a player."));
    }

    [Fact]
    public void PlayerNotice_IsKnownInTheGamesLanguage()
    {
        var texts = Enumerable.Repeat("", 6614).ToArray();
        texts[6610] = "<PlayerName> присоединяется в качестве игрока";
        texts[6612] = "<PlayerName> покидает позицию игрока";
        WriteTexts("en", Encoding.GetEncoding(1251), texts);

        Assert.Null(Parse(" присоединяется в качестве игрока.", "ru"));
        Assert.Null(Parse("Drakonian покидает позицию игрока.", "ru"));
        Assert.NotNull(Parse("Добыча.", "ru"));
    }

    [Theory]
    [InlineData("Acquired 3035GP")]
    [InlineData("Lost 5GP")]
    [InlineData("Acquired Item: Rogue Stone")]
    [InlineData("Lost Item: Rogue Stone")]
    public void GoldAndItemNotice_IsNotRead_EvenWithSystemMessagesOn(string line)
    {
        var parser = new Nwn1TextParser(new Nwn1Config { ReadSystemMessages = true });

        Assert.Null(parser.Parse($"[CHAT WINDOW TEXT] [Tue Dec 29 07:18:32] {line}"));
    }

    [Theory]
    [InlineData("Guard: Acquired 3035GP")]
    [InlineData("Guard: I lost 5GP.")]
    [InlineData("Guard: Lost Item: one ring.")]
    [InlineData("Acquired a taste for gold")]
    public void LineThatResemblesAGoldOrItemNotice_IsRead(string line)
    {
        var parser = new Nwn1TextParser(new Nwn1Config { ReadSystemMessages = true });

        Assert.NotNull(parser.Parse($"[CHAT WINDOW TEXT] [Tue Dec 29 07:18:32] {line}"));
    }

    [Fact]
    public void GoldAndItemNotice_AreKnownInTheGamesLanguage()
    {
        var texts = Enumerable.Repeat("", 62491).ToArray();
        texts[10468] = "Получен предмет: <CUSTOM0>";
        texts[10469] = "Потерян предмет: <CUSTOM0>";
        texts[62489] = "Получено <CUSTOM0> золотых.";
        texts[62490] = "<CUSTOM0> золотых потеряно";
        WriteTexts("en", Encoding.GetEncoding(1251), texts);

        Assert.Null(Parse("Получен предмет: Камень", "ru"));
        Assert.Null(Parse("Потерян предмет: Камень", "ru"));
        Assert.Null(Parse("Получено 3035 золотых.", "ru"));
        Assert.Null(Parse("5 золотых потеряно", "ru"));
        Assert.NotNull(Parse("Добыча.", "ru"));
    }

    [Theory]
    [InlineData("Door : Damage Resistance absorbs 10 damage")]
    [InlineData("Armory : Damage Resistance absorbs 4 damage : 16 points remaining")]
    [InlineData("Iron Golem : Damage Reduction absorbs 15 damage")]
    [InlineData("Iron Golem : Damage Immunity absorbs 3 point(s) of Fire")]
    [InlineData("Armor/Shield Applies: Skill Armor Check Penalty: 0 Arcane Spell Failure: 0%")]
    [InlineData("Experience Points Gained:  50")]
    public void MechanicalMessageInTheFormOfSpeech_IsNotRead(string line)
    {
        var parser = new Nwn1TextParser(new Nwn1Config());

        Assert.Null(parser.Parse($"[CHAT WINDOW TEXT] [Tue Dec 29 07:20:50] {line}"));
    }

    [Fact]
    public void MechanicalMessageInTheFormOfSpeech_IsKnownInTheGamesLanguage()
    {
        var texts = Enumerable.Repeat("", 62505).ToArray();
        texts[52962] = "<CUSTOM0> : сопротивление урона игнорирует <CUSTOM1> урона";
        texts[53122] = "Броня/щит применяется: штраф: <CUSTOM0> провал: <CUSTOM1>%";
        texts[62504] = "<CUSTOM0>: исцелено <CUSTOM1> ед. здоровья.";
        WriteTexts("en", Encoding.GetEncoding(1251), texts);

        Assert.Null(Parse("Дверь : сопротивление урона игнорирует 10 урона", "ru"));
        Assert.Null(Parse("Броня/щит применяется: штраф: 0 провал: 0%", "ru"));
        Assert.Null(Parse("Арибет: исцелено 12 ед. здоровья.", "ru"));
        Assert.NotNull(Parse("Арибет: Рана: исцелено 12 ед. здоровья.", "ru"));
        Assert.NotNull(Parse("Арибет: Добро пожаловать.", "ru"));
    }

    [Theory]
    [InlineData("Guard : Halt!")]
    [InlineData("Guard: My armor's Damage Resistance absorbs 10 damage")]
    [InlineData("Guard: That armor absorbs every blow.")]
    [InlineData("*He nods*")]
    [InlineData("[DM] The door creaks.")]
    public void ALineThatIsNoMechanicalMessage_IsRead_EvenWhenATranslationLeftOneWithoutWords(string line)
    {
        var texts = Enumerable.Repeat("", 62505).ToArray();
        texts[52962] = "<CUSTOM0>";
        texts[52963] = "<CUSTOM0> : <CUSTOM1>";
        WriteTexts("en", Encoding.ASCII, texts);

        Assert.NotNull(Parse(line));
    }

    [Fact]
    public void PauseNoticeAndLoadingTip_AreKnownInTheGamesLanguage()
    {
        var texts = Enumerable.Repeat("", 66774).ToArray();
        texts[66770] = "ПАУЗА";
        texts[66773] = "ПАУЗА ОТКЛЮЧЕНА";
        texts[7166] = "Экран загрузки";
        WriteTexts("en", Encoding.GetEncoding(1251), texts);

        Assert.Null(Parse("ПАУЗА", "ru"));
        Assert.Null(Parse("ПАУЗА ОТКЛЮЧЕНА", "ru"));
        Assert.Null(Parse("Экран загрузки: Запаситесь стрелами.", "ru"));
        Assert.NotNull(Parse("Добыча", "ru"));
    }

    [Fact]
    public void SplitSegments_TypographicQuotes_AreSpeechToo()
    {
        var segments = Nwn1TextParser.SplitSegments("Kiwa głową. „Idź już.” Odchodzi.", VoiceType.Male);

        Assert.Equal([VoiceType.Narrator, VoiceType.Male, VoiceType.Narrator], segments.Select(s => s.VoiceType));
        Assert.Equal("Idź już.", segments[1].Text);
    }
}
