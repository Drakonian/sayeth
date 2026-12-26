using System.Text;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.GameData;
using Sayeth.Core.TTS;

namespace Sayeth.Games.NWN1;

/// <summary>
/// Reads character genders from Neverwinter Nights: creature blueprints and
/// the creatures placed in each area, from the campaigns, the bundled
/// modules, and the player's own modules.
/// </summary>
public static class AuroraCharacters
{
    private const ushort AreaType = 2023;
    private const ushort BlueprintType = 2027;

    public static bool IsGameFolder(string dir) => File.Exists(Path.Combine(dir, "data", "nwn_base.key"));

    /// <param name="userDir">The player's "Documents/Neverwinter Nights" folder.</param>
    /// <param name="language">Sayeth language code: fan translations store their own code page under the English slot.</param>
    public static IReadOnlyDictionary<string, VoiceType> Read(
        string gameDir, string? userDir, string language, CancellationToken ct = default)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var playerEncoding = Encoding.GetEncoding(WindowsCodePage.For(language));

        var characters = new List<Character>();
        ReadBaseGame(gameDir, characters, ct);
        foreach (var module in Modules(gameDir, userDir))
            IgnoreDamaged(() => ReadModule(module, characters, ct));

        var genders = new CharacterGenders();
        foreach (var c in characters)
            foreach (var encoding in Encodings(c.FirstName.EmbeddedLanguage ?? c.LastName.EmbeddedLanguage ?? 0, playerEncoding))
                AddName(c, s => s.Embedded is { } bytes ? encoding.GetString(bytes) : "", genders, whenEmbedded: true);

        foreach (var path in TextTables(gameDir, userDir))
        {
            ct.ThrowIfCancellationRequested();
            IgnoreDamaged(() =>
            {
                var tlk = File.ReadAllBytes(path);
                if (!tlk.HasSignature("TLK V3.0")) return;
                foreach (var encoding in Encodings(tlk.Int32(8), playerEncoding))
                    foreach (var c in characters)
                        AddName(c, s => s.Embedded is { } bytes ? encoding.GetString(bytes) : Text(tlk, s.TextIndex, encoding),
                            genders, whenEmbedded: false);
            });
        }
        return genders.ToVoices();
    }

    private readonly record struct LocalizedName(int TextIndex, int? EmbeddedLanguage, byte[]? Embedded)
    {
        public static readonly LocalizedName None = new(-1, null, null);
        public bool NeedsTextTable => Embedded == null && TextIndex >= 0;
    }

    private readonly record struct Character(LocalizedName FirstName, LocalizedName LastName, bool IsFemale);

    private static void AddName(Character c, Func<LocalizedName, string> text, CharacterGenders genders, bool whenEmbedded)
    {
        if (whenEmbedded == (c.FirstName.NeedsTextTable || c.LastName.NeedsTextTable)) return;
        genders.Add($"{text(c.FirstName).Trim()} {text(c.LastName).Trim()}", c.IsFemale);
    }

    private static void ReadBaseGame(string gameDir, List<Character> characters, CancellationToken ct) => IgnoreDamaged(() =>
    {
        var key = File.ReadAllBytes(Path.Combine(gameDir, "data", "nwn_base.key"));
        var blueprints = KeyArchive.ReadAll(key, 16, BlueprintType, path =>
        {
            var full = Path.Combine(gameDir, path);
            return File.Exists(full) ? OpenShared(full) : null;
        });
        foreach (var (_, data) in blueprints)
        {
            ct.ThrowIfCancellationRequested();
            IgnoreDamaged(() => ReadResource(BlueprintType, data, characters));
        }
    });

    private static IEnumerable<string> Modules(string gameDir, string? userDir) =>
        Files(Path.Combine(gameDir, "data", "nwm"), "*.nwm")
            .Concat(Files(Path.Combine(gameDir, "data", "mod"), "*.mod"))
            .Concat(userDir == null ? [] : Files(Path.Combine(userDir, "modules"), "*.mod"));

    private static IEnumerable<string> TextTables(string gameDir, string? userDir) =>
        Files(Path.Combine(gameDir, "lang"), "dialog.tlk", SearchOption.AllDirectories)
            .Concat(userDir == null ? [] : Files(Path.Combine(userDir, "override"), "dialog.tlk"));

    private static IEnumerable<string> Files(string dir, string pattern, SearchOption option = SearchOption.TopDirectoryOnly) =>
        Directory.Exists(dir) ? Directory.EnumerateFiles(dir, pattern, option) : [];

    private static void ReadModule(string path, List<Character> characters, CancellationToken ct)
    {
        using var stream = OpenShared(path);
        var header = stream.ReadAt(0, 32);
        if (header.FixedString(4, 4) != "V1.0") return;

        var count = header.Int32(16);
        var keys = stream.ReadAt(header.Int32(24), checked(count * 24));
        var locations = stream.ReadAt(header.Int32(28), checked(count * 8));
        for (var i = 0; i < count; i++)
        {
            var type = keys.UInt16(i * 24 + 20);
            if (type is not (AreaType or BlueprintType)) continue;
            ct.ThrowIfCancellationRequested();
            IgnoreDamaged(() => ReadResource(type,
                stream.ReadAt((uint)locations.Int32(i * 8), locations.Int32(i * 8 + 4)), characters));
        }
    }

    private static void ReadResource(ushort type, byte[] data, List<Character> characters)
    {
        var gff = new GffFile(data);
        var structs = type == BlueprintType ? [0] : gff.List(0, "Creature List");
        foreach (var index in structs)
        {
            var gender = gff.Byte(index, "Gender");
            if (gender is not (0 or 1)) continue;
            characters.Add(new Character(Name(gff, index, "FirstName"), Name(gff, index, "LastName"), gender == 1));
        }
    }

    private static LocalizedName Name(GffFile gff, int index, string field) =>
        gff.LocalizedString(index, field) is var (text, language, bytes)
            ? new LocalizedName(text, bytes == null ? null : language, bytes)
            : LocalizedName.None;

    private static string Text(byte[] tlk, int index, Encoding encoding)
    {
        if (index < 0 || index >= tlk.Int32(12)) return "";
        var entry = 20 + (long)index * 40;
        return encoding.GetString(tlk, tlk.Int32(16) + tlk.Int32(entry + 28), tlk.Int32(entry + 32));
    }

    private static IEnumerable<Encoding> Encodings(int language, Encoding playerEncoding)
    {
        var declared = Encoding.GetEncoding(LanguageCodePage(language));
        return language == 0 && !playerEncoding.Equals(declared) ? [declared, playerEncoding] : [declared];
    }

    private static int LanguageCodePage(int language) => language switch
    {
        5 => 1250,
        128 => 949,
        129 => 950,
        130 => 936,
        131 => 932,
        _ => 1252
    };

    private static FileStream OpenShared(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

    // One damaged file or resource must not cost the player all the others
    private static void IgnoreDamaged(Action read)
    {
        try { read(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or OverflowException or IndexOutOfRangeException) { }
    }
}
