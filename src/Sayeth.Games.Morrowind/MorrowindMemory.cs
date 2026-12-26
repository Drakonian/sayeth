using System.Buffers.Binary;
using System.Text;

namespace Sayeth.Games.Morrowind;

public delegate bool ReadMemory(uint address, byte[] buffer, int size);

/// <summary>
/// Typed reads of the game's memory, and the addresses and layouts the reader
/// needs. They are those documented by the MWSE project for the final
/// Morrowind.exe, which always loads at 0x400000.
/// </summary>
internal sealed class MorrowindMemory(ReadMemory read, Encoding encoding)
{
    public const uint WorldController = 0x7C67DC;
    public const uint MainMenuRoot = 0x7D1C28;
    public const uint DialogMenuId = 0x7D3442;
    public const uint PropertyTreeNil = 0x7D1CEC;

    public const int ElementName = 0x08;
    public const int ElementId = 0x14;
    public const int ElementChildren = 0x18;
    public const int ElementProperties = 0x2C;
    public const int ElementText = 0x168;
    public const int VectorFirst = 0x04;
    public const int VectorEnd = 0x08;
    public const int TreeHead = 0x04;
    public const int NodeLeft = 0x00;
    public const int NodeParent = 0x04;
    public const int NodeRight = 0x08;
    public const int NodeValue = 0x10;
    public const int NodeValueType = 0x14;
    // One byte; the game leaves whatever was in memory in the bytes after it
    public const byte PointerProperty = 8;

    public const int ObjectTag = 0x04;
    public const int MobileReference = 0x14;
    public const int ReferenceBaseObject = 0x28;
    public const int ActorFlags = 0x34;
    public const uint FemaleFlag = 0x1;
    public const uint BaseRecordFlag = 0x8;
    public const int CopyBaseNpc = 0x6C;
    public const int NpcName = 0x70;
    public const int NpcFactionRank = 0xAA;
    public const int NpcRace = 0xB0;
    public const int NpcClass = 0xB4;
    public const int NpcFaction = 0xB8;
    public const int RecordName = 0x30;
    public const int RecordNameLength = 32;
    public const int FactionRankNames = 0x50;
    public const int FactionRanks = 10;
    public const int FactionPlayerRank = 0x294;
    public const int WorldMobManager = 0x5C;
    public const int MobManagerProcessManager = 0x24;

    private const int TextChunk = 64;
    private const int MaxTextBytes = 8192;

    private readonly byte[] _buffer = new byte[TextChunk];

    public uint? Word(uint address) =>
        read(address, _buffer, 4) ? BinaryPrimitives.ReadUInt32LittleEndian(_buffer) : null;

    public short? Short(uint address) =>
        read(address, _buffer, 2) ? BinaryPrimitives.ReadInt16LittleEndian(_buffer) : null;

    public byte? Byte(uint address) => read(address, _buffer, 1) ? _buffer[0] : null;

    /// <summary>Follows a pointer; null when it is unreadable or zero.</summary>
    public uint? Pointer(uint address) => Word(address) is { } value && value != 0 ? value : null;

    /// <summary>The four-character type tag every game object carries, e.g. "NPC_".</summary>
    public string? Tag(uint obj) =>
        read(obj + ObjectTag, _buffer, 4) ? Encoding.Latin1.GetString(_buffer, 0, 4) : null;

    /// <summary>Null-terminated text behind a pointer.</summary>
    public string? TextAt(uint pointerAddress)
    {
        if (Pointer(pointerAddress) is not { } address) return null;
        var bytes = new List<byte>();
        while (bytes.Count < MaxTextBytes)
        {
            // A short string can end right before unreadable memory
            var size = read(address, _buffer, TextChunk) ? TextChunk : read(address, _buffer, 1) ? 1 : 0;
            if (size == 0) return null;
            var end = Array.IndexOf(_buffer, (byte)0, 0, size);
            bytes.AddRange(_buffer.AsSpan(0, end < 0 ? size : end));
            if (end >= 0) return encoding.GetString(bytes.ToArray());
            address += (uint)size;
        }
        return null;
    }

    /// <summary>Text stored inline in a fixed 32-byte field.</summary>
    public string? InlineText(uint address)
    {
        if (!read(address, _buffer, RecordNameLength)) return null;
        var end = Array.IndexOf(_buffer, (byte)0, 0, RecordNameLength);
        return encoding.GetString(_buffer, 0, end < 0 ? RecordNameLength : end);
    }
}
