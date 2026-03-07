using GameVoice.Core.TTS;

namespace GameVoice.Core.GameAdapter;

public interface ITextEvent
{
    string Text { get; }
    TextEventType Type { get; }
    VoiceType? SuggestedVoice { get; }
    DateTime Timestamp { get; }
    IReadOnlyList<TextSegment>? Segments { get; }
}
