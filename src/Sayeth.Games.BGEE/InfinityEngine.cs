using System.Buffers.Binary;
using System.Text;

namespace Sayeth.Games.BGEE;

/// <summary>Finds the game's Lua state in the loaded executable.</summary>
internal static class InfinityEngine
{
    /// <summary>The Enhanced Editions are 64-bit programs that always load here.</summary>
    public const long ImageBase = 0x140000000;

    private const int HeaderBytes = 0x1000;
    private const int MaxSectionBytes = 64 << 20;

    /// <summary>
    /// Address of the pointer to the Lua state, or null in an unknown build.
    /// Only the instructions that assign the message log's variable load that
    /// pointer right before the variable's name, so they are found without
    /// knowing addresses, which differ between games and versions.
    /// </summary>
    public static long? FindLuaState(ReadMemory read)
    {
        var header = new byte[HeaderBytes];
        if (!read(ImageBase, header, header.Length)) return null;
        var code = Section(read, header, ".text");
        var constants = Section(read, header, ".rdata");
        if (code == null || constants == null) return null;

        var name = constants.Value.Bytes.AsSpan().IndexOf("\0worldMessageBoxText\0"u8);
        if (name < 0) return null;
        var nameAddress = constants.Value.Address + name + 1;

        // mov rcx, [state]; lea rdx, [name]
        ReadOnlySpan<byte> loadState = [0x48, 0x8B, 0x0D];
        ReadOnlySpan<byte> loadName = [0x48, 0x8D, 0x15];
        const int instruction = 7;
        var bytes = code.Value.Bytes.AsSpan();
        for (var at = 0; at <= bytes.Length - 2 * instruction; at++)
        {
            var next = bytes[at..].IndexOf(loadState);
            if (next < 0) return null;
            at += next;
            if (at > bytes.Length - 2 * instruction) return null;
            if (bytes[(at + instruction)..].StartsWith(loadName) && Target(at + instruction, bytes) == nameAddress)
                return Target(at, bytes);
        }
        return null;

        long Target(int at, ReadOnlySpan<byte> code2) =>
            code.Value.Address + at + instruction + BinaryPrimitives.ReadInt32LittleEndian(code2[(at + 3)..]);
    }

    private static (long Address, byte[] Bytes)? Section(ReadMemory read, byte[] header, string name)
    {
        const int sectionSize = 40;
        var pe = Int32(0x3C);
        if (pe is < 0 or > HeaderBytes - 24 || !header.AsSpan(pe).StartsWith("PE\0\0"u8)) return null;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(pe + 6));
        var first = pe + 24 + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(pe + 20));
        for (var i = 0; i < count && first + (i + 1) * sectionSize <= HeaderBytes; i++)
        {
            var section = first + i * sectionSize;
            if (Encoding.ASCII.GetString(header, section, 8).TrimEnd('\0') != name) continue;
            var size = Int32(section + 8);
            if (size is <= 0 or > MaxSectionBytes) return null;
            var bytes = new byte[size];
            var address = ImageBase + Int32(section + 12);
            return read(address, bytes, size) ? (address, bytes) : null;
        }
        return null;

        int Int32(int offset) => BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(offset));
    }
}
