namespace Sayeth.Games.Morrowind;

/// <summary>
/// Picks the replies that are new since the last look. The window keeps every
/// reply of the conversation and adds an element for each new one, so asking
/// about the same topic again is new although the text is the same.
/// </summary>
internal sealed class MorrowindDialogTracker
{
    // One failed read must not look like the end of the conversation, or all
    // of it would be spoken again
    private const int MissesUntilClosed = 2;

    private readonly Dictionary<uint, string> _known = [];
    private uint _window;
    private int _misses;

    public List<DialogReply> TakeNew(DialogContent? content)
    {
        if (content == null)
        {
            if (++_misses >= MissesUntilClosed) _known.Clear();
            return [];
        }

        _misses = 0;
        if (content.Window != _window) _known.Clear();
        _window = content.Window;

        var replies = content.Replies.Where(r => _known.GetValueOrDefault(r.Element) != r.Text).ToList();
        foreach (var reply in replies)
            _known[reply.Element] = reply.Text;
        return replies;
    }
}
