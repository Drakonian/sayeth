using Sayeth.Core.GameData;

namespace Sayeth.Games.NWN1;

/// <summary>The parts of BioWare's Generic File Format needed to read creatures.</summary>
internal sealed class GffFile
{
    private const int LocalizedStringType = 12;
    private const int ListType = 15;

    private readonly byte[] _data;
    private readonly int _structs, _fields, _labels, _fieldData, _fieldIndices, _lists;

    public GffFile(byte[] data)
    {
        _data = data;
        _structs = data.Int32(8);
        _fields = data.Int32(16);
        _labels = data.Int32(24);
        _fieldData = data.Int32(32);
        _fieldIndices = data.Int32(40);
        _lists = data.Int32(48);
    }

    public int? Byte(int structIndex, string label) =>
        Find(structIndex, label) is var (type, value) && type == 0 ? value & 0xFF : null;

    /// <summary>Struct indices of a list field; empty when the field is absent.</summary>
    public IReadOnlyList<int> List(int structIndex, string label)
    {
        if (Find(structIndex, label) is not var (type, value) || type != ListType) return [];
        var list = (long)_lists + value;
        var items = new List<int>();
        for (var i = 1; i <= _data.Int32(list); i++)
            items.Add(_data.Int32(list + i * 4L));
        return items;
    }

    /// <summary>The text-table index and, when embedded, the first string with its language id.</summary>
    public (int TextIndex, int Language, byte[]? Embedded)? LocalizedString(int structIndex, string label)
    {
        if (Find(structIndex, label) is not var (type, value) || type != LocalizedStringType) return null;
        var start = (long)_fieldData + value;
        var textIndex = _data.Int32(start + 4);
        if (_data.Int32(start + 8) == 0) return (textIndex, 0, null);

        // The id is language * 2, plus 1 for the feminine form
        var language = _data.Int32(start + 12) / 2;
        var text = _data.AsSpan(checked((int)start + 20), _data.Int32(start + 16)).ToArray();
        return (textIndex, language, text);
    }

    private (int Type, int Value)? Find(int structIndex, string label)
    {
        var entry = _structs + structIndex * 12L;
        var count = _data.Int32(entry + 8);
        for (var i = 0; i < count; i++)
        {
            var index = count == 1 ? _data.Int32(entry + 4) : _data.Int32((long)_fieldIndices + _data.Int32(entry + 4) + i * 4L);
            var field = _fields + index * 12L;
            if (_data.FixedString(_labels + _data.Int32(field + 4) * 16L, 16) == label)
                return (_data.Int32(field), _data.Int32(field + 8));
        }
        return null;
    }
}
