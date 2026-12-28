using Sayeth.Core.GameAdapter;
using Sayeth.Core.TextPipeline;
using Sayeth.Core.TTS;
using static Sayeth.Games.Shadowrun.ShadowrunLineKind;

namespace Sayeth.Games.Shadowrun.Tests;

/// <summary>Feeds lines to the adapter as its watcher does, and checks the events it emits.</summary>
public class ShadowrunAdapterTests : IDisposable
{
    private static readonly ShadowrunSpeaker Monika = new("Monika", VoiceType.Female);

    private readonly List<ITextEvent> _events = [];
    private ShadowrunAdapter? _adapter;

    private ITextEvent? Emit(ShadowrunConfig? config, Dictionary<string, VoiceType>? voices, params ShadowrunLine[] lines)
    {
        // No such process, so that a running game can't add lines of its own
        config ??= new ShadowrunConfig();
        config.ProcessName = "sayeth-no-such-game";
        _adapter = new ShadowrunAdapter(config, new TextPipeline([new HtmlStripper(), new WhitespaceNormalizer()]), voices);
        _adapter.Start(_events.Add);
        _adapter.OnLines(lines);
        return _events.SingleOrDefault();
    }

    public void Dispose() => _adapter?.Dispose();

    [Fact]
    public void Dialogue_AlternatesBetweenSpeakerAndNarrator()
    {
        var evt = Emit(null, null, new ShadowrunLine(Dialogue, "Relax.\n\n{{EDD085}}[She raises her arm.]{{-}}\n\nEiger?", Monika));

        Assert.NotNull(evt);
        Assert.Equal(TextEventType.Dialog, evt.Type);
        Assert.Equal("Relax. She raises her arm. Eiger?", evt.Text);
        Assert.Equal([new("Relax.", VoiceType.Female), new("She raises her arm.", VoiceType.Narrator), new("Eiger?", VoiceType.Female)], evt.Segments);
    }

    [Fact]
    public void Telepathy_IsNotTakenForAnHtmlTag() =>
        Assert.Equal("Welcome, child.", Emit(null, null, new ShadowrunLine(Dialogue, "<Welcome, child.>", Monika))?.Text);

    [Fact]
    public void LineOfNobody_IsReadByTheNarrator()
    {
        var evt = Emit(null, null, new ShadowrunLine(Dialogue, "ACCESS DENIED"));
        Assert.Equal(VoiceType.Narrator, evt?.SuggestedVoice);
        Assert.Null(evt?.Segments);
    }

    [Theory]
    [InlineData((int)Remark, TextEventType.Bark)]
    [InlineData((int)Narration, TextEventType.Narration)]
    [InlineData((int)Dialogue, TextEventType.Dialog)]
    public void KindOfLine_DecidesTheEventType(int kind, TextEventType type) =>
        Assert.Equal(type, Emit(null, null, new ShadowrunLine((ShadowrunLineKind)kind, "Hoi."))?.Type);

    [Fact]
    public void PlayersReply_IsSkippedUnlessAskedFor()
    {
        Assert.Null(Emit(null, null, new ShadowrunLine(PlayerReply, "Yes.")));

        var evt = Emit(new ShadowrunConfig { ReadPlayerChoices = true }, null,
            new ShadowrunLine(PlayerReply, "{{D7E9E8}}[Nod.]{{-}} Yes."), new ShadowrunLine(Dialogue, "Good.", Monika));
        Assert.Equal([new("Nod.", VoiceType.Narrator), new("Yes.", VoiceType.Protagonist), new("Good.", VoiceType.Female)], evt?.Segments);
    }

    [Fact]
    public void VoiceMap_CorrectsACharacter() => Assert.Equal(VoiceType.Male,
        Emit(null, new() { ["Monika"] = VoiceType.Male }, new ShadowrunLine(Dialogue, "Hoi.", Monika))?.SuggestedVoice);
}
