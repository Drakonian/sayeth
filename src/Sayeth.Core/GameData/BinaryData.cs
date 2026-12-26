using System.Buffers.Binary;
using System.Text;

namespace Sayeth.Core.GameData;

/// <summary>Little-endian reads shared by the game file parsers; out-of-range offsets throw.</summary>
public static class BinaryData
{
    public static int Int32(this byte[] data, long offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(checked((int)offset)));

    public static ushort UInt16(this byte[] data, long offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(checked((int)offset)));

    public static bool HasSignature(this byte[] data, string signature) =>
        data.AsSpan().StartsWith(Encoding.ASCII.GetBytes(signature));

    /// <summary>A fixed-size, null-padded ASCII field.</summary>
    public static string FixedString(this byte[] data, long offset, int length)
    {
        var field = data.AsSpan(checked((int)offset), length);
        var end = field.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? field : field[..end]);
    }

    public static byte[] ReadAt(this Stream stream, long offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > stream.Length)
            throw new InvalidDataException("Offset outside the file");
        stream.Position = offset;
        var data = new byte[length];
        stream.ReadExactly(data);
        return data;
    }
}
