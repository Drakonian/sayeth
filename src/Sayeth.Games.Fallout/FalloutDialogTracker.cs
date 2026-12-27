namespace Sayeth.Games.Fallout;

/// <summary>
/// Decides whether a read of Fallout's reply is a newly-displayed line worth
/// speaking. Pure and process-free so it can be unit-tested.
///
/// A line is new when the game counted another reply or opened another
/// conversation, even if the text repeats. "Tell me about" answers replace the
/// text without being counted, so changed text is new as well. Invalid text
/// (empty while the game prepares the next reply, or without letters) is
/// ignored until the real line arrives.
/// </summary>
internal sealed class FalloutDialogTracker
{
    private bool _shown;
    private int _count;
    private string _reply = "";
    private string _last = "";
    private bool _repeatSeen;

    /// <summary>Takes a line already on screen at attach as known, so it isn't spoken.</summary>
    public void Prime(FalloutReply reply)
    {
        _shown = reply.Shown;
        _count = reply.Count;
        _reply = _last = Normalize(reply.Text) ?? "";
        _repeatSeen = false;
    }

    /// <summary>
    /// True when <paramref name="reply"/> is a new line;
    /// <paramref name="clean"/> is the trimmed text to speak.
    /// </summary>
    public bool TryAccept(FalloutReply reply, out string clean)
    {
        clean = "";
        if (!reply.Shown)
        {
            _shown = false;
            return false;
        }
        if (Normalize(reply.Text) is not { } text) return false;

        if (_shown && reply.Count == _count)
        {
            // Leaving "Tell me about" puts the counted reply back on screen
            var isKnown = text == _last || text == _reply;
            _last = text;
            if (isKnown) return false;
        }
        else
        {
            // The game can count a reply an instant before replacing the text,
            // so a repeat has to be seen twice
            if (_shown && text == _last && !_repeatSeen)
            {
                _repeatSeen = true;
                return false;
            }
            _shown = true;
            _count = reply.Count;
            _reply = _last = text;
        }
        _repeatSeen = false;
        clean = text;
        return true;
    }

    private static string? Normalize(string raw)
    {
        var trimmed = raw.Trim();
        return trimmed.Length >= 2 && trimmed.Any(char.IsLetter) ? trimmed : null;
    }
}
