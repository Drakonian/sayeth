namespace Sayeth.Games.BGEE;

/// <summary>
/// Follows the conversation of Planescape: Torment. Its interface scripts keep
/// it as a list with an object per line, so a repeated line is another object.
/// </summary>
internal sealed class TormentDialogReader(ReadMemory read, long luaStateAddress) : IInfinityDialogReader
{
    private const string ConversationVariable = "dialogTable";
    private const string TextField = "text";
    // Only the numbered replies the player can choose from have it
    private const string ReplyField = "marker";

    private readonly LuaReader _lua = new(read, luaStateAddress);
    private readonly InfinitySpeaker _speaker = new(read, luaStateAddress, InfinitySpeaker.Layout.Torment);
    private long[]? _known;

    public IReadOnlyList<InfinitySpokenLine> TakeNew()
    {
        if (_lua.GlobalTable(ConversationVariable) is not { } table || _lua.TablesIn(table) is not { } entries) return [];
        var known = _known;
        _known = entries;
        if (known == null || entries.AsSpan().SequenceEqual(known)) return [];

        var result = new List<InfinitySpokenLine>();
        foreach (var entry in entries.Except(known))
        {
            if (_lua.HasField(entry, ReplyField)
                || _lua.StringField(entry, TextField) is not { } raw
                || InfinityLine.ParseTorment(raw) is not { } line) continue;
            result.Add(new InfinitySpokenLine(line,
                line.Kind == InfinityLineKind.Dialogue ? _speaker.Gender(line.Speaker) : null));
        }
        return result;
    }
}
