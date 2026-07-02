using HearMe.Core.GameAdapter;
using HearMe.Core.TTS;

namespace HearMe.Games.BGEE.Tests;

/// <summary>
/// Drives BgeeAdapter.OnBlob directly (the callback the memory watcher fires)
/// and asserts on the emitted ITextEvents — the color→type→voice routing that
/// sits between the parser and the TTS manager.
/// </summary>
public class BgeeAdapterOrchestrationTests : IDisposable
{
    private readonly List<ITextEvent> _events = [];
    private BgeeAdapter? _adapter;

    private BgeeAdapter CreateStarted(BgeeConfig? config = null, Dictionary<string, VoiceType>? voiceMap = null)
    {
        _adapter = new BgeeAdapter(config ?? new BgeeConfig(), null, voiceMap);
        _adapter.Start(_events.Add);
        return _adapter;
    }

    public void Dispose() => _adapter?.Dispose();

    [Fact]
    public void OnBlob_KnownSpeaker_UsesVoiceMapVoice()
    {
        var adapter = CreateStarted(voiceMap: new() { ["Imoen"] = VoiceType.Female });

        adapter.OnBlob("^0xff78c094Imoen^-: ^0xffbed7d7You're finally awake! I've been waiting for hours.^-", isBaseline: false);

        var evt = Assert.Single(_events);
        Assert.Equal(VoiceType.Female, evt.SuggestedVoice);
        Assert.Equal(TextEventType.Dialog, evt.Type);
        Assert.Equal("You're finally awake! I've been waiting for hours.", evt.Text);
    }

    [Fact]
    public void OnBlob_UnknownSpeaker_FallsBackToMaleVoice()
    {
        var adapter = CreateStarted();

        adapter.OnBlob("^0xff78c094Stranger^-: ^0xffbed7d7Well met, traveller, what brings you here?^-", isBaseline: false);

        var evt = Assert.Single(_events);
        Assert.Equal(VoiceType.Male, evt.SuggestedVoice);
    }

    [Fact]
    public void OnBlob_Baseline_RecordsWithoutSpeaking()
    {
        var adapter = CreateStarted();
        var raw = "^0xff78c094Tutor^-: ^0xffbed7d7Hello, child. If you wish, I can advise you.^-";

        adapter.OnBlob(raw, isBaseline: true);
        Assert.Empty(_events);

        // The baseline copy was recorded: re-seeing the same history is silent
        adapter.OnBlob(raw, isBaseline: false);
        Assert.Empty(_events);
    }

    [Fact]
    public void OnBlob_SameBlobTwice_SpokenOnce()
    {
        var adapter = CreateStarted();
        var raw = "^0xff78c094Tutor^-: ^0xffbed7d7Hello, child. If you wish, I can advise you.^-";

        adapter.OnBlob(raw, isBaseline: false);
        adapter.OnBlob(raw, isBaseline: false);

        Assert.Single(_events);
    }

    [Fact]
    public void OnBlob_JournalLine_SkippedUnlessEnabled()
    {
        var journal = "^0xffc8ffc8Journal updated:^- ^0xff96c8ffMy old friend Imoen pestered me today about the iron shortage.^-";

        var adapter = CreateStarted(new BgeeConfig { ReadJournalEntries = false });
        adapter.OnBlob(journal, isBaseline: false);
        Assert.Empty(_events);
        adapter.Dispose();

        adapter = CreateStarted(new BgeeConfig { ReadJournalEntries = true });
        adapter.OnBlob(journal, isBaseline: false);
        var evt = Assert.Single(_events);
        Assert.Equal(TextEventType.Journal, evt.Type);
        Assert.Equal(VoiceType.Narrator, evt.SuggestedVoice);
    }

    [Fact]
    public void OnBlob_PlayerReply_SkippedUnlessEnabled()
    {
        var reply = "^0xff9aa2d5Drakonian^-: ^0xffd7c8a0I will help you with this simple task of yours.^-";
        var config = new BgeeConfig { PlayerName = "Drakonian", ReadPlayerChoices = false };

        var adapter = CreateStarted(config);
        adapter.OnBlob(reply, isBaseline: false);
        Assert.Empty(_events);
        adapter.Dispose();

        adapter = CreateStarted(new BgeeConfig { PlayerName = "Drakonian", ReadPlayerChoices = true });
        adapter.OnBlob(reply, isBaseline: false);
        var evt = Assert.Single(_events);
        Assert.Equal(VoiceType.Protagonist, evt.SuggestedVoice);
    }

    [Fact]
    public void OnBlob_MechanicalLine_Filtered()
    {
        var adapter = CreateStarted();

        adapter.OnBlob("^0xff78c094Drakonian^-: ^0xffbed7d7Cure Light Wounds : Drakonian^-", isBaseline: false);

        Assert.Empty(_events);
    }

    [Fact]
    public void OnBlob_MultipleNewLines_BecomeSegmentsWithPerLineVoices()
    {
        var adapter = CreateStarted(voiceMap: new() { ["Imoen"] = VoiceType.Female, ["Gorion"] = VoiceType.Male });
        var raw = "^0xff78c094Gorion^-: ^0xffbed7d7Let's hurry, child! The night can only get worse for us here.^-\n" +
                  "^0xff9aa2d5Imoen^-: ^0xffbed7d7Wait for me, I am coming with you whether you like it or not!^-";

        adapter.OnBlob(raw, isBaseline: false);

        var evt = Assert.Single(_events);
        Assert.NotNull(evt.Segments);
        Assert.Equal(2, evt.Segments!.Count);
        Assert.Equal(VoiceType.Male, evt.Segments[0].VoiceType);
        Assert.Equal(VoiceType.Female, evt.Segments[1].VoiceType);
        Assert.Equal(VoiceType.Female, evt.SuggestedVoice);
    }
}
