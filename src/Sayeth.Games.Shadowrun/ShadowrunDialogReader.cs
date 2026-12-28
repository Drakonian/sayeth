namespace Sayeth.Games.Shadowrun;

/// <summary>Reads the lines the game displays.</summary>
internal sealed class ShadowrunDialogReader
{
    // Text already on the screen is reported by the second look at the latest
    private const int LooksAtOldText = 2;

    private readonly ConversationReader _conversation;
    private readonly StoryTextReader _story;
    private readonly FloatingTextReader _floating;
    private int _looks;

    public ShadowrunDialogReader(ReadMemory read)
    {
        var mono = new MonoReader(read);
        var characters = new CharacterReader(mono);
        _conversation = new ConversationReader(mono, characters);
        _story = new StoryTextReader(mono);
        _floating = new FloatingTextReader(mono, characters);
    }

    /// <summary>The lines that appeared since the last call, in the order to speak them.</summary>
    public IReadOnlyList<ShadowrunLine> TakeNew()
    {
        var lines = _conversation.TakeNew();
        lines.AddRange(_story.TakeNew());
        var floating = _floating.TakeNew();
        // A passer-by's remark would cut off the text the player is reading
        if (!_conversation.IsOpen && !_story.IsShowing) lines.AddRange(floating);

        if (_looks == LooksAtOldText) return lines;
        _looks++;
        return [];
    }
}
