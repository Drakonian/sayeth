using GameVoice.Core.TTS;

namespace GameVoice.Core.GameAdapter;

public record TextEvent : ITextEvent
{
    public required string Text { get; init; }
    public TextEventType Type { get; init; } = TextEventType.Dialog;
    public VoiceType? SuggestedVoice { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    public IReadOnlyList<TextSegment>? Segments { get; init; }
}
