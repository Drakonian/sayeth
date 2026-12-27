using static Sayeth.Games.BGEE.InfinityLineKind;

namespace Sayeth.Games.BGEE.Tests;

/// <summary>Lines in the format of the running games.</summary>
public class InfinityLineTests
{
    private const string Line = "^0xfffcdd85Cespenar^-: ^0xffbed7d7Hm... Umm, Cespenar only serve the great one.^-";
    private const string Window = "^0xfffcdd85Cespenar^-\n^0xffbed7d7Hm... Umm, Cespenar only serve the great one.^-";

    [Theory]
    [InlineData(Window)]
    [InlineData(Window + "\n\n^0xffbed7d7The party gained 500 experience.^-")]
    [InlineData("\n" + Line)]
    public void LineThatOpensTheDialogueWindow_IsDialogue(string window)
    {
        var line = InfinityLine.Parse(Line, window, wasInDialogue: true);

        Assert.Equal(new InfinityLine("Cespenar", "Hm... Umm, Cespenar only serve the great one.", Dialogue), line);
    }

    [Theory]
    [InlineData("^0xff666666Sarevok^-: ^0xffbed7d7Level Up^-", "Sarevok", "Level Up")]
    [InlineData("^0xff666666Саревок^-: ^0xffbed7d7Наносит удар^-", "Саревок", "Наносит удар")]
    [InlineData("^0xffbed7d7The party gained 500 experience.^-", "", "The party gained 500 experience.")]
    [InlineData("^0xfffcdd85Cespenar^-: ^0xffbed7d7Hm...^-", "Cespenar", "Hm...")]
    public void MessagesDuringADialogue_AreNotDialogue(string raw, string speaker, string text) =>
        Assert.Equal(new InfinityLine(speaker, text, InfinityLineKind.System), InfinityLine.Parse(raw, Window, true));

    [Theory]
    [InlineData("^0xff9aa2d5Drakonian^-: ^0xffd7c8a0A simple task.^-", true, PlayerReply)]
    [InlineData("^0xff666666Sarevok^-: ^0xffd7c8a0*What* do you wish?^-", false, Remark)]
    [InlineData("^0xffb7caddGorion^-: ^0xffffb4b4Let's hurry, child!^-", false, Remark)]
    [InlineData("^0xffc8ffc8Journal updated:^- ^0xff96c8ffMy old friend Imoen pestered me today.^-", false, Journal)]
    public void OtherLines_AreToldApartByColor(string raw, bool wasInDialogue, InfinityLineKind expected) =>
        Assert.Equal(expected, InfinityLine.Parse(raw, "", wasInDialogue)!.Kind);

    [Theory]
    [InlineData("^0xff75a1b8Ilquix^- - ^0xff7da58cThe man turns. \"Hello again.\"^-", "Ilquix", "The man turns. \"Hello again.\"", Dialogue)]
    [InlineData("^0xffd5c885Nameless One^- - ^0xffd7c8a0\"Greetings...?\"^-", "Nameless One", "\"Greetings...?\"", PlayerReply)]
    [InlineData("^0xffffffffYou gained 500 experience.^-", "", "You gained 500 experience.", InfinityLineKind.System)]
    public void PlanescapeLines_AreToldApartByColor(string raw, string speaker, string text, InfinityLineKind kind) =>
        Assert.Equal(new InfinityLine(speaker, text, kind), InfinityLine.ParseTorment(raw));

    [Fact]
    public void NameAndText_LoseTheirMarkup()
    {
        var line = InfinityLine.Parse("^0xffc8ffc8Journal updated:^- ^0xff96c8ffFind ^0xffffffffImoen^-.^-", "", false)!;

        Assert.Equal("Journal updated", line.Speaker);
        Assert.Equal("Find Imoen.", line.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain text")]
    [InlineData("^0xff666666Sarevok^-: ")]
    [InlineData("^0xff666666Sarevok^-: ^0xffbed7d7 ^-")]
    public void LinesWithoutText_AreSkipped(string raw) => Assert.Null(InfinityLine.Parse(raw, "", false));
}
