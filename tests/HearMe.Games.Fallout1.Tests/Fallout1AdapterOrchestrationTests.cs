using HearMe.Core.GameAdapter;
using HearMe.Core.TextPipeline;
using HearMe.Core.TTS;
using HearMe.Games.Fallout1;

namespace HearMe.Games.Fallout1.Tests;

/// <summary>
/// Drives Fallout1Adapter.OnLine directly (the callback the memory watcher
/// fires for each newly-displayed line) and asserts on the emitted ITextEvents.
/// </summary>
public class Fallout1AdapterOrchestrationTests : IDisposable
{
    private readonly List<ITextEvent> _events = [];
    private Fallout1Adapter? _adapter;

    private Fallout1Adapter CreateStarted(Fallout1Config? config = null, TextPipeline? pipeline = null)
    {
        _adapter = new Fallout1Adapter(config ?? new Fallout1Config(), pipeline);
        _adapter.Start(_events.Add);
        return _adapter;
    }

    public void Dispose() => _adapter?.Dispose();

    [Fact]
    public void OnLine_EmitsDialogEvent_WithConfiguredVoice()
    {
        var adapter = CreateStarted(new Fallout1Config { DialogueVoice = VoiceType.Female });

        adapter.OnLine("You're welcome to take supplies if you need them.");

        var evt = Assert.Single(_events);
        Assert.Equal(TextEventType.Dialog, evt.Type);
        Assert.Equal(VoiceType.Female, evt.SuggestedVoice);
        Assert.Equal("You're welcome to take supplies if you need them.", evt.Text);
        Assert.Null(evt.Segments);
    }

    [Fact]
    public void OnLine_RunsTextPipeline()
    {
        var pipeline = new TextPipeline(new HtmlStripper(), new WhitespaceNormalizer());
        var adapter = CreateStarted(pipeline: pipeline);

        adapter.OnLine("Well,   everyone's    pretty nervous.");

        var evt = Assert.Single(_events);
        Assert.Equal("Well, everyone's pretty nervous.", evt.Text);
    }

    [Fact]
    public void OnLine_PipelineEmptiesText_EmitsNothing()
    {
        var pipeline = new TextPipeline(new HtmlStripper(), new WhitespaceNormalizer());
        var adapter = CreateStarted(pipeline: pipeline);

        adapter.OnLine("<p></p>");

        Assert.Empty(_events);
    }

    [Fact]
    public void OnLine_WhitespaceOnly_EmitsNothing()
    {
        var adapter = CreateStarted();

        adapter.OnLine("   ");

        Assert.Empty(_events);
    }
}
