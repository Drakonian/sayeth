namespace Sayeth.Games.Shadowrun;

/// <summary>
/// Recognises text the game has just put on the screen. It counts once it
/// reads the same twice in a row, since the game may be halfway through
/// replacing it.
/// </summary>
internal sealed class SettledText
{
    private (uint Source, string Text) _previous;
    private (uint Source, string Text) _reported;

    /// <param name="source">What shows the text; the same text from another source is new.</param>
    public bool IsNew(uint source, string text)
    {
        var current = (source, text);
        var isSettled = current == _previous;
        _previous = current;
        if (!isSettled || current == _reported || text.Length == 0) return false;
        _reported = current;
        return true;
    }

    /// <summary>Makes the same text count as new when it is shown again.</summary>
    public void Forget() => _reported = _previous = default;
}
