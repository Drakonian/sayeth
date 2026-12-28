using Sayeth.Core.TTS;
using static Sayeth.Games.BGEE.InfinityLineKind;

namespace Sayeth.Games.BGEE.Tests;

public class InfinityDialogReaderTests
{
    private const string Greeting = "Hm... Umm, Cespenar only serve the great one.";

    private readonly GameMemory _game = new();
    private readonly InfinityDialogReader _reader;

    public InfinityDialogReaderTests()
    {
        _reader = _game.Reader();
        _reader.TakeNew();
    }

    private static string Raw(string name, string text, string color = "bed7d7") => $"^0xff666666{name}^-: ^0xff{color}{text}^-";

    private void Say(string name, string text)
    {
        _game.AddLog(Raw(name, text));
        _game.SetDialogue($"^0xff666666{name}^-\n^0xffbed7d7{text}^-");
    }

    private void Reply(string text) => _game.AddLog(Raw("Player", text, "d7c8a0"));

    private (InfinityLineKind Kind, string Text)[] TakeNew() =>
        _reader.TakeNew().Select(l => (l.Line.Kind, l.Line.Text)).ToArray();

    [Fact]
    public void Conversation_IsReportedLineByLine_IncludingRepeats()
    {
        Say("Cespenar", Greeting);
        Assert.Equal([(Dialogue, Greeting)], TakeNew());
        Assert.Empty(TakeNew());

        Reply("Who are you?");
        Say("Cespenar", Greeting);
        Assert.Equal([(PlayerReply, "Who are you?"), (Dialogue, Greeting)], TakeNew());

        Reply("Goodbye.");
        _game.SetDialogue("");
        Assert.Equal([(PlayerReply, "Goodbye.")], TakeNew());

        _game.AddLog(Raw("Cespenar", "Ooo! Shiny ones!", "d7c8a0"));
        Assert.Equal([(Remark, "Ooo! Shiny ones!")], TakeNew());

        Say("Cespenar", Greeting);
        Assert.Equal([(Dialogue, Greeting)], TakeNew());
    }

    [Fact]
    public void LineLoggedBeforeItsWindowOpens_IsStillDialogue()
    {
        _game.AddLog(Raw("Cespenar", Greeting));
        Assert.Empty(TakeNew());

        _game.SetDialogue($"^0xff666666Cespenar^-\n^0xffbed7d7{Greeting}^-");
        Assert.Equal([(Dialogue, Greeting)], TakeNew());
    }

    [Fact]
    public void ReplyLoggedAfterItsWindowCloses_IsStillAReply()
    {
        Say("Cespenar", Greeting);
        TakeNew();

        _game.SetDialogue("");
        Assert.Empty(TakeNew());

        Reply("Goodbye.");
        Assert.Equal([(PlayerReply, "Goodbye.")], TakeNew());
    }

    [Fact]
    public void RemarkRightAfterTheLastReply_IsNotAReply()
    {
        Say("Cespenar", Greeting);
        TakeNew();

        Reply("Goodbye.");
        _game.SetDialogue("");
        _game.AddLog(Raw("Cespenar", "Ooo! Shiny ones!", "d7c8a0"));
        Assert.Equal([(PlayerReply, "Goodbye."), (Remark, "Ooo! Shiny ones!")], TakeNew());
    }

    [Fact]
    public void RemarkSomeTimeAfterTheDialogue_IsNotAReply()
    {
        Say("Cespenar", Greeting);
        TakeNew();
        _game.SetDialogue("");
        TakeNew();
        TakeNew();

        _game.AddLog(Raw("Cespenar", "Ooo! Shiny ones!", "d7c8a0"));
        Assert.Equal([(Remark, "Ooo! Shiny ones!")], TakeNew());
    }

    [Fact]
    public void Message_IsReportedOnceAsSuch()
    {
        _game.AddLog(Raw("Sarevok", "Level Up"));

        Assert.Empty(TakeNew());
        Assert.Equal([(InfinityLineKind.System, "Level Up")], TakeNew());
        Assert.Empty(TakeNew());
    }

    [Fact]
    public void VariablesMovedByLua_AreFoundAgain()
    {
        _game.LayOutGlobals(["a", "b", "worldNPCDialogText", "c", "combatLog"], countLog2: 3);

        Say("Cespenar", Greeting);
        Assert.Equal([(Dialogue, Greeting)], TakeNew());
    }

    [Fact]
    public void KnownVariables_AreReadWithoutSearching()
    {
        var names = Enumerable.Range(0, 500).Select(i => $"g{i}").Concat(["combatLog", "worldNPCDialogText"]);
        _game.LayOutGlobals([.. names], countLog2: 9);
        _reader.TakeNew();

        var before = _game.Reads;
        _reader.TakeNew();
        Assert.InRange(_game.Reads - before, 1, 50);
    }

    [Fact]
    public void LogChangingWhileRead_IsReadAgainLater()
    {
        _game.AddLog(Raw("Player", "First", "d7c8a0"));
        _game.OnRead = () => _game.RemoveLog(0);
        _game.AddLog(Raw("Player", "Second", "d7c8a0"));
        try { _reader.TakeNew(); }
        catch (ArgumentOutOfRangeException) { }
        _game.OnRead = null;

        _game.AddLog(Raw("Player", "Third", "d7c8a0"));
        Assert.Contains((Remark, "Third"), TakeNew());
    }

    [Theory]
    [InlineData(1, VoiceType.Male)]
    [InlineData(2, VoiceType.Female)]
    [InlineData(4, null)]
    public void Speaker_GetsTheGenderOfTheCharacterTalking(byte gender, VoiceType? expected)
    {
        _game.SetTalker("Простолюдинка", gender);
        Say("Простолюдинка", "Привіт.");

        Assert.Equal(expected, Assert.Single(_reader.TakeNew()).Gender);
    }

    [Fact]
    public void AnotherCharacterThanTheSpeaker_GivesNoGender()
    {
        _game.SetTalker("Jaheira", 2);
        Say("Cespenar", Greeting);
        Assert.Null(Assert.Single(_reader.TakeNew()).Gender);

        _game.SetTalker("Cespenar", 2, actualId: 99);
        Say("Cespenar", Greeting + " Yes.");
        Assert.Null(Assert.Single(_reader.TakeNew()).Gender);
    }

    [Fact]
    public void GameNotReady_GivesNothing()
    {
        Assert.Empty(new InfinityDialogReader((_, _, _) => false, GameMemory.LuaStateAddress).TakeNew());
        Assert.Empty(new InfinityDialogReader(_game.Read, GameMemory.LuaStateAddress + 0x100).TakeNew());
    }
}
