using Sayeth.Core.TTS;

namespace Sayeth.Core.GameAdapter;

public interface ITextEvent
{
    string Text { get; }
    TextEventType Type { get; }
    VoiceType? SuggestedVoice { get; }
    DateTime Timestamp { get; }
    IReadOnlyList<TextSegment>? Segments { get; }
}
