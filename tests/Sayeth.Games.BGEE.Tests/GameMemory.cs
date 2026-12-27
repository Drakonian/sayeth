using System.Buffers.Binary;
using System.Text;

namespace Sayeth.Games.BGEE.Tests;

/// <summary>A miniature of the game's memory: its interface variables and one dialogue partner.</summary>
internal sealed class GameMemory
{
    public const long LuaStateAddress = 0x10_0000;

    private const long Globals = 0x4000;
    private const long LogTable = 0x5000;
    private const long Engine = 0x6000;
    private const long Screen = 0x8000;
    private const long Dialog = 0xA000;
    private const long Creature = 0xC000;
    private const int NodeSize = 40;

    private readonly byte[] _bytes = new byte[0x40_0000];
    private readonly Dictionary<string, long> _shortTexts = [];
    private readonly List<long> _log = [];
    private long _next = 0x20_0000;

    public GameMemory()
    {
        Write(LuaStateAddress, 0x1000);
        Write(0x1000 + 0x18, 0x2000);
        Write(0x2000 + 0x40, 0x3000);
        Write(0x3000 + 0x10, 0x3100);
        Write(0x3100 + 0x10, Globals);
        LayOutGlobals(["other", "combatLog", "worldNPCDialogText"], countLog2: 2);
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

    public void SetDialogue(string text) => SetGlobal("worldNPCDialogText", Text(text), 0x44);

    public void SetTalker(string name, byte gender, int id = 0x0002_0007, int? actualId = null)
    {
        Write(LuaStateAddress - 0x3C8, Engine);
        Write(Engine + 0x1110, Screen);
        Write(Screen + 0x7E8, Dialog);
        Write32(Dialog + 0x4C, id);
        Write(LuaStateAddress + 0x28000 + (id >> 16) * 16 + 8, Creature);
        _bytes[Creature + 0x08] = 0x31;
        _bytes[Creature + 0x46] = gender;
        Write32(Creature + 0x48, actualId ?? id);
        var text = Allocate(64);
        Encoding.UTF8.GetBytes(name).CopyTo(_bytes, (int)text);
        Write(Creature + 0x3928, text);
    }

    private void StoreLog()
    {
        var array = Allocate((_log.Count + 1) * 16);
        for (var i = 0; i < _log.Count; i++)
        {
            Write(array + i * 16, _log[i]);
            Write32(array + i * 16 + 8, 0x54);
        }
        Write32(LogTable + 0x0C, _log.Count + 1);
        Write(LogTable + 0x10, array);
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
