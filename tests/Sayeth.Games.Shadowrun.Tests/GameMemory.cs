using System.Text;
using static Sayeth.Games.Shadowrun.MonoReader;

namespace Sayeth.Games.Shadowrun.Tests;

/// <summary>A sparse copy of the game's memory: its .NET runtime, classes and objects.</summary>
internal sealed class GameMemory
{
    private const int Buckets = 7;

    private readonly Dictionary<long, byte> _bytes = [];
    private readonly Dictionary<string, (uint Address, uint VTable, Dictionary<string, int> Fields)> _classes = [];
    private readonly uint _image;
    private readonly uint _table;
    private uint _next = 0x05000000;
    private uint _classCount;

    public GameMemory()
    {
        Write(ImageBase + PeHeaderPointer, 0x100u);
        Write(ImageBase + 0x100 + PeTimestamp, BuildTimestamp);

        _table = Allocate(Buckets * 4);
        _image = Allocate(0x300);
        Write(_image + ImageName, Name("Assembly-CSharp"));
        Write(_image + ImageClassBuckets, (uint)Buckets);
        Write(_image + ImageClassTable, _table);
        var otherImage = Allocate(0x300);
        Write(otherImage + ImageName, Name("mscorlib"));
        Write(LoadedAssemblies, ListEntry(otherImage, ListEntry(_image, 0)));

        Class("Object", null, "m_UnityRuntimeReferenceData cachedPtr");
        Singleton("ConversationManager", "thisAnchor thisOwnerPlayer currentNode currentLink responseList responseInput isOn isAnimating waitForContinue");
        Singleton("PopupManager", "SpeechBubbleList GMTextList");
        Singleton("HUDManager", "fullscreenGMText");
        Singleton("SceneLoader", "tempLoadScene sceneDef");
        Singleton("PDA", "thisEpilogueScreen");
        Class("RunManager", "Object", "_grid", "instance");
        Class("TileGrid", "Object", "allPlayers");
        Class("Prop", "Object", "propInstance generalTags");
        Class("Player", "Prop", "actorName portraitName thisGender thisBody");
        Class("PlayerBody", "Object", "hudRoot");
        Class("PropInstance", null, "isoProp");
        Class("IsoProp", null, "_idRef");
        Class("IDRef", null, "_id");
        Class("ConversationAnchor", "Object", "textLabel");
        Class("ConversationNode", null, "_text _nodeType _branches _sourceInSceneRef _sourceWithTagInScene");
        Class("ConversationLink", null, "_responseText");
        Class("ConversationResponse", "Object", "text index");
        Class("UILabel", "Object", "mText");
        Class("FloatingText", "Object", "label rootTransform lifetime delayTime queuedChild");
        Class("TempLoadScene", "Object", "titleLabel bodyLabel requiresContinueButton");
        Class("SceneDef", null, "_scene_synopsis");
        Class("FullscreenGMText", "Object", "activeText isVisible curTime");
        Class("EpilogueScreen", "Object", "epilogueText backCB");
        Class("List", null, "_items _size");
    }

    public bool Read(long address, byte[] buffer, int size)
    {
        for (var i = 0; i < size; i++)
            if (!_bytes.TryGetValue(address + i, out buffer[i])) return false;
        return true;
    }

    public void Write(long address, uint value) => Write(address, BitConverter.GetBytes(value));

    public void Class(string name, string? parent, string fields, string statics = "", string nameSpace = "")
    {
        var layout = parent == null ? [] : new Dictionary<string, int>(_classes[parent].Fields);
        var type = Allocate(ClassSize);
        Write(type + ClassName, Name(name.Split('/')[0]));
        Write(type + ClassNamespace, Name(nameSpace));
        if (parent != null) Write(type + ClassParent, _classes[parent].Address);

        var staticType = Allocate(8);
        Write(staticType + TypeAttributes, StaticAttribute);
        var instanceType = Allocate(8);
        var own = fields.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(f => (Name: f, Type: instanceType, Offset: layout[f] = 8 + layout.Count * 4))
            .Concat(statics.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((f, i) => (Name: f, Type: staticType, Offset: i * 4)))
            .ToList();
        var table = Allocate(own.Count * FieldSize + 4);
        for (var i = 0; i < own.Count; i++)
        {
            Write(table + i * FieldSize + FieldType, own[i].Type);
            Write(table + i * FieldSize + FieldName, Name(own[i].Name));
            Write(table + i * FieldSize + FieldOffset, (uint)own[i].Offset);
        }
        Write(type + ClassFields, table);
        Write(type + ClassFieldCount, (uint)own.Count);

        var vtable = Allocate(0x10);
        Write(vtable, type);
        Write(vtable + VTableStatics, Allocate(0x20));
        var runtimeInfo = Allocate(8);
        Write(runtimeInfo + RuntimeInfoVTable, vtable);
        Write(type + ClassRuntimeInfo, runtimeInfo);
        _classes[name] = (type, vtable, layout);

        var bucket = _table + _classCount % Buckets * 4;
        Write(type + ClassNext, Word(bucket));
        Write(bucket, type);
        Write(_image + ImageClassCount, ++_classCount);
    }

    /// <summary>A class deriving from its own SceneSingletonBehavior&lt;T&gt;, which holds the instance.</summary>
    private void Singleton(string name, string fields)
    {
        var parent = "SceneSingletonBehavior`1/" + name;
        Class(parent, "Object", "", "_instance");
        Class(name, parent, fields);
    }

    /// <summary>Sets where the runtime keeps a class's fields, which it leaves empty until the first use.</summary>
    public uint SwapFields(string className, uint fields)
    {
        var address = _classes[className].Address + ClassFields;
        var previous = Word(address);
        Write(address, fields);
        return previous;
    }

    public void SetStatic(string className, string field, uint value)
    {
        var owner = field == "_instance" ? "SceneSingletonBehavior`1/" + className : className;
        Write(Word(_classes[owner].VTable + VTableStatics), value);
    }

    public uint New(string className, params (string Field, object Value)[] values)
    {
        var (_, vtable, fields) = _classes[className];
        var obj = Allocate(8 + fields.Count * 4);
        Write(obj, vtable);
        if (fields.TryGetValue("m_UnityRuntimeReferenceData", out var native)) Write(obj + native + 4, 1u);
        foreach (var (field, value) in values) Set(obj, className, field, value);
        return obj;
    }

    public void Set(uint obj, string className, string field, object value)
    {
        var address = obj + _classes[className].Fields[field];
        switch (value)
        {
            case uint pointer: Write(address, pointer); break;
            case int number: Write(address, (uint)number); break;
            case float fraction: Write(address, BitConverter.GetBytes(fraction)); break;
            // The bytes after a bool belong to other fields
            case bool flag: Write(address, [flag ? (byte)1 : (byte)0, 0xAB, 0xCD, 0xEF]); break;
            case string text: Write(address, String(text)); break;
            case uint[] items: Write(address, List(items)); break;
            default: throw new ArgumentException(value.GetType().Name);
        }
    }

    public void Destroy(uint obj, string className) =>
        Write(obj + _classes[className].Fields["m_UnityRuntimeReferenceData"] + 4, 0u);

    public uint String(string text)
    {
        var str = Allocate(StringChars + text.Length * 2 + 2);
        Write(str + StringLength, (uint)text.Length);
        Write(str + StringChars, Encoding.Unicode.GetBytes(text));
        return str;
    }

    private uint List(uint[] items)
    {
        // Lists keep room for more items
        var array = Allocate(ArrayItems + items.Length * 4 + 16);
        for (var i = 0; i < items.Length; i++) Write(array + ArrayItems + i * 4, items[i]);
        return New("List", ("_items", array), ("_size", items.Length));
    }

    private uint ListEntry(uint image, uint next)
    {
        var assembly = Allocate(AssemblyImage + 4);
        Write(assembly + AssemblyImage, image);
        var entry = Allocate(8);
        Write(entry + ListData, assembly);
        Write(entry + ListNext, next);
        return entry;
    }

    private uint Name(string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name + "\0");
        var address = Allocate(bytes.Length);
        Write(address, bytes);
        return address;
    }

    private uint Word(long address)
    {
        var word = new byte[4];
        return Read(address, word, 4) ? BitConverter.ToUInt32(word) : 0;
    }

    private uint Allocate(int size)
    {
        var address = _next;
        for (var i = 0; i < size; i++) _bytes[address + i] = 0;
        _next += (uint)(size + 15) / 16 * 16 + 16;
        return address;
    }

    private void Write(long address, byte[] data)
    {
        for (var i = 0; i < data.Length; i++) _bytes[address + i] = data[i];
    }
}
