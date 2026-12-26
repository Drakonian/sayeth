using System.Text;
using static Sayeth.Games.Morrowind.MorrowindMemory;

namespace Sayeth.Games.Morrowind.Tests;

/// <summary>A sparse copy of the game's memory, laid out as MWSE documents it.</summary>
internal sealed class GameMemory
{
    public const short DialogId = -230;

    private readonly Dictionary<uint, byte> _bytes = [];
    private uint _next = 0x05000000;

    static GameMemory() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public GameMemory()
    {
        Nil = Allocate(0x1C);
        Write(PropertyTreeNil, Nil);
        Write(DialogMenuId, DialogId);
    }

    public uint Nil { get; }

    public MorrowindDialogReader Reader(int codePage = 1252) =>
        new(new MorrowindMemory(Read, Encoding.GetEncoding(codePage)));

    public bool Read(uint address, byte[] buffer, int size)
    {
        for (var i = 0; i < size; i++)
            if (!_bytes.TryGetValue(address + (uint)i, out buffer[i])) return false;
        return true;
    }

    public uint Allocate(int size)
    {
        var address = _next;
        for (var i = 0; i < size; i++) _bytes[address + (uint)i] = 0;
        _next += (uint)size + 16;
        return address;
    }

    public void Write(uint address, byte[] data)
    {
        for (var i = 0; i < data.Length; i++) _bytes[address + (uint)i] = data[i];
    }

    public void Write(uint address, uint value) => Write(address, BitConverter.GetBytes(value));
    public void Write(uint address, short value) => Write(address, BitConverter.GetBytes(value));

    public uint Text(string text, int codePage = 1252)
    {
        var bytes = Encoding.GetEncoding(codePage).GetBytes(text);
        var address = Allocate(bytes.Length + 1);
        Write(address, bytes);
        return address;
    }

    public uint Object(string tag, int size)
    {
        var address = Allocate(size);
        Write(address + ObjectTag, Encoding.ASCII.GetBytes(tag));
        return address;
    }

    public uint Record(string tag, string name, int size = 0x100)
    {
        var record = Object(tag, size);
        Write(record + RecordName, Encoding.ASCII.GetBytes(name));
        return record;
    }

    /// <summary>The record of an NPC, as defined in the game's data files.</summary>
    public uint Npc(bool female, string name = "Someone", uint race = 0, uint npcClass = 0, uint faction = 0, sbyte rank = -1)
    {
        var npc = Object("NPC_", 0xF0);
        Write(npc + ActorFlags, BaseRecordFlag | 0x10 | (female ? FemaleFlag : 0));
        Write(npc + NpcName, Text(name));
        Write(npc + NpcRace, race);
        Write(npc + NpcClass, npcClass);
        Write(npc + NpcFaction, faction);
        Write(npc + NpcFactionRank, [(byte)rank]);
        return npc;
    }

    /// <summary>The chain the game builds for an NPC placed in the world; returns its mobile actor.</summary>
    public uint Placed(uint npc, string mobileTag = "MACH")
    {
        var copy = Object("NPC_", 0x78);
        Read(npc + ActorFlags, _flags, 4);
        Write(copy + ActorFlags, BitConverter.ToUInt32(_flags) & ~BaseRecordFlag);
        Write(copy + CopyBaseNpc, npc);
        return MobileOf(copy, mobileTag);
    }

    private readonly byte[] _flags = new byte[4];

    public uint MobileOf(uint baseObject, string mobileTag = "MACH")
    {
        var reference = Object("REFR", 0x50);
        Write(reference + ReferenceBaseObject, baseObject);
        var mobile = Object(mobileTag, 0x80);
        Write(mobile + MobileReference, reference);
        return mobile;
    }

    public void SetPlayer(uint npc)
    {
        var processes = Allocate(0x10);
        Write(processes, Placed(npc, "MACP"));
        var mobs = Allocate(0x40);
        Write(mobs + MobManagerProcessManager, processes);
        var world = Allocate(0x80);
        Write(world + WorldMobManager, mobs);
        Write(WorldController, world);
    }

    public uint Element(short id, string name, string? text, (byte Type, uint Value)[] properties, params uint[] children)
    {
        var element = Allocate(0x184);
        Write(element + ElementId, id);
        Write(element + ElementName, Text(name));
        if (text != null) Write(element + ElementText, Text(text));
        SetChildren(element, children);

        var head = Allocate(0x1C);
        Write(element + ElementProperties + TreeHead, head);
        var parent = Nil;
        foreach (var (type, value) in properties)
        {
            var node = Allocate(0x1C);
            Write(node + NodeLeft, parent);
            Write(node + NodeRight, Nil);
            Write(node + NodeValue, value);
            Write(node + NodeValueType, [type, 0x80, 0xAB, 0xCD]);
            parent = node;
        }
        Write(head + NodeParent, parent);
        return element;
    }

    public void SetChildren(uint element, params uint[] children)
    {
        var list = Allocate(children.Length * 4 + 4);
        for (var i = 0; i < children.Length; i++) Write(list + (uint)i * 4, children[i]);
        Write(element + ElementChildren + VectorFirst, list);
        Write(element + ElementChildren + VectorEnd, list + (uint)children.Length * 4);
    }

    public uint Reply(string text) => Element(-243, "MenuDialog_hyper", text, []);
    public uint Header(string text) => Element(-242, "MenuDialog_header", text, []);

    /// <summary>Opens a dialogue window and returns it with the pane its replies are added to.</summary>
    public (uint Window, uint Pane) OpenDialog(string speakerName, uint speaker, params uint[] entries)
    {
        var pane = Element(-1155, "PartScrollPane_pane", null, [], entries);
        var window = Element(DialogId, "MenuDialog", speakerName, [(PointerProperty, speaker)],
            Element(-1156, "PartScrollPane_outer_frame", null, [], pane));
        Open(window);
        return (window, pane);
    }

    public void Open(params uint[] menus) => Write(MainMenuRoot, Element(1, "root", null, [], menus));
}
