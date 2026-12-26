using System.Text;
using Sayeth.Core.TTS;
using Sayeth.Games.NWN1;

namespace Sayeth.Games.NWN1.Tests;

public sealed class AuroraCharactersTests : IDisposable
{
    private readonly string _game = Directory.CreateTempSubdirectory("sayeth_nwn_").FullName;
    private readonly string _user = Directory.CreateTempSubdirectory("sayeth_nwnuser_").FullName;

    static AuroraCharactersTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public void Dispose()
    {
        Directory.Delete(_game, true);
        Directory.Delete(_user, true);
    }

    private sealed record Name(int TextIndex, byte[]? Embedded = null)
    {
        public static implicit operator Name(string text) => new(-1, Encoding.ASCII.GetBytes(text));
        public static implicit operator Name(int textIndex) => new(textIndex);
    }

    /// <summary>
    /// A GFF whose root is the first creature, or, for an area, a root whose
    /// "Creature List" holds them all.
    /// </summary>
    private static byte[] Gff(bool area, params (Name First, Name Last, byte Gender)[] creatures)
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
            foreach (var (label, name) in new[] { (0, first), (1, last) })
            {
                fields.Write(12); fields.Write(label); fields.Write((int)fieldData.BaseStream.Length);
                fieldData.Write(8 + (name.Embedded == null ? 0 : 8 + name.Embedded.Length));
                fieldData.Write(name.TextIndex);
                fieldData.Write(name.Embedded == null ? 0 : 1);
                if (name.Embedded == null) continue;
                fieldData.Write(0);
                fieldData.Write(name.Embedded.Length);
                fieldData.Write(name.Embedded);
            }
            fields.Write(0); fields.Write(2); fields.Write((int)gender);
        }
        if (area) { fields.Write(15); fields.Write(3); fields.Write(0); }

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

    private static byte[] Module(params (ushort Type, byte[] Data)[] resources)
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

    private static byte[] Tlk(Encoding encoding, params string[] texts)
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

    private static void Write(byte[] data, params string[] path)
    {
        var full = Path.Combine(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }

    [Fact]
    public void Read_CollectsBlueprintsAndPlacedCreatures_FromCampaignsAndPlayerModules()
    {
        Write(Module((2027, Gff(false, ("Aribeth", "de Tylmarande", 1)))), _game, "data", "nwm", "Prelude.nwm");
        Write(Module((2023, Gff(true, ("Nasher", "", 0), ("Ophala", "", 1), ("Golem", "", 2)))), _user, "modules", "mine.mod");

        var voices = AuroraCharacters.Read(_game, _user, "en");

        Assert.Equal(3, voices.Count);
        Assert.Equal(VoiceType.Female, voices["Aribeth de Tylmarande"]);
        Assert.Equal(VoiceType.Male, voices["Nasher"]);
        Assert.Equal(VoiceType.Female, voices["Ophala"]);
    }

    [Fact]
    public void Read_FanTranslation_UsesThePlayersCodePage()
    {
        var cp1251 = Encoding.GetEncoding(1251);
        Write(Module((2027, Gff(false, (0, -1, 1))), (2027, Gff(false, (new Name(-1, cp1251.GetBytes("Нашер")), "", 0)))),
            _game, "data", "nwm", "Prelude.nwm");
        Write(Tlk(cp1251, "Арибет"), _game, "lang", "en", "data", "dialog.tlk");

        var voices = AuroraCharacters.Read(_game, null, "ru");

        Assert.Equal(VoiceType.Female, voices["Арибет"]);
        Assert.Equal(VoiceType.Male, voices["Нашер"]);
    }

    [Fact]
    public void Read_DamagedModuleOrResource_DoesNotLoseTheOthers()
    {
        var damaged = Gff(false, ("Lost", "", 1));
        BitConverter.TryWriteBytes(damaged.AsSpan(16), int.MaxValue);
        Write(Module((2027, damaged), (2027, Gff(false, ("Linu", "", 1)))), _game, "data", "nwm", "a.nwm");
        Write([1, 2, 3], _game, "data", "nwm", "b.nwm");

        Assert.Equal("Linu", Assert.Single(AuroraCharacters.Read(_game, null, "en")).Key);
    }
}
