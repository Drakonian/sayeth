using Sayeth.Core.TTS;

namespace Sayeth.Games.BGEE.Tests;

/// <summary>Lines of the game itself. Speech is shown as (speech), description as is.</summary>
public class TormentTextTests
{
    private static string Split(string text, string language = "en") =>
        string.Join(" | ", TormentText.Split(text, VoiceType.Female, language)
            .Select(s => s.VoiceType == VoiceType.Female ? $"({s.Text})" : s.Text));

    [Theory]
    [InlineData("\"Dak'kon?\" Grace raises an eyebrow. \"He's most uncommon for a githzerai.\"",
        "(Dak'kon?) | Grace raises an eyebrow. | (He's most uncommon for a githzerai.)")]
    [InlineData("\"Young Sarhava? Could it be you?\"", "(Young Sarhava? Could it be you?)")]
    [InlineData("He blinks at you.", "He blinks at you.")]
    [InlineData("You know that this thing is *dangerous.*", "You know that this thing is dangerous.")]
    [InlineData("\"Ha! *Never* have I seen anythin' so ugly.\"", "(Ha! Never have I seen anythin' so ugly.)")]
    public void English_HasSpeechInQuotes(string text, string expected) => Assert.Equal(expected, Split(text));

    [Theory]
    [InlineData("YOU WOULD NOT DARE SUCH A THING.", "(YOU WOULD NOT DARE SUCH A THING.)")]
    [InlineData("*You shall be JUDGED.*", "(You shall be JUDGED.)")]
    [InlineData("Vhailor steps forward, his axe raised to strike. *INJUSTICE.*",
        "Vhailor steps forward, his axe raised to strike. | (INJUSTICE.)")]
    [InlineData("A batch of symbols appears above the dabus' head: (I attend to my duties.)",
        "A batch of symbols appears above the dabus' head: | (I attend to my duties.)")]
    public void CharactersWithoutQuotes_AreRecognised(string text, string expected) => Assert.Equal(expected, Split(text));

    [Theory]
    [InlineData("ru", "Он выдыхает: «У… у меня их нет». Ты хмуришься.", "Он выдыхает: | (У… у меня их нет) | Ты хмуришься.")]
    [InlineData("zh", "他叹了口气。“我没有。”", "他叹了口气。 | (我没有。)")]
    [InlineData("uk", "Дак'кон? (Милість здіймає брову.) Найбільш незвичний.", "(Дак'кон?) | Милість здіймає брову. | (Найбільш незвичний.)")]
    [InlineData("uk", "Уточнення: твердження «схильне до помилковості».", "(Уточнення: твердження «схильне до помилковості».)")]
    [InlineData("uk", "\"Dak'kon?\" Grace raises an eyebrow.", "(Dak'kon?) | Grace raises an eyebrow.")]
    public void OtherLanguages_MarkSpeechTheirOwnWay(string language, string text, string expected) =>
        Assert.Equal(expected, Split(text, language));

    [Fact]
    public void LoosePunctuation_IsNotSpoken()
    {
        Assert.Equal("(Добре) | Він киває. | (А може, і те.)", Split("Добре (Він киває.). А може, і те.", "uk"));
        Assert.Empty(TormentText.Split("...", VoiceType.Male, "en"));
    }
}
