using System.Buffers.Binary;
using System.Text;

namespace Sayeth.Games.BGEE;

public delegate bool ReadMemory(long address, byte[] buffer, int size);

/// <summary>
/// Reads global variables of the game's 64-bit Lua 5.2, which runs its whole
/// interface. Everything is optional: while the game starts, or if the layout
/// is another one, the answers are null.
/// </summary>
/// <param name="stateAddress">Where the game keeps its pointer to the Lua state.</param>
internal sealed class LuaReader(ReadMemory read, long stateAddress)
{
    private const int StateGlobals = 0x18;
    private const int Registry = 0x40;
    private const int GlobalsInRegistry = 0x10;
    private const int TableNodeCountLog2 = 0x0B;
    private const int TableArrayLength = 0x0C;
    private const int TableArray = 0x10;
    private const int TableNodes = 0x18;
    private const int ValueSize = 16;
    private const int ValueType = 8;
    private const int NodeSize = 40;
    private const int NodeKey = 16;
    private const int NodeKeyType = 24;
    private const int StringLength = 0x10;
    private const int StringText = 0x18;

    private const int BasicTypeMask = 0x0F;
    private const int NilType = 0;
    private const int StringType = 4;
    private const int TableType = 5;

    private const int MaxNodeCountLog2 = 20;
    private const int MaxArrayLength = 65_536;
    private const int MaxTextBytes = 1 << 20;

    private readonly byte[] _word = new byte[8];
    private readonly Dictionary<string, (long Node, long Key)> _found = [];
    private long _nodes;

    public long? GlobalString(string name) => Global(name, StringType);

    public long? GlobalTable(string name) => Global(name, TableType);

    /// <summary>The strings at the start of a list; null when it changed while being read.</summary>
    public long[]? StringsIn(long list) => ItemsIn(list, StringType);

    /// <summary>The tables at the start of a list; null when it changed while being read.</summary>
    public long[]? TablesIn(long list) => ItemsIn(list, TableType);

    public string? StringField(long table, string name) =>
        FieldNode(table, name) is { } node && Int32(node + ValueType) is { } type && (type & BasicTypeMask) == StringType
        && Pointer(node) is { } text
            ? Text(text)
            : null;

    public bool HasField(long table, string name) =>
        FieldNode(table, name) is { } node && Int32(node + ValueType) is not (null or NilType);

    private long[]? ItemsIn(long table, int type)
    {
        if (Int32(table + TableArrayLength) is not { } length || length is < 0 or > MaxArrayLength) return null;
        if (length == 0) return [];
        if (Pointer(table + TableArray) is not { } array) return null;

        var values = new byte[length * ValueSize];
        var again = new byte[values.Length];
        if (!read(array, values, values.Length) || !read(array, again, again.Length)
            || !values.AsSpan().SequenceEqual(again)) return null;

        var items = new List<long>();
        for (var i = 0; i < values.Length && IsType(values, i + ValueType, type); i += ValueSize)
            items.Add(BinaryPrimitives.ReadInt64LittleEndian(values.AsSpan(i)));
        return [.. items];
    }

    public string? Text(long luaString)
    {
        if (Int64(luaString + StringLength) is not { } length || length is < 0 or > MaxTextBytes) return null;
        var bytes = new byte[length];
        return read(luaString + StringText, bytes, bytes.Length) ? Encoding.UTF8.GetString(bytes) : null;
    }

    private long? FieldNode(long table, string name) =>
        Byte(table + TableNodeCountLog2) is { } countLog2 && Pointer(table + TableNodes) is { } nodes
            ? NodeWithKey(nodes, countLog2, name)?.Node
            : null;

    private long? Global(string name, int type)
    {
        if (FindNode(name) is not { } node || Int32(node + ValueType) is not { } actual
            || (actual & BasicTypeMask) != type) return null;
        return Pointer(node);
    }

    private long? FindNode(string name)
    {
        if (Pointer(stateAddress) is not { } state
            || Pointer(state + StateGlobals) is not { } shared
            || Pointer(shared + Registry) is not { } registry
            || Pointer(registry + TableArray) is not { } registryArray
            || Pointer(registryArray + GlobalsInRegistry) is not { } globals
            || Byte(globals + TableNodeCountLog2) is not { } countLog2
            || Pointer(globals + TableNodes) is not { } nodes) return null;

        // Lua moves entries as globals are added, within the table or to a
        // new one; the old table's memory can look intact long after that
        if (nodes != _nodes) _found.Clear();
        _nodes = nodes;
        if (_found.TryGetValue(name, out var known) && Int64(known.Node + NodeKey) == known.Key) return known.Node;

        if (NodeWithKey(nodes, countLog2, name) is not { } found) return null;
        _found[name] = found;
        return found.Node;
    }

    private (long Node, long Key)? NodeWithKey(long nodes, byte countLog2, string name)
    {
        if (countLog2 > MaxNodeCountLog2) return null;
        var bytes = new byte[(1 << countLog2) * NodeSize];
        if (!read(nodes, bytes, bytes.Length)) return null;
        for (var i = 0; i < bytes.Length; i += NodeSize)
        {
            if (!IsType(bytes, i + NodeKeyType, StringType)) continue;
            var key = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(i + NodeKey));
            if (Int64(key + StringLength) == name.Length && Text(key) == name) return (nodes + i, key);
        }
        return null;
    }

    private static bool IsType(byte[] bytes, int offset, int type) =>
        (BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset)) & BasicTypeMask) == type;

    private long? Pointer(long address) => Int64(address) is { } value and not 0 ? value : null;

    private long? Int64(long address) =>
        read(address, _word, 8) ? BinaryPrimitives.ReadInt64LittleEndian(_word) : null;

    private int? Int32(long address) =>
        read(address, _word, 4) ? BinaryPrimitives.ReadInt32LittleEndian(_word) : null;

    private byte? Byte(long address) => read(address, _word, 1) ? _word[0] : null;
}
