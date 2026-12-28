using System.Text;

namespace Sayeth.Games.NWN1.Tests;

/// <summary>Builds small game files in the formats of Neverwinter Nights.</summary>
internal static class GameFiles
{
    public sealed record Name(int TextIndex, byte[]? Embedded = null)
    {
        public static implicit operator Name(string text) => new(-1, Encoding.ASCII.GetBytes(text));
        public static implicit operator Name(int textIndex) => new(textIndex);
    }

    /// <summary>
    /// A GFF whose root is the first creature, or, for an area, a root whose
    /// "Creature List" holds them all.
    /// </summary>
    public static byte[] Creatures(bool area, params (Name First, Name Last, byte Gender)[] creatures)
    {
        string[] labels = ["FirstName", "LastName", "Gender", "Creature List"];
        var structs = new BinaryWriter(new MemoryStream());
        var fields = new BinaryWriter(new MemoryStream());
        var fieldData = new BinaryWriter(new MemoryStream());
        var indices = new BinaryWriter(new MemoryStream());
        var lists = new BinaryWriter(new MemoryStream());

        if (area)
        {
            structs.Write(-1); structs.Write(creatures.Length * 3); structs.Write(1);
            lists.Write(creatures.Length);
            for (var i = 1; i <= creatures.Length; i++) lists.Write(i);
        }
        for (var i = 0; i < creatures.Length; i++)
        {
            structs.Write(0); structs.Write((int)indices.BaseStream.Length); structs.Write(3);
            for (var f = 0; f < 3; f++) indices.Write(i * 3 + f);

            var (first, last, gender) = creatures[i];
            WriteText(fields, fieldData, 0, first);
            WriteText(fields, fieldData, 1, last);
            fields.Write(0); fields.Write(2); fields.Write((int)gender);
        }
        if (area) { fields.Write(15); fields.Write(3); fields.Write(0); }

        return Gff(labels, structs, fields, fieldData, indices, lists);
    }

    /// <summary>A conversation with the given lines of the character spoken to.</summary>
    public static byte[] Conversation(params Name[] lines)
    {
        var structs = new BinaryWriter(new MemoryStream());
        var fields = new BinaryWriter(new MemoryStream());
        var fieldData = new BinaryWriter(new MemoryStream());
        var lists = new BinaryWriter(new MemoryStream());

        structs.Write(-1); structs.Write(0); structs.Write(1);
        fields.Write(15); fields.Write(0); fields.Write(0);
        lists.Write(lines.Length);
        for (var i = 1; i <= lines.Length; i++)
        {
            lists.Write(i);
            structs.Write(0); structs.Write(i); structs.Write(1);
            WriteText(fields, fieldData, 1, lines[i - 1]);
        }
        return Gff(["EntryList", "Text"], structs, fields, fieldData, new BinaryWriter(new MemoryStream()), lists);
    }

    private static void WriteText(BinaryWriter fields, BinaryWriter fieldData, int label, Name text)
    {
        fields.Write(12); fields.Write(label); fields.Write((int)fieldData.BaseStream.Length);
        fieldData.Write(8 + (text.Embedded == null ? 0 : 8 + text.Embedded.Length));
        fieldData.Write(text.TextIndex);
        fieldData.Write(text.Embedded == null ? 0 : 1);
        if (text.Embedded == null) return;
        fieldData.Write(0);
        fieldData.Write(text.Embedded.Length);
        fieldData.Write(text.Embedded);
    }

    private static byte[] Gff(string[] labels, BinaryWriter structs, BinaryWriter fields,
        BinaryWriter fieldData, BinaryWriter indices, BinaryWriter lists)
    {
        var labelBytes = labels.SelectMany(l => Encoding.ASCII.GetBytes(l.PadRight(16, '\0'))).ToArray();
        var gff = new BinaryWriter(new MemoryStream());
        gff.Write("GFF V3.2"u8);
        var offset = 56;
        foreach (var (section, size) in new[] { (Bytes(structs), 12), (Bytes(fields), 12), (labelBytes, 16),
            (Bytes(fieldData), 1), (Bytes(indices), 1), (Bytes(lists), 1) })
        {
            gff.Write(offset);
            gff.Write(section.Length / size);
            offset += section.Length;
        }
        foreach (var section in new[] { Bytes(structs), Bytes(fields), labelBytes, Bytes(fieldData), Bytes(indices), Bytes(lists) })
            gff.Write(section);
        return Bytes(gff);
    }

    private static byte[] Bytes(BinaryWriter writer) => ((MemoryStream)writer.BaseStream).ToArray();

    public static byte[] Module(params (ushort Type, byte[] Data)[] resources)
    {
        var module = new BinaryWriter(new MemoryStream());
        module.Write("MOD V1.0"u8);
        module.Write(0); module.Write(0); module.Write(resources.Length);
        module.Write(160); module.Write(160); module.Write(160 + resources.Length * 24);
        module.Write(new byte[128]);
        foreach (var (type, _) in resources)
        {
            module.Write(new byte[20]);
            module.Write(type);
            module.Write((ushort)0);
        }
        var offset = 160 + resources.Length * 32;
        foreach (var (_, data) in resources)
        {
            module.Write(offset); module.Write(data.Length);
            offset += data.Length;
        }
        foreach (var (_, data) in resources) module.Write(data);
        return Bytes(module);
    }

    public static byte[] Tlk(Encoding encoding, params string[] texts)
    {
        var strings = new MemoryStream();
        var tlk = new BinaryWriter(new MemoryStream());
        tlk.Write("TLK V3.0"u8);
        tlk.Write(0); tlk.Write(texts.Length); tlk.Write(20 + texts.Length * 40);
        foreach (var bytes in texts.Select(encoding.GetBytes))
        {
            tlk.Write(new byte[28]);
            tlk.Write((int)strings.Length); tlk.Write(bytes.Length); tlk.Write(0f);
            strings.Write(bytes);
        }
        tlk.Write(strings.ToArray());
        return Bytes(tlk);
    }

    public static void Write(byte[] data, params string[] path)
    {
        var full = Path.Combine(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }
}
