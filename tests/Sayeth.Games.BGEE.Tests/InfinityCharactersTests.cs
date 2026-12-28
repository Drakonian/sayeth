using System.IO.Compression;
using System.Text;
using Sayeth.Core.TTS;
using Sayeth.Games.BGEE;

namespace Sayeth.Games.BGEE.Tests;

public sealed class InfinityCharactersTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sayeth_bg_").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private static byte[] Creature(int longName, int shortName, byte gender)
    {
        var data = new byte[0x2D4];
        "CRE V1.0"u8.CopyTo(data);
        BitConverter.TryWriteBytes(data.AsSpan(0x08), longName);
        BitConverter.TryWriteBytes(data.AsSpan(0x0C), shortName);
        data[0x275] = gender;
        return data;
    }

    private static byte[] Tlk(params string[] texts)
    {
        var strings = new MemoryStream();
        var data = new BinaryWriter(new MemoryStream());
        data.Write("TLK V1  "u8);
        data.Write((ushort)0);
        data.Write(texts.Length);
        data.Write(18 + texts.Length * 26);
        foreach (var bytes in texts.Select(Encoding.UTF8.GetBytes))
        {
            // "*" marks a text with a recording
            var isRecorded = bytes is [(byte)'*', ..];
            data.Write((ushort)0);
            data.Write(Encoding.ASCII.GetBytes((isRecorded ? "SOUND01" : "").PadRight(8, '\0')));
            data.Write(new byte[8]);
            data.Write((int)strings.Length);
            data.Write(bytes.Length);
            strings.Write(bytes);
        }
        data.Write(strings.ToArray());
        return ((MemoryStream)data.BaseStream).ToArray();
    }

    private static void WriteGame(string dir, (string Name, byte[] Data)[] creatures, params (string Language, byte[] Tlk)[] texts)
    {
        const string bifPath = "data\\Creature.bif";
        var key = new BinaryWriter(new MemoryStream());
        key.Write("KEY V1  "u8);
        key.Write(1);
        key.Write(creatures.Length);
        key.Write(24);
        key.Write(24 + 12 + bifPath.Length + 1);
        key.Write(0);
        key.Write(36);
        key.Write((ushort)(bifPath.Length + 1));
        key.Write((ushort)0);
        key.Write(Encoding.ASCII.GetBytes(bifPath + "\0"));

        var bif = new BinaryWriter(new MemoryStream());
        bif.Write("BIFFV1  "u8);
        bif.Write(creatures.Length);
        bif.Write(0);
        bif.Write(20);
        var offset = 20 + creatures.Length * 16;
        for (var i = 0; i < creatures.Length; i++)
        {
            key.Write(Encoding.ASCII.GetBytes(creatures[i].Name.PadRight(8, '\0')));
            key.Write((ushort)0x3F1);
            key.Write(i);
            bif.Write(i);
            bif.Write(offset);
            bif.Write(creatures[i].Data.Length);
            bif.Write(0x3F1);
            offset += creatures[i].Data.Length;
        }
        foreach (var (_, data) in creatures) bif.Write(data);

        Directory.CreateDirectory(Path.Combine(dir, "data"));
        File.WriteAllBytes(Path.Combine(dir, "chitin.key"), ((MemoryStream)key.BaseStream).ToArray());
        File.WriteAllBytes(Path.Combine(dir, "data", "Creature.bif"), ((MemoryStream)bif.BaseStream).ToArray());
        foreach (var (language, tlk) in texts)
        {
            var lang = Directory.CreateDirectory(Path.Combine(dir, "lang", language)).FullName;
            File.WriteAllBytes(Path.Combine(lang, "dialog.tlk"), tlk);
        }
    }

    [Fact]
    public void Read_ResolvesBothNames_InEveryLanguage()
    {
        WriteGame(_dir,
            [("IMOEN", Creature(0, 0, 2)), ("JON", Creature(1, 2, 1)), ("STATUE", Creature(3, -1, 4))],
            ("en_US", Tlk("Imoen", "Jon Irenicus", "Irenicus", "Statue")),
            ("ru_RU", Tlk("Имоен", "Джон Айреникус", "Айреникус", "Статуя")));

        Assert.True(InfinityCharacters.IsGameFolder(_dir));
        var voices = InfinityCharacters.Read(_dir).Voices;

        Assert.Equal(6, voices.Count);
        Assert.Equal(VoiceType.Female, voices["Imoen"]);
        Assert.Equal(VoiceType.Female, voices["Имоен"]);
        Assert.Equal(VoiceType.Male, voices["Irenicus"]);
        Assert.Equal(VoiceType.Male, voices["Джон Айреникус"]);
    }

    [Fact]
    public void Read_OverrideReplacesTheArchivedCreature()
    {
        WriteGame(_dir, [("NPC", Creature(0, 0, 1))], ("en_US", Tlk("Alex")));
        Directory.CreateDirectory(Path.Combine(_dir, "override"));
        File.WriteAllBytes(Path.Combine(_dir, "override", "npc.cre"), Creature(0, 0, 2));

        Assert.Equal(VoiceType.Female, InfinityCharacters.Read(_dir).Voices["Alex"]);
    }

    [Fact]
    public void Read_IncludesExpansionZips_AndSkipsDamagedOnes()
    {
        WriteGame(_dir, [("IMOEN", Creature(0, 0, 2))], ("en_US", Tlk("Imoen")));
        var expansion = Directory.CreateTempSubdirectory("sayeth_sod_").FullName;
        try
        {
            WriteGame(expansion, [("CAELAR", Creature(0, 0, 2))], ("en_US", Tlk("Caelar Argent")));
            Directory.CreateDirectory(Path.Combine(_dir, "dlc"));
            ZipFile.CreateFromDirectory(expansion, Path.Combine(_dir, "dlc", "sod-dlc.zip"));
            File.WriteAllText(Path.Combine(_dir, "dlc", "broken.zip"), "not a zip");
        }
        finally
        {
            Directory.Delete(expansion, true);
        }

        Assert.Equal(["Caelar Argent", "Imoen"], InfinityCharacters.Read(_dir).Voices.Keys.Order());
    }

    [Fact]
    public void Read_FindsTheRecordedTexts_InEveryLanguage()
    {
        WriteGame(_dir, [],
            ("en_US", Tlk("*Yes?*", "Who are you?")),
            ("uk_UA", Tlk("*Так?*", "Хто ти?")));

        var recorded = InfinityCharacters.Read(_dir).Recorded;

        Assert.True(recorded.Contains("*Yes?*"));
        Assert.True(recorded.Contains(" *Так?* "));
        Assert.False(recorded.Contains("Who are you?"));
        Assert.False(recorded.Contains(""));
    }

    [Fact]
    public void Read_FindsTheRecordedTexts_ForAFemaleMainCharacter()
    {
        WriteGame(_dir, [], ("ru_RU", Tlk("*Здорово, друг.")));
        File.WriteAllBytes(Path.Combine(_dir, "lang", "ru_RU", "dialogf.tlk"), Tlk("*Здорово, подруга."));

        var recorded = InfinityCharacters.Read(_dir).Recorded;

        Assert.True(recorded.Contains("*Здорово, друг."));
        Assert.True(recorded.Contains("*Здорово, подруга."));
    }

    [Theory]
    [InlineData("[MALE GREETING 6] Hello, friend.", "Hello, friend.")]
    [InlineData("[Annoyed]I heard. [Calmer]Go.", "I heard. Go.")]
    public void RecordedText_IsFoundWithoutTheNotesForItsActor(string text, string displayed)
    {
        var recorded = new RecordedTexts();
        recorded.Add(text);
        recorded.Add("[DRIZZT DO'URDEN 2]");

        Assert.True(recorded.Contains(displayed));
        Assert.False(recorded.Contains(""));
    }
}
