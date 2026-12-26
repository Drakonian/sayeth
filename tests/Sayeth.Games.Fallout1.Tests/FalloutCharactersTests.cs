using System.Buffers.Binary;
using System.Text;
using Sayeth.Core.TTS;
using Sayeth.Games.Fallout1;

namespace Sayeth.Games.Fallout1.Tests;

public sealed class FalloutCharactersTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sayeth_fallout_").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private static byte[] BigEndian(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Prototype(int id, bool female)
    {
        var data = new byte[0x19C];
        BigEndian(id).CopyTo(data, 0);
        BigEndian(female ? 1 : 0).CopyTo(data, 0xB8);
        return data;
    }

    private static byte[] StoredBlock(byte[] data)
    {
        var block = new byte[data.Length + 2];
        BinaryPrimitives.WriteInt16BigEndian(block, (short)-data.Length);
        data.CopyTo(block, 2);
        return block;
    }

    private void WriteDat(params (string Directory, string Name, byte[] Data, bool Compressed)[] files)
    {
        var groups = files.GroupBy(f => f.Directory).ToList();
        var tableSize = 16 + groups.Sum(g => 1 + g.Key.Length + 16 + g.Sum(f => 1 + f.Name.Length + 16));
        using var dat = File.Create(Path.Combine(_dir, "master.dat"));
        var body = new MemoryStream();

        void WriteName(string name)
        {
            dat.WriteByte((byte)name.Length);
            dat.Write(Encoding.ASCII.GetBytes(name));
        }

        dat.Write(BigEndian(groups.Count));
        dat.Write(new byte[12]);
        foreach (var group in groups) WriteName(group.Key);
        foreach (var group in groups)
        {
            dat.Write(BigEndian(group.Count()));
            dat.Write(new byte[12]);
            foreach (var file in group)
            {
                var stored = file.Compressed ? StoredBlock(file.Data) : file.Data;
                WriteName(file.Name);
                dat.Write(BigEndian(file.Compressed ? 0x40 : 0x20));
                dat.Write(BigEndian(tableSize + (int)body.Length));
                dat.Write(BigEndian(file.Data.Length));
                dat.Write(BigEndian(file.Compressed ? stored.Length : 0));
                body.Write(stored);
            }
        }
        dat.Write(body.ToArray());
    }

    [Fact]
    public void Read_FindsCritterPrototypes_PlainAndCompressed()
    {
        WriteDat(
            (@"TEXT\ENGLISH", "OTHER.MSG", [1, 2, 3], false),
            (@"PROTO\CRITTERS", "00000001.pro", Prototype(0x01000001, female: true), true),
            (@"PROTO\CRITTERS", "00000002.pro", Prototype(0x01000002, female: false), false),
            (@"PROTO\CRITTERS", "CRITTERS.LST", new byte[500], false));

        Assert.True(FalloutCharacters.IsGameFolder(_dir));
        var voices = FalloutCharacters.Read(_dir);

        Assert.Equal(2, voices.Count);
        Assert.Equal(VoiceType.Female, voices[0x01000001]);
        Assert.Equal(VoiceType.Male, voices[0x01000002]);
    }

    [Fact]
    public void Read_LooseFileReplacesTheArchivedOne()
    {
        WriteDat((@"PROTO\CRITTERS", "00000001.pro", Prototype(0x01000001, female: false), true));
        var loose = Directory.CreateDirectory(Path.Combine(_dir, "data", "proto", "critters")).FullName;
        File.WriteAllBytes(Path.Combine(loose, "00000001.pro"), Prototype(0x01000001, female: true));

        Assert.Equal(VoiceType.Female, FalloutCharacters.Read(_dir)[0x01000001]);
    }

    [Fact]
    public void Decompress_ExpandsReferencesIntoTheDictionary()
    {
        // Flags 0b0111: "abc" as literals, then 6 bytes from where they were
        // stored (4078), overlapping the copy itself
        byte[] packed = [0, 6, 0b0111, (byte)'a', (byte)'b', (byte)'c', 4078 & 0xFF, (4078 >> 4 & 0xF0) | 3];

        Assert.Equal("abcabcabc", Encoding.ASCII.GetString(DatArchive.Decompress(packed, 9)));
    }
}
