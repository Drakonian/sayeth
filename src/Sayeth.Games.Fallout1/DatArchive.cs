using System.Buffers.Binary;
using System.Text;

namespace Sayeth.Games.Fallout1;

/// <summary>Fallout 1's DAT archive: big-endian directory tables, files stored plain or LZSS-compressed.</summary>
internal static class DatArchive
{
    private const int Compressed = 0x40;
    private const int MaxFileSize = 64 * 1024 * 1024;

    /// <summary>Reads the files whose upper-case path ("PROTO\CRITTERS\...") is accepted by <paramref name="wanted"/>.</summary>
    public static IEnumerable<(string Path, byte[] Data)> ReadFiles(Stream dat, Predicate<string> wanted)
    {
        var found = new List<(string Path, int Flags, uint Offset, int Size, int PackedSize)>();
        dat.Position = 0;
        var directoryCount = ReadInt32(dat);
        dat.Position += 12;
        var directories = new List<string>();
        for (var i = 0; i < directoryCount; i++)
            directories.Add(ReadName(dat));

        foreach (var directory in directories)
        {
            var fileCount = ReadInt32(dat);
            dat.Position += 12;
            for (var i = 0; i < fileCount; i++)
            {
                var path = $"{directory}\\{ReadName(dat)}".ToUpperInvariant();
                var (flags, offset, size, packed) = (ReadInt32(dat), (uint)ReadInt32(dat), ReadInt32(dat), ReadInt32(dat));
                if (wanted(path)) found.Add((path, flags, offset, size, packed));
            }
        }

        foreach (var (path, flags, offset, size, packedSize) in found)
        {
            var isCompressed = flags == Compressed;
            var stored = isCompressed ? packedSize : size;
            if (size is < 0 or > MaxFileSize || stored is < 0 or > MaxFileSize)
                throw new InvalidDataException($"Bad size for {path}");

            var data = new byte[stored];
            dat.Position = offset;
            dat.ReadExactly(data);
            yield return (path, isCompressed ? Decompress(data, size) : data);
        }
    }

    /// <summary>
    /// Blocks start with a signed 16-bit length: negative is that many plain
    /// bytes, positive that many LZSS bytes with a fresh 4 KB dictionary.
    /// </summary>
    internal static byte[] Decompress(ReadOnlySpan<byte> packed, int size)
    {
        var output = new byte[size];
        var written = 0;
        var pos = 0;
        Span<byte> dictionary = stackalloc byte[4096];

        while (written < size && pos < packed.Length)
        {
            int length = BinaryPrimitives.ReadInt16BigEndian(packed[pos..]);
            pos += 2;
            if (length == 0) break;
            if (length < 0)
            {
                packed.Slice(pos, -length).CopyTo(output.AsSpan(written));
                pos -= length;
                written -= length;
                continue;
            }

            dictionary.Fill((byte)' ');
            var head = 4096 - 18;
            var end = pos + length;
            while (pos < end)
            {
                var flags = packed[pos++];
                for (var bit = 0; bit < 8 && pos < end; bit++)
                {
                    if ((flags >> bit & 1) != 0)
                    {
                        dictionary[head] = output[written++] = packed[pos++];
                        head = (head + 1) & 4095;
                        continue;
                    }

                    var source = packed[pos] | (packed[pos + 1] & 0xF0) << 4;
                    var count = (packed[pos + 1] & 0x0F) + 3;
                    pos += 2;
                    for (var i = 0; i < count; i++)
                    {
                        dictionary[head] = output[written++] = dictionary[(source + i) & 4095];
                        head = (head + 1) & 4095;
                    }
                }
            }
        }
        return output;
    }

    private static int ReadInt32(Stream stream)
    {
        Span<byte> bytes = stackalloc byte[4];
        stream.ReadExactly(bytes);
        return BinaryPrimitives.ReadInt32BigEndian(bytes);
    }

    private static string ReadName(Stream stream)
    {
        var length = stream.ReadByte();
        if (length < 0) throw new EndOfStreamException();
        Span<byte> name = stackalloc byte[length];
        stream.ReadExactly(name);
        return Encoding.ASCII.GetString(name);
    }
}
