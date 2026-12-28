using System.Buffers.Binary;
using System.Text;

namespace Sayeth.Games.Shadowrun;

internal delegate bool ReadMemory(long address, byte[] buffer, int size);

/// <summary>
/// Reads the objects of a Unity 4.3 game by the names of their classes and
/// fields, which the game's .NET runtime keeps in memory. The layouts are the
/// ones used by the functions that runtime's mono.dll exports.
/// Whatever is unknown or unreadable comes back as zero or empty, so a game
/// version with other names gives silence rather than nonsense.
/// </summary>
internal sealed class MonoReader(ReadMemory read)
{
    /// <summary>mono.dll is built without address randomization and loads here.</summary>
    public const long ImageBase = 0x10000000;
    public const uint BuildTimestamp = 0x5298BE43;
    public const int PeHeaderPointer = 0x3C;
    public const int PeTimestamp = 0x08;

    public const long LoadedAssemblies = ImageBase + 0x1F3138;
    public const int ListData = 0x00;
    public const int ListNext = 0x04;
    public const int AssemblyImage = 0x40;
    public const int ImageName = 0x18;
    public const int ImageClassBuckets = 0x2AC;
    public const int ImageClassCount = 0x2B0;
    public const int ImageClassTable = 0x2B4;

    public const int ClassParent = 0x24;
    public const int ClassNestedIn = 0x28;
    public const int ClassName = 0x30;
    public const int ClassNamespace = 0x34;
    public const int ClassFieldCount = 0x64;
    public const int ClassFields = 0x74;
    public const int ClassRuntimeInfo = 0xA4;
    public const int ClassNext = 0xA8;
    public const int ClassSize = 0xAC;

    public const int FieldType = 0x00;
    public const int FieldName = 0x04;
    public const int FieldOffset = 0x0C;
    public const int FieldSize = 0x10;
    public const int TypeAttributes = 0x04;
    public const int StaticAttribute = 0x10;

    public const int RuntimeInfoVTable = 0x04;
    public const int VTableStatics = 0x0C;
    public const int StringLength = 0x08;
    public const int StringChars = 0x0C;
    public const int ArrayItems = 0x10;

    private const string GameAssembly = "Assembly-CSharp";
    private const int NameChunk = 32;
    private const int MaxNameBytes = 256;
    private const int MaxTextLength = 20_000;
    private const int MaxItems = 4096;
    private const int MaxFields = 1024;
    private const int MaxClassDepth = 32;

    private readonly record struct Field(uint DeclaringClass, int Offset);

    private readonly byte[] _word = new byte[4];
    private readonly byte[] _chunk = new byte[NameChunk];
    private readonly byte[] _name = new byte[MaxNameBytes + NameChunk];
    private readonly Dictionary<string, uint> _classes = [];
    private readonly Dictionary<uint, Dictionary<string, Field>> _fields = [];
    private readonly Dictionary<uint, Dictionary<string, Field>> _statics = [];
    private uint _image;
    private uint _scannedCount;

    public static bool IsKnownRuntime(ReadMemory read)
    {
        var word = new byte[4];
        return read(ImageBase + PeHeaderPointer, word, 4)
            && read(ImageBase + BinaryPrimitives.ReadUInt32LittleEndian(word) + PeTimestamp, word, 4)
            && BinaryPrimitives.ReadUInt32LittleEndian(word) == BuildTimestamp;
    }

    /// <summary>The object a static field of one of the game's own classes holds.</summary>
    public uint Static(string className, string field)
    {
        var type = FindClass(className);
        if (type == 0 || !FieldsOf(type, _statics, isStatic: true).TryGetValue(field, out var found)) return 0;
        var statics = Follow(found.DeclaringClass, ClassRuntimeInfo, RuntimeInfoVTable, VTableStatics);
        return statics == 0 ? 0 : Word(statics + found.Offset);
    }

    public uint Object(uint obj, string field) => AddressOf(obj, field) is { } address ? Word(address) : 0;

    public int Number(uint obj, string field) => (int)Object(obj, field);

    public float Fraction(uint obj, string field) => BitConverter.UInt32BitsToSingle(Object(obj, field));

    public bool Flag(uint obj, string field) =>
        AddressOf(obj, field) is { } address && read(address, _word, 1) && _word[0] != 0;

    public string Text(uint obj, string field) => String(Object(obj, field));

    public string String(uint str)
    {
        if (str == 0) return "";
        var length = Word(str + StringLength);
        if (length is 0 or > MaxTextLength) return "";
        var chars = new byte[length * 2];
        return read(str + StringChars, chars, chars.Length) ? Encoding.Unicode.GetString(chars) : "";
    }

    /// <summary>The objects in a List&lt;T&gt;.</summary>
    public IReadOnlyList<uint> Items(uint obj, string field)
    {
        var list = Object(obj, field);
        var items = Object(list, "_items");
        var count = Number(list, "_size");
        if (items == 0 || count is <= 0 or > MaxItems) return [];
        var data = new byte[count * 4];
        if (!read(items + ArrayItems, data, data.Length)) return [];
        return Enumerable.Range(0, count).Select(i => WordIn(data, i * 4)).ToList();
    }

    /// <summary>
    /// False for a Unity object that was destroyed, such as anything from an
    /// earlier scene. Its .NET side stays readable for as long as it is referenced.
    /// </summary>
    public bool IsAlive(uint obj) =>
        AddressOf(obj, "m_UnityRuntimeReferenceData") is { } reference && Word(reference + 4) != 0;

    private long? AddressOf(uint obj, string field)
    {
        if (obj == 0) return null;
        var type = Word(Word(obj));
        return type != 0 && FieldsOf(type, _fields, isStatic: false).TryGetValue(field, out var found)
            ? obj + found.Offset
            : null;
    }

    private Dictionary<string, Field> FieldsOf(uint type, Dictionary<uint, Dictionary<string, Field>> cache, bool isStatic)
    {
        if (cache.TryGetValue(type, out var known)) return known;
        var fields = new Dictionary<string, Field>();
        var isComplete = true;
        var depth = 0;
        for (var c = type; c != 0 && depth < MaxClassDepth; c = Word(c + ClassParent), depth++)
        {
            var count = Word(c + ClassFieldCount);
            if (count == 0) continue;
            var start = Word(c + ClassFields);
            var data = new byte[Math.Min(count, MaxFields) * FieldSize];
            if (start == 0 || !read(start, data, data.Length))
            {
                isComplete = false;
                continue;
            }
            for (var at = 0; at < data.Length; at += FieldSize)
            {
                var attributes = Word(WordIn(data, at + FieldType) + TypeAttributes);
                if ((attributes & StaticAttribute) != 0 == isStatic)
                    fields.TryAdd(Name(WordIn(data, at + FieldName)), new Field(c, (int)WordIn(data, at + FieldOffset)));
            }
        }
        // The runtime fills in a class's fields when the game first uses it
        if (isComplete && fields.Count > 0) cache[type] = fields;
        return fields;
    }

    private uint FindClass(string name)
    {
        if (_classes.TryGetValue(name, out var known)) return known;
        if (_image == 0) _image = FindGameImage();
        if (_image == 0) return 0;

        // Classes are added as the game first uses them, and never removed
        var count = Word(_image + ImageClassCount);
        if (count == _scannedCount) return 0;

        var buckets = new byte[Math.Min(Word(_image + ImageClassBuckets), 1 << 16) * 4];
        if (!read(Word(_image + ImageClassTable), buckets, buckets.Length)) return 0;
        var data = new byte[ClassSize];
        var seen = 0u;
        for (var at = 0; at < buckets.Length; at += 4)
            for (var c = WordIn(buckets, at); c != 0 && seen <= count && read(c, data, data.Length); c = WordIn(data, ClassNext))
            {
                seen++;
                if (WordIn(data, ClassNestedIn) == 0 && Name(WordIn(data, ClassNamespace)).Length == 0)
                    _classes.TryAdd(Name(WordIn(data, ClassName)), c);
            }
        // Fewer means the game was rearranging the table meanwhile: look again next time
        if (seen == count) _scannedCount = count;
        return _classes.GetValueOrDefault(name);
    }

    private uint FindGameImage()
    {
        var entry = Word(LoadedAssemblies);
        for (var i = 0; entry != 0 && i < MaxItems; i++, entry = Word(entry + ListNext))
        {
            var image = Follow(entry, ListData, AssemblyImage);
            if (image != 0 && Name(Word(image + ImageName)) == GameAssembly) return image;
        }
        return 0;
    }

    private uint Follow(uint address, params ReadOnlySpan<int> offsets)
    {
        foreach (var offset in offsets)
        {
            if (address == 0) return 0;
            address = Word(address + offset);
        }
        return address;
    }

    private uint Word(long address) => address != 0 && read(address, _word, 4) ? WordIn(_word, 0) : 0;

    private static uint WordIn(byte[] data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));

    private string Name(uint address)
    {
        if (address == 0) return "";
        var length = 0;
        while (length < MaxNameBytes)
        {
            // A name can end right before unreadable memory
            var size = read(address + length, _chunk, NameChunk) ? NameChunk : read(address + length, _chunk, 1) ? 1 : 0;
            if (size == 0) return "";
            var end = Array.IndexOf(_chunk, (byte)0, 0, size);
            Array.Copy(_chunk, 0, _name, length, end < 0 ? size : end);
            length += end < 0 ? size : end;
            if (end >= 0) return Encoding.UTF8.GetString(_name, 0, length);
        }
        return "";
    }
}
