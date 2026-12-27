using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;

namespace Sayeth.Games.BGEE.Tests;

/// <summary>
/// Drives BgeeAdapter.OnLines directly (the callback the watcher fires) and
/// asserts on the emitted ITextEvents. The process name keeps the adapter from
/// attaching to a real game.
/// </summary>
public sealed class BgeeAdapterOrchestrationTests : IDisposable
{
    private readonly List<ITextEvent> _events = [];
    private BgeeAdapter? _adapter;

    private BgeeAdapter CreateStarted(BgeeConfig? config = null, Dictionary<string, VoiceType>? voiceMap = null)
    {
        config ??= new BgeeConfig();
        config.ProcessName = "sayeth-no-such-game";
        _adapter = new BgeeAdapter(config, null, voiceMap);
        _adapter.Start(_events.Add);
        return _adapter;
    }

    public void Dispose() => _adapter?.Dispose();

    private static InfinitySpokenLine Line(string speaker, string text, InfinityLineKind kind = InfinityLineKind.Dialogue, VoiceType? gender = null) =>
        new(new InfinityLine(speaker, text, kind), gender);

    [Theory]
    [InlineData("Imoen", null, VoiceType.Female)]
    [InlineData("Imoen", VoiceType.Male, VoiceType.Female)]
    [InlineData("Commoner", VoiceType.Female, VoiceType.Female)]
    [InlineData("Commoner", null, VoiceType.Male)]
    [InlineData("", null, VoiceType.Narrator)]
    public void Dialogue_UsesTheVoiceMapThenTheCharactersGender(string speaker, VoiceType? gender, VoiceType expected)
    {
        CreateStarted(voiceMap: new() { ["Imoen"] = VoiceType.Female }).OnLines([Line(speaker, "You're finally awake!", gender: gender)]);

        var evt = Assert.Single(_events);
        Assert.Equal(expected, evt.SuggestedVoice);
        Assert.Equal(TextEventType.Dialog, evt.Type);
        Assert.Equal("You're finally awake!", evt.Text);
    }

    [Fact]
    public void Journal_IsSkippedUnlessEnabled()
    {
        var journal = Line("Journal updated", "Imoen pestered me today.", InfinityLineKind.Journal);
        CreateStarted().OnLines([journal]);
        Assert.Empty(_events);
        Dispose();

        CreateStarted(new BgeeConfig { ReadJournalEntries = true }).OnLines([journal]);
        var evt = Assert.Single(_events);
        Assert.Equal(TextEventType.Journal, evt.Type);
        Assert.Equal(VoiceType.Narrator, evt.SuggestedVoice);
    }

    [Fact]
    public void PlayerReply_IsSkippedUnlessEnabled()
    {
        var reply = Line("Drakonian", "I will help you.", InfinityLineKind.PlayerReply);
        CreateStarted().OnLines([reply]);
        Assert.Empty(_events);
        Dispose();

        CreateStarted(new BgeeConfig { ReadPlayerChoices = true }).OnLines([reply]);
        Assert.Equal(VoiceType.Protagonist, Assert.Single(_events).SuggestedVoice);
    }

    [Fact]
    public void SystemMessage_IsNeverSpoken()
    {
        CreateStarted().OnLines([Line("Sarevok", "Level Up", InfinityLineKind.System)]);

        Assert.Empty(_events);
    }

    [Fact]
    public void Remark_IsSpokenUnlessTheGameHasARecordingOfIt()
    {
        var recorded = new RecordedTexts();
        recorded.Add("Yes?");
        var adapter = CreateStarted();
        adapter.UseRecordedTexts(recorded);

        adapter.OnLines([Line("Sarevok", "Yes?", InfinityLineKind.Remark)]);
        Assert.Empty(_events);

        adapter.OnLines([Line("Sarevok", "They are coming!", InfinityLineKind.Remark)]);
        Assert.Equal(TextEventType.Bark, Assert.Single(_events).Type);
    }

    [Fact]
    public void RecordedDialogue_IsStillSpoken()
    {
        var recorded = new RecordedTexts();
        recorded.Add("Yes?");
        var adapter = CreateStarted();
        adapter.UseRecordedTexts(recorded);

        adapter.OnLines([Line("Sarevok", "Yes?")]);

        Assert.Single(_events);
    }

    [Fact]
    public void PlanescapeLine_IsSplitIntoSpeechAndDescription()
    {
        CreateStarted(new BgeeConfig { IsTorment = true, ReadPlayerChoices = true }).OnLines([
            Line("Nameless One", "Leave the thing alone.", InfinityLineKind.PlayerReply),
            Line("Grace", "\"Dak'kon?\" Grace raises an eyebrow. \"He's *most* uncommon.\"", gender: VoiceType.Female)]);

        Assert.Equal([
                new TextSegment("Leave the thing alone.", VoiceType.Narrator),
                new TextSegment("Dak'kon?", VoiceType.Female),
                new TextSegment("Grace raises an eyebrow.", VoiceType.Narrator),
                new TextSegment("He's most uncommon.", VoiceType.Female)],
            Assert.Single(_events).Segments!);
    }

    [Fact]
    public void Burst_KeepsTheLastLinesWhole()
    {
        var lines = Enumerable.Range(1, 8).Select(i => Line("Grace", $"\"Line {i}.\" She nods."));
        CreateStarted(new BgeeConfig { IsTorment = true }).OnLines([.. lines]);

        var segments = Assert.Single(_events).Segments!;
        Assert.Equal(10, segments.Count);
        Assert.Equal("Line 4.", segments[0].Text);
    }

    [Fact]
    public void LinesOfOneMoment_BecomeSegmentsWithTheirOwnVoices()
    {
        CreateStarted().OnLines([
            Line("Gorion", "Let's hurry, child!", gender: VoiceType.Male),
            Line("Imoen", "Level Up", InfinityLineKind.System),
            Line("Imoen", "Wait for me!", gender: VoiceType.Female)]);

        var evt = Assert.Single(_events);
        Assert.Equal([VoiceType.Male, VoiceType.Female], evt.Segments!.Select(s => s.VoiceType));
        Assert.Equal(VoiceType.Female, evt.SuggestedVoice);
        Assert.Equal("Let's hurry, child! Wait for me!", evt.Text);
    }
}
