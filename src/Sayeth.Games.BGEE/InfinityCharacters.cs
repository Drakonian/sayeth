using System.IO.Compression;
using System.Text;
using Sayeth.Core.GameData;
using Sayeth.Core.TTS;

namespace Sayeth.Games.BGEE;

/// <summary>
/// Reads an Infinity Engine EE installation: creature files hold the gender
/// and a reference to the name, and the text files tell which texts are
/// recorded. Both are read in every installed language so the game's language
/// doesn't matter.
/// </summary>
public static class InfinityCharacters
{
    private const ushort CreatureType = 0x3F1;
    private const int LongNameOffset = 0x08;
    private const int ShortNameOffset = 0x0C;
    private const int GenderOffset = 0x275;
    private const int SoundNameOffset = 2;
    private const byte Male = 1;
    private const byte Female = 2;

    public static bool IsGameFolder(string dir) =>
        File.Exists(Path.Combine(dir, "chitin.key")) && Directory.Exists(Path.Combine(dir, "lang"));

    public static (IReadOnlyDictionary<string, VoiceType> Voices, RecordedTexts Recorded) Read(
        string gameDir, CancellationToken ct = default)
    {
        var genders = new CharacterGenders();
        var recorded = new RecordedTexts();
        ReadRoot(new FolderFiles(gameDir), genders, recorded, ct);

        // Expansions such as Siege of Dragonspear are complete game folders
        // of their own, with their own archives and texts, inside a zip
        var dlcDir = Path.Combine(gameDir, "dlc");
        if (Directory.Exists(dlcDir))
        {
            foreach (var path in Directory.EnumerateFiles(dlcDir, "*.zip"))
            {
                try
                {
                    using var zip = ZipFile.OpenRead(path);
                    ReadRoot(new ZipFiles(zip), genders, recorded, ct);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException) { }
            }
        }
        return (genders.ToVoices(), recorded);
    }

    private static void ReadRoot(IGameFiles files, CharacterGenders genders, RecordedTexts recorded, CancellationToken ct)
    {
        var creatures = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var keyPath in files.List("", ".key"))
        {
            var key = files.ReadAll(keyPath);
            foreach (var (name, data) in KeyArchive.ReadAll(key, 8, CreatureType, files.Open))
            {
                ct.ThrowIfCancellationRequested();
                creatures[name] = data;
            }
        }
        // Mods replace archived creatures with loose files of the same name
        foreach (var path in files.List("override", ".cre"))
            creatures[Path.GetFileNameWithoutExtension(path)] = files.ReadAll(path);

        var characters = creatures.Values
            .Where(c => c.HasSignature("CRE V1.0") && c.Length > GenderOffset && c[GenderOffset] is Male or Female)
            .Select(c => (Names: new[] { c.Int32(LongNameOffset), c.Int32(ShortNameOffset) }.Distinct(),
                IsFemale: c[GenderOffset] == Female))
            .ToList();

        // Some languages have a second file, for a female main character
        foreach (var path in files.List("lang", ".tlk"))
        {
            ct.ThrowIfCancellationRequested();
            var texts = files.ReadAll(path);
            foreach (var (names, isFemale) in characters)
                foreach (var name in names)
                    genders.Add(Text(texts, name), isFemale);
            for (var i = 0; i < TextCount(texts); i++)
                if (texts[TextEntry(i) + SoundNameOffset] != 0 && Text(texts, i) is { } text)
                    recorded.Add(text);
        }
    }

    private static int TextCount(byte[] tlk) => tlk.HasSignature("TLK V1  ") ? tlk.Int32(10) : 0;

    private static long TextEntry(int index) => 18 + (long)index * 26;

    private static string? Text(byte[] tlk, int index)
    {
        if (index < 0 || index >= TextCount(tlk)) return null;
        var entry = TextEntry(index);
        return Encoding.UTF8.GetString(tlk, tlk.Int32(14) + tlk.Int32(entry + 18), tlk.Int32(entry + 22));
    }

    private interface IGameFiles
    {
        /// <summary>Paths below <paramref name="dir"/> ending in <paramref name="suffix"/>; for "" only top-level files.</summary>
        IEnumerable<string> List(string dir, string suffix);
        Stream? Open(string path);

        byte[] ReadAll(string path)
        {
            using var stream = Open(path) ?? throw new FileNotFoundException(null, path);
            return stream.ReadAt(0, checked((int)stream.Length));
        }
    }

    private sealed class FolderFiles(string root) : IGameFiles
    {
        public IEnumerable<string> List(string dir, string suffix)
        {
            var full = Path.Combine(root, dir);
            if (!Directory.Exists(full)) return [];
            return Directory.EnumerateFiles(full, "*", dir == "" ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
                .Where(f => f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        }

        public Stream? Open(string path)
        {
            var full = Path.Combine(root, path);
            return File.Exists(full) ? new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite) : null;
        }
    }

    private sealed class ZipFiles(ZipArchive zip) : IGameFiles
    {
        public IEnumerable<string> List(string dir, string suffix) => zip.Entries
            .Select(e => e.FullName)
            .Where(f => f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                && (dir == "" ? !f.Contains('/') : f.StartsWith(dir + "/", StringComparison.OrdinalIgnoreCase)));

        public Stream? Open(string path)
        {
            var entry = zip.Entries.FirstOrDefault(e => e.FullName.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (entry == null) return null;
            using var stream = entry.Open();
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy;
        }
    }
}
