using Sayeth.Core.GameAdapter;
using Sayeth.Core.TextPipeline;
using Sayeth.Core.TTS;

namespace Sayeth.Games.Morrowind.Tests;

/// <summary>
/// Drives MorrowindAdapter.OnDialog directly (the callback the memory watcher
/// fires) and asserts on the emitted ITextEvents.
/// </summary>
public class MorrowindAdapterOrchestrationTests : IDisposable
{
    private readonly List<ITextEvent> _events = [];
    private MorrowindAdapter? _adapter;

    private MorrowindAdapter CreateStarted(MorrowindConfig? config = null, TextPipeline? pipeline = null)
    {
        _adapter = new MorrowindAdapter(config ?? new MorrowindConfig(), pipeline);
        _adapter.Start(_events.Add);
        return _adapter;
    }

    public void Dispose() => _adapter?.Dispose();

    [Fact]
    public void OnDialog_EmitsDialogEvent_WithConfiguredVoice()
    {
        var adapter = CreateStarted(new MorrowindConfig { DialogueVoice = VoiceType.Female });

        adapter.OnDialog(["You must go to Balmora and find Caius Cosades."]);

        var evt = Assert.Single(_events);
        Assert.Equal(TextEventType.Dialog, evt.Type);
        Assert.Equal(VoiceType.Female, evt.SuggestedVoice);
        Assert.Equal("You must go to Balmora and find Caius Cosades.", evt.Text);
    }

    [Fact]
    public void OnDialog_KnownSpeaker_UsesTheirGenderForEveryLine()
    {
        var adapter = CreateStarted();

        adapter.OnDialog(["An NPC reply line.", "Another reply line."], VoiceType.Female);

        var evt = Assert.Single(_events);
        Assert.Equal(VoiceType.Female, evt.SuggestedVoice);
        Assert.All(evt.Segments!, s => Assert.Equal(VoiceType.Female, s.VoiceType));
    }

    [Fact]
    public void OnDialog_BatchedLines_BecomeOneEventWithSegments()
    {
        var adapter = CreateStarted();

        adapter.OnDialog(["An NPC reply line.", "A journal update line."]);

        var evt = Assert.Single(_events);
        Assert.NotNull(evt.Segments);
        Assert.Equal(2, evt.Segments!.Count);
        Assert.Equal("An NPC reply line. A journal update line.", evt.Text);
    }

    [Fact]
    public void OnDialog_RunsTextPipeline_AndDropsLinesItEmpties()
    {
        var pipeline = new TextPipeline(new HtmlStripper(), new WhitespaceNormalizer());
        var adapter = CreateStarted(pipeline: pipeline);

        adapter.OnDialog(["<b>Bold</b>   dialogue text.", "<p></p>"]);

        var evt = Assert.Single(_events);
        Assert.Equal("Bold dialogue text.", evt.Text);
        Assert.Null(evt.Segments);
    }

    [Fact]
    public void OnDialog_AllLinesEmpty_EmitsNothing()
    {
        var adapter = CreateStarted();

        adapter.OnDialog(["   ", ""]);

        Assert.Empty(_events);
    }
}
