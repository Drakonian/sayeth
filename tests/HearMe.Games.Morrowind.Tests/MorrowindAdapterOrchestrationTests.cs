using HearMe.Core.GameAdapter;
using HearMe.Core.TextPipeline;
using HearMe.Core.TTS;

namespace HearMe.Games.Morrowind.Tests;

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

        adapter.OnDialog(["You must go to Balmora and find Caius Cosades."], isBaseline: false);

        var evt = Assert.Single(_events);
        Assert.Equal(TextEventType.Dialog, evt.Type);
        Assert.Equal(VoiceType.Female, evt.SuggestedVoice);
        Assert.Equal("You must go to Balmora and find Caius Cosades.", evt.Text);
    }

    [Fact]
    public void OnDialog_Baseline_IsNotSpoken()
    {
        var adapter = CreateStarted();

        adapter.OnDialog(["Old dialogue already on screen."], isBaseline: true);

        Assert.Empty(_events);
    }

    [Fact]
    public void OnDialog_BatchedLines_BecomeOneEventWithSegments()
    {
        var adapter = CreateStarted();

        adapter.OnDialog(["An NPC reply line.", "A journal update line."], isBaseline: false);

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

        adapter.OnDialog(["<b>Bold</b>   dialogue text.", "<p></p>"], isBaseline: false);

        var evt = Assert.Single(_events);
        Assert.Equal("Bold dialogue text.", evt.Text);
        Assert.Null(evt.Segments);
    }

    [Fact]
    public void OnDialog_AllLinesEmpty_EmitsNothing()
    {
        var adapter = CreateStarted();

        adapter.OnDialog(["   ", ""], isBaseline: false);

        Assert.Empty(_events);
    }
}
