using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;
using static Sayeth.Core.TTS.VoiceType;

namespace Sayeth.Games.Shadowrun.Tests;

public class ShadowrunTextTests
{
    private static void AssertSplit(string text, params (string Text, VoiceType Voice)[] expected) =>
        Assert.Equal(expected.Select(e => new TextSegment(e.Text, e.Voice)), ShadowrunText.Split(text, Female));

    [Fact]
    public void Description_GoesToTheNarrator() => AssertSplit(
        "Relax.\n\n{{EDD085}}[Monika raises her arm.]{{-}}\n\nEiger, are you in position?",
        ("Relax.", Female), ("Monika raises her arm.", Narrator), ("Eiger, are you in position?", Female));

    [Fact]
    public void DescriptionWithoutAnEnd_RunsToTheEndOfTheText() => AssertSplit(
        "{{EDD085}}[The wall is crumbling here.", ("The wall is crumbling here.", Narrator));

    [Fact]
    public void SecondOpeningMark_InPlaceOfTheClosingOne_EndsTheDescription() => AssertSplit(
        "{{EDD085}}[Her lips pull back in a snarl.]{{EDD085}}[\n\nHATES ME!",
        ("Her lips pull back in a snarl.", Narrator), ("HATES ME!", Female));

    [Fact]
    public void DoubleMarks_CountAsOne() => AssertSplit(
        "{{EDD085}}[{{EDD085}}Your commlink chirps.]{{-}}\n\nYou must get into the office.{{-}}",
        ("Your commlink chirps.", Narrator), ("You must get into the office.", Female));

    [Theory]
    [InlineData("{{C0DE6F}}(Etiquette: Academic){{-}} Tell me about the professor.")]
    [InlineData("{{FF6661}}(Decking 4){{-}} Tell me about the professor.")]
    [InlineData("{{CC}}(Decking 4){{/CC}} Tell me about the professor.")]
    public void AnswersRequirement_IsLeftOut(string answer) => AssertSplit(answer, ("Tell me about the professor.", Female));

    [Theory]
    [InlineData("<Glory. Welcome, child.>", "Glory. Welcome, child.")]
    [InlineData("It involves you - like, *you,* specifically.", "It involves you - like, you, specifically.")]
    [InlineData(">>>>>[Not my kind of work.]<<<<<\n\n- Ruby <14:22:54/11-19-54>", "Not my kind of work.\n\n- Ruby")]
    [InlineData(">>>>>[Always running, eh CW?]<<<<<\n\n- The Smiling Bandit <Strikes Again!/Ha-Ha-Ha>",
        "Always running, eh CW?\n\n- The Smiling Bandit Strikes Again!/Ha-Ha-Ha")]
    public void Decoration_IsNotSpoken(string text, string spoken) => AssertSplit(text, (spoken, Female));

    [Theory]
    [InlineData("")]
    [InlineData("...")]
    [InlineData("{{EDD085}}[]{{-}}")]
    public void TextWithoutWords_GivesNothing(string text) => AssertSplit(text);

    [Fact]
    public void PartsInOneVoice_AreJoined() => Assert.Equal(
        [new TextSegment("A torn note.\nSam, I feel terrible.", Narrator)],
        ShadowrunText.Split("{{EDD085}}[A torn note.]{{-}}\n\nSam, I feel terrible.", Narrator));
}
