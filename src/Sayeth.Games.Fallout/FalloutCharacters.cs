using System.Buffers.Binary;
using Sayeth.Core.TTS;

namespace Sayeth.Games.Fallout;

/// <summary>Reads the gender of every character type (critter prototype) from the game's files.</summary>
public static class FalloutCharacters
{
    private const int CritterType = 1;
    private const int GenderOffset = 0xB8;

    public static bool IsGameFolder(string dir) => File.Exists(Path.Combine(dir, "master.dat"));

    public static bool IsCritter(int prototypeId) => prototypeId >> 24 == CritterType;

    public static IReadOnlyDictionary<int, VoiceType> Read(string gameDir, CancellationToken ct = default)
    {
        var voices = new Dictionary<int, VoiceType>();
        // Fallout 2 patches come as archives of their own, patch000.dat and up
        foreach (var archive in Directory.EnumerateFiles(gameDir, "patch*.dat").Order().Prepend(Path.Combine(gameDir, "master.dat")))
        {
            using var dat = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            foreach (var (_, prototype) in DatArchive.ReadFiles(dat, IsPrototype))
            {
                ct.ThrowIfCancellationRequested();
                Add(prototype, voices);
            }
        }

        // Mods and patches replace archived files with loose ones
        var loose = Path.Combine(gameDir, "data", "proto", "critters");
        if (Directory.Exists(loose))
            foreach (var path in Directory.EnumerateFiles(loose, "*.pro"))
                Add(File.ReadAllBytes(path), voices);
        return voices;
    }

    private static bool IsPrototype(string path) =>
        path.StartsWith(@"PROTO\CRITTERS\", StringComparison.Ordinal) && path.EndsWith(".PRO", StringComparison.Ordinal);

    private static void Add(ReadOnlySpan<byte> prototype, Dictionary<int, VoiceType> voices)
    {
        if (prototype.Length < GenderOffset + 4) return;
        var id = BinaryPrimitives.ReadInt32BigEndian(prototype);
        if (!IsCritter(id)) return;
        var isFemale = BinaryPrimitives.ReadInt32BigEndian(prototype[GenderOffset..]) == 1;
        voices[id] = isFemale ? VoiceType.Female : VoiceType.Male;
    }
}
