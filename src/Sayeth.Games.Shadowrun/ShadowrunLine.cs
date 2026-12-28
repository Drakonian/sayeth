using Sayeth.Core.TTS;

namespace Sayeth.Games.Shadowrun;

internal enum ShadowrunLineKind
{
    Dialogue,
    PlayerReply,
    /// <summary>A speech bubble over a character's head.</summary>
    Remark,
    Narration
}

/// <param name="Text">As displayed, with the game's colour marks.</param>
/// <param name="Speaker">Null when nobody in particular says it.</param>
internal sealed record ShadowrunLine(ShadowrunLineKind Kind, string Text, ShadowrunSpeaker? Speaker = null);

/// <param name="Name">In English, whatever language the game is in.</param>
/// <param name="Voice">Narrator for things without a gender or a face, such as terminals.</param>
internal sealed record ShadowrunSpeaker(string Name, VoiceType Voice);
