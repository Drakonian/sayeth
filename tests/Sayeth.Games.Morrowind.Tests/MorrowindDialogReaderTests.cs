using Sayeth.Core.TTS;
using static Sayeth.Games.Morrowind.MorrowindMemory;

namespace Sayeth.Games.Morrowind.Tests;

public class MorrowindDialogReaderTests
{
    private readonly GameMemory _memory = new();

    private DialogSpeaker Speaker(int codePage = 1252)
    {
        var reader = _memory.Reader(codePage);
        return reader.ReadSpeaker(reader.Read()!.Window);
    }

    [Fact]
    public void Read_ReturnsRepliesInOrder_WithoutHeadersOrOtherMenus()
    {
        var dialog = _memory.Element(GameMemory.DialogId, "MenuDialog", "Fargoth", [],
            _memory.Reply("Hello there."), _memory.Header("latest rumors"), _memory.Reply("I heard about @Solstheim#."));
        _memory.Open(_memory.Element(-526, "MenuMulti", null, [], _memory.Reply("not dialogue")), dialog);

        var content = _memory.Reader().Read()!;

        Assert.Equal(["Hello there.", "I heard about @Solstheim#."], content.Replies.Select(r => r.Text));
    }

    [Fact]
    public void Read_LongReply_IsComplete()
    {
        var text = string.Join(" ", Enumerable.Repeat("word", 700));
        _memory.OpenDialog("Fargoth", 0, _memory.Reply(text));

        Assert.Equal(text, Assert.Single(_memory.Reader().Read()!.Replies).Text);
    }

    [Fact]
    public void Read_UsesTheGamesCodePage()
    {
        const string text = "Привет, чужеземец.";
        var reply = _memory.Reply("");
        _memory.Write(reply + ElementText, _memory.Text(text, 1251));
        _memory.OpenDialog("Fargoth", 0, reply);

        Assert.Equal(text, Assert.Single(_memory.Reader(1251).Read()!.Replies).Text);
    }

    [Fact]
    public void Read_NoDialogOpen_IsNull()
    {
        Assert.Null(_memory.Reader().Read());
        _memory.Open(_memory.Element(-526, "MenuMulti", null, []));
        Assert.Null(_memory.Reader().Read());
        Assert.Null(new MorrowindDialogReader(new MorrowindMemory((_, _, _) => false, System.Text.Encoding.ASCII)).Read());
    }

    [Theory]
    [InlineData(true, VoiceType.Female)]
    [InlineData(false, VoiceType.Male)]
    public void ReadSpeaker_FindsTheirGender_AmongOtherProperties(bool female, VoiceType expected)
    {
        var speaker = _memory.Placed(_memory.Npc(female));
        var topic = _memory.Object("DIAL", 0x40);
        _memory.Open(_memory.Element(GameMemory.DialogId, "MenuDialog", "Fargoth",
            [(PointerProperty, topic), (1, _memory.Placed(_memory.Npc(!female))), (PointerProperty, speaker), (0x20, 0x401000)]));

        Assert.Equal(expected, Speaker().Gender);
    }

    [Fact]
    public void ReadSpeaker_CreaturesAndUnknownObjects_HaveNoGender()
    {
        _memory.Open(_memory.Element(GameMemory.DialogId, "MenuDialog", "Creeper",
            [(PointerProperty, _memory.MobileOf(_memory.Object("CREA", 0xF0))),
             (PointerProperty, _memory.Allocate(0x100)), (PointerProperty, 0xDEADBEEF)]));

        Assert.Null(Speaker().Gender);
    }

    [Fact]
    public void ReadSpeaker_FillsPlaceholdersFromBothCharacters()
    {
        var faction = _memory.Record("FACT", "Fighters Guild", 0x2A0);
        _memory.Write(faction + FactionRankNames, "Associate"u8.ToArray());
        _memory.Write(faction + FactionRankNames + RecordNameLength, "Apprentice"u8.ToArray());
        _memory.Write(faction + FactionRankNames + 2 * RecordNameLength, "Journeyman"u8.ToArray());
        _memory.Write(faction + FactionPlayerRank, 1u);
        _memory.SetPlayer(_memory.Npc(false, "Drakonian", _memory.Record("RACE", "Breton"), _memory.Record("CLAS", "Mage")));
        _memory.OpenDialog("Eydis", _memory.Placed(
            _memory.Npc(true, "Eydis", _memory.Record("RACE", "Nord"), _memory.Record("CLAS", "Warrior"), faction, rank: 0)));

        Assert.Equal(new Dictionary<string, string>
        {
            ["name"] = "Eydis", ["race"] = "Nord", ["class"] = "Warrior", ["faction"] = "Fighters Guild", ["rank"] = "Associate",
            ["pcname"] = "Drakonian", ["pcrace"] = "Breton", ["pcclass"] = "Mage",
            ["pcrank"] = "Apprentice", ["nextpcrank"] = "Journeyman", ["pcnextrank"] = "Journeyman"
        }, Speaker().Placeholders);
    }

    [Fact]
    public void ReadSpeaker_OutsideAnyFaction_HasNoRanks()
    {
        _memory.OpenDialog("Fargoth", _memory.Placed(_memory.Npc(false)));

        Assert.Equal(["name"], Speaker().Placeholders.Keys);
    }

    [Fact]
    public void LoopingStructures_Terminate()
    {
        var reference = _memory.Object("REFR", 0x50);
        _memory.Write(reference + ReferenceBaseObject, reference);
        var window = _memory.Element(GameMemory.DialogId, "MenuDialog", "Fargoth", [(PointerProperty, reference)]);
        _memory.SetChildren(window, window);
        _memory.Open(window);

        Assert.Empty(_memory.Reader().Read()!.Replies);
        Assert.Null(Speaker().Gender);
    }
}
