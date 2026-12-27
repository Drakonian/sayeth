using Sayeth.Core.TTS;
using static Sayeth.Games.BGEE.InfinityLineKind;

namespace Sayeth.Games.BGEE.Tests;

public class TormentDialogReaderTests
{
    private const string Heat = "The heat surrounding this... creature... is incredible.";

    private readonly GameMemory _game = new();
    private readonly TormentDialogReader _reader;

    public TormentDialogReaderTests()
    {
        _reader = new TormentDialogReader(_game.Read, GameMemory.LuaStateAddress);
        _game.AddConversation("^0xff75a1b8Morte^- - ^0xff7da58cAlready on screen.^-");
        _reader.TakeNew();
    }

    private void Say(string name, string text)
    {
        _game.AddConversation("");
        _game.AddConversation($"^0xff75a1b8{name}^- - ^0xff7da58c{text}^-");
        _game.AddConversation("");
    }

    private void Offer(params string[] replies)
    {
        for (var i = 0; i < replies.Length; i++)
            _game.AddConversation($"    ^0xffcec471{i + 1}.^- ^0xff212eff{replies[i]}^-", number: i);
    }

    private (InfinityLineKind Kind, string Text)[] TakeNew() =>
        _reader.TakeNew().Select(l => (l.Line.Kind, l.Line.Text)).ToArray();

    [Fact]
    public void Conversation_IsReportedWithoutTheRepliesOnOffer()
    {
        Say("Ignus", Heat);
        Offer("Examine the creature.", "Leave.");
        Assert.Equal([(Dialogue, Heat)], TakeNew());
        Assert.Empty(TakeNew());

        _game.RemoveConversation(4, 2);
        _game.AddConversation("^0xffd5c885Nameless One^- - ^0xffd7c8a0Examine the creature.^-");
        Say("Ignus", Heat);
        Offer("Leave.");
        Assert.Equal([(PlayerReply, "Examine the creature."), (Dialogue, Heat)], TakeNew());
    }

    [Fact]
    public void ReplyList_DisappearingAlone_IsNothingNew()
    {
        Offer("Examine the creature.", "Leave.");
        Assert.Empty(TakeNew());

        _game.RemoveConversation(1, 2);
        Assert.Empty(TakeNew());
    }

    [Theory]
    [InlineData(1, VoiceType.Male)]
    [InlineData(2, VoiceType.Female)]
    public void Speaker_GetsTheGenderOfTheCharacterTalking(byte gender, VoiceType expected)
    {
        _game.SetTalker("Annah", gender, layout: InfinitySpeaker.Layout.Torment);
        Say("Annah", Heat);

        Assert.Equal(expected, Assert.Single(_reader.TakeNew()).Gender);
    }
}
