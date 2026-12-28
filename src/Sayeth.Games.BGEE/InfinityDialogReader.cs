using Sayeth.Core.TTS;

namespace Sayeth.Games.BGEE;

/// <param name="Gender">Known when the speaker could be identified in the game.</param>
public sealed record InfinitySpokenLine(InfinityLine Line, VoiceType? Gender);

internal interface IInfinityDialogReader
{
    /// <summary>Lines added since the last call; the ones already there at the first are not reported.</summary>
    IReadOnlyList<InfinitySpokenLine> TakeNew();
}

/// <summary>
/// Follows the message log of the Baldur's Gates and Icewind Dale. The game
/// keeps it, and the text of the dialogue window, in variables of its
/// interface scripts.
/// </summary>
internal sealed class InfinityDialogReader(ReadMemory read, long luaStateAddress) : IInfinityDialogReader
{
    private const string LogVariable = "combatLog";
    private const string DialogueVariable = "worldNPCDialogText";

    // The game can close the window a moment before it logs the reply that did so
    private const int LooksForReply = 2;

    private readonly LuaReader _lua = new(read, luaStateAddress);
    private readonly InfinitySpeaker _speaker = new(read, luaStateAddress, InfinitySpeaker.Layout.BaldursGate);
    private readonly InfinityLogTracker _tracker = new();
    private List<string> _undecided = [];
    private int _looksForReply;

    public IReadOnlyList<InfinitySpokenLine> TakeNew()
    {
        if (_lua.GlobalTable(LogVariable) is not { } table || _lua.StringsIn(table) is not { } log) return [];
        var added = _tracker.TakeNew(log);
        // The game fills the log first, so the dialogue is read after it
        var dialogue = _lua.GlobalString(DialogueVariable) is { } text ? _lua.Text(text) ?? "" : "";

        var waiting = _undecided;
        _undecided = [];
        var result = new List<InfinitySpokenLine>();
        foreach (var raw in waiting) Add(raw, isLastLook: true);
        foreach (var address in added.Span)
            if (_lua.Text(address) is { } raw) Add(raw, isLastLook: false);

        if (dialogue.Length > 0) _looksForReply = LooksForReply;
        else if (_looksForReply > 0) _looksForReply--;
        return result;

        void Add(string raw, bool isLastLook)
        {
            if (InfinityLine.Parse(raw, dialogue, _looksForReply > 0) is not { } line) return;
            // What follows the reply is a remark, such as the character's shout after the talk
            if (line.Kind == InfinityLineKind.PlayerReply) _looksForReply = 0;
            // Its dialogue window may be a moment away
            if (line.Kind == InfinityLineKind.System && !isLastLook) _undecided.Add(raw);
            else result.Add(new InfinitySpokenLine(line,
                line.Kind == InfinityLineKind.Dialogue ? _speaker.Gender(line.Speaker) : null));
        }
    }
}
