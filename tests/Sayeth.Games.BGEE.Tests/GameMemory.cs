using System.Buffers.Binary;
using System.Text;

namespace Sayeth.Games.BGEE.Tests;

/// <summary>A miniature of the game's memory: its interface variables and one dialogue partner.</summary>
internal sealed class GameMemory
{
    public const long LuaStateAddress = 0x10_0000;

    private const long Globals = 0x4000;
    private const long LogTable = 0x5000;
    private const long ConversationTable = 0x5100;
    private const long Engine = 0x6000;
    private const long Screen = 0x8000;
    private const long Dialog = 0xA000;
    private const long Creature = 0xC000;
    private const int NodeSize = 40;

    private readonly byte[] _bytes = new byte[0x40_0000];
    private readonly Dictionary<string, long> _shortTexts = [];
    private readonly List<long> _log = [];
    private readonly List<long> _conversation = [];
    private long _next = 0x20_0000;

    public GameMemory()
    {
        Write(LuaStateAddress, 0x1000);
        Write(0x1000 + 0x18, 0x2000);
        Write(0x2000 + 0x40, 0x3000);
        Write(0x3000 + 0x10, 0x3100);
        Write(0x3100 + 0x10, Globals);
        LayOutGlobals(["other", "combatLog", "worldNPCDialogText", "dialogTable"], countLog2: 2);
        SetGlobal("dialogTable", ConversationTable, 0x45);
        SetLog();
        SetDialogue("");
    }

    public int Reads { get; private set; }

    /// <summary>Runs before each read, to change memory while it is being read.</summary>
    public Action? OnRead { get; set; }

    public bool Read(long address, byte[] buffer, int size)
    {
        Reads++;
        OnRead?.Invoke();
        if (address < 0 || address + size > _bytes.Length) return false;
        _bytes.AsSpan((int)address, size).CopyTo(buffer);
        return true;
    }

    public InfinityDialogReader Reader() => new(Read, LuaStateAddress);

    /// <summary>Stores the globals anew, as Lua does when their number grows.</summary>
    public void LayOutGlobals(string[] names, int countLog2)
    {
        var nodes = Allocate((1 << countLog2) * NodeSize);
        for (var i = 0; i < names.Length; i++)
        {
            Write(nodes + i * NodeSize + 16, Text(names[i]));
            Write32(nodes + i * NodeSize + 24, 0x44);
        }
        _bytes[Globals + 0x0B] = (byte)countLog2;
        Write(Globals + 0x18, nodes);
        SetGlobal("combatLog", LogTable, 0x45);
    }

    public void AddLog(params string[] lines)
    {
        _log.AddRange(lines.Select(Text));
        StoreLog();
    }

    public void SetLog(params string[] lines)
    {
        _log.Clear();
        AddLog(lines);
    }

    public void RemoveLog(int index)
    {
        _log.RemoveAt(index);
        StoreLog();
    }

    /// <summary>Adds a line to Planescape's conversation.</summary>
    /// <param name="number">Set for a reply the player can choose.</param>
    public void AddConversation(string text, int? number = null)
    {
        const int nodeCountLog2 = 1;
        var entry = Allocate(64);
        var nodes = Allocate((1 << nodeCountLog2) * NodeSize);
        _bytes[entry + 0x0B] = nodeCountLog2;
        Write(entry + 0x18, nodes);
        Field(nodes, "marker", number ?? 0, number == null ? 0 : 3);
        Field(nodes + NodeSize, "text", Text(text), 0x54);
        _conversation.Add(entry);
        StoreList(ConversationTable, _conversation, 0x45);

        void Field(long node, string name, long value, int type)
        {
            Write(node, value);
            Write32(node + 8, type);
            Write(node + 16, Text(name));
            Write32(node + 24, 0x44);
        }
    }

    public void RemoveConversation(int index, int count)
    {
        _conversation.RemoveRange(index, count);
        StoreList(ConversationTable, _conversation, 0x45);
    }

    public void SetDialogue(string text) => SetGlobal("worldNPCDialogText", Text(text), 0x44);

    public void SetTalker(
        string name, byte gender, int id = 0x0002_0007, int? actualId = null, InfinitySpeaker.Layout? layout = null)
    {
        layout ??= InfinitySpeaker.Layout.BaldursGate;
        Write(LuaStateAddress + layout.Engine, Engine);
        Write(Engine + layout.WorldScreen, Screen);
        Write(Screen + layout.CurrentDialog, Dialog);
        Write32(Dialog + 0x4C, id);
        Write(LuaStateAddress + layout.Objects + (id >> 16) * 16 + 8, Creature);
        _bytes[Creature + 0x08] = 0x31;
        _bytes[Creature + 0x46] = gender;
        Write32(Creature + 0x48, actualId ?? id);
        var text = Allocate(64);
        Encoding.UTF8.GetBytes(name).CopyTo(_bytes, (int)text);
        Write(Creature + layout.CreatureName, text);
    }

    private void StoreLog() => StoreList(LogTable, _log, 0x54);

    private void StoreList(long table, List<long> items, int type)
    {
        var array = Allocate((items.Count + 1) * 16);
        for (var i = 0; i < items.Count; i++)
        {
            Write(array + i * 16, items[i]);
            Write32(array + i * 16 + 8, type);
        }
        Write32(table + 0x0C, items.Count + 1);
        Write(table + 0x10, array);
    }

    private void SetGlobal(string name, long value, int type)
    {
        var nodes = BinaryPrimitives.ReadInt64LittleEndian(_bytes.AsSpan((int)Globals + 0x18));
        var key = Text(name);
        for (var node = nodes; ; node += NodeSize)
        {
            if (BinaryPrimitives.ReadInt64LittleEndian(_bytes.AsSpan((int)node + 16)) != key) continue;
            Write(node, value);
            Write32(node + 8, type);
            return;
        }
    }

    /// <summary>Lua keeps one copy of each text up to 40 bytes, and a new one of each longer text.</summary>
    private long Text(string text)
    {
        if (_shortTexts.TryGetValue(text, out var known)) return known;
        var bytes = Encoding.UTF8.GetBytes(text);
        var address = Allocate(24 + bytes.Length);
        Write(address + 16, bytes.Length);
        bytes.CopyTo(_bytes, (int)address + 24);
        if (bytes.Length <= 40) _shortTexts[text] = address;
        return address;
    }

    private long Allocate(int size)
    {
        var address = _next;
        _next += (size + 15) & ~15;
        return address;
    }

    private void Write(long address, long value) =>
        BinaryPrimitives.WriteInt64LittleEndian(_bytes.AsSpan((int)address), value);

    private void Write32(long address, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan((int)address), value);
}
