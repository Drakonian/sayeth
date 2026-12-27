using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Sayeth.Games.Fallout;

/// <summary>
/// The games' DAT archives. Fallout 1 has big-endian directory tables at the
/// start and LZSS compression; Fallout 2 has a little-endian file table at the
/// end and zlib compression.
/// </summary>
internal static class DatArchive
{
    private const int Compressed = 0x40;
    private const int MaxFileSize = 64 * 1024 * 1024;
    private const int Fallout2Footer = 8;

    /// <summary>Reads the files whose upper-case path ("PROTO\CRITTERS\...") is accepted by <paramref name="wanted"/>.</summary>
    public static IEnumerable<(string Path, byte[] Data)> ReadFiles(Stream dat, Predicate<string> wanted) =>
        IsFallout2(dat) ? ReadFallout2(dat, wanted) : ReadFallout1(dat, wanted);

    /// <summary>A Fallout 2 archive ends with its own size.</summary>
    private static bool IsFallout2(Stream dat)
    {
        if (dat.Length < Fallout2Footer) return false;
        dat.Position = dat.Length - 4;
        return ReadUInt32LittleEndian(dat) == dat.Length;
    }

    private static IEnumerable<(string Path, byte[] Data)> ReadFallout2(Stream dat, Predicate<string> wanted)
    {
        dat.Position = dat.Length - Fallout2Footer;
        var tableSize = ReadUInt32LittleEndian(dat);
        if (tableSize > Math.Min(dat.Length - Fallout2Footer, MaxFileSize)) throw new InvalidDataException("Bad file table size");
        dat.Position = dat.Length - Fallout2Footer - tableSize;
        var table = new byte[tableSize];
        dat.ReadExactly(table);

        using var entries = new BinaryReader(new MemoryStream(table));
        var fileCount = entries.ReadUInt32();
        for (var i = 0; i < fileCount; i++)
        {
            var path = Encoding.ASCII.GetString(entries.ReadBytes(entries.ReadInt32())).ToUpperInvariant();
            var isCompressed = entries.ReadBoolean();
            var (size, storedSize, offset) = (entries.ReadInt32(), entries.ReadInt32(), entries.ReadUInt32());
            if (!wanted(path)) continue;

            var stored = ReadStored(dat, path, offset, size, storedSize);
            if (isCompressed)
            {
                var data = new byte[size];
                using var zlib = new ZLibStream(new MemoryStream(stored), CompressionMode.Decompress);
                zlib.ReadExactly(data);
                stored = data;
            }
            yield return (path, stored);
        }
    }

    private static IEnumerable<(string Path, byte[] Data)> ReadFallout1(Stream dat, Predicate<string> wanted)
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
            var data = ReadStored(dat, path, offset, size, isCompressed ? packedSize : size);
            yield return (path, isCompressed ? Decompress(data, size) : data);
        }
    }

    private static byte[] ReadStored(Stream dat, string path, uint offset, int size, int storedSize)
    {
        if (size is < 0 or > MaxFileSize || storedSize is < 0 or > MaxFileSize)
            throw new InvalidDataException($"Bad size for {path}");
        var data = new byte[storedSize];
        dat.Position = offset;
        dat.ReadExactly(data);
        return data;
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

    private static uint ReadUInt32LittleEndian(Stream stream)
    {
        Span<byte> bytes = stackalloc byte[4];
        stream.ReadExactly(bytes);
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes);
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
