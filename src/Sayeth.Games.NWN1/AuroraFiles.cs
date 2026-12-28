using System.Text;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.GameData;

namespace Sayeth.Games.NWN1;

/// <summary>A text stored in a resource itself, or as an index into the text table of each language.</summary>
internal readonly record struct LocalizedText(int TextIndex, int? EmbeddedLanguage, byte[]? Embedded)
{
    public static readonly LocalizedText None = new(-1, null, null);
    public bool NeedsTextTable => Embedded == null && TextIndex >= 0;

    public static LocalizedText Read(GffFile gff, int structIndex, string field) =>
        gff.LocalizedString(structIndex, field) is var (text, language, bytes)
            ? new LocalizedText(text, bytes == null ? null : language, bytes)
            : None;
}

/// <summary>One language's texts, read in one code page.</summary>
internal readonly record struct TextTable(byte[] Tlk, Encoding Encoding)
{
    public string Text(int index)
    {
        if (index < 0 || index >= Tlk.Int32(12)) return "";
        var entry = 20 + (long)index * 40;
        return Encoding.GetString(Tlk, Tlk.Int32(16) + Tlk.Int32(entry + 28), Tlk.Int32(entry + 32));
    }

    public string Text(LocalizedText text) =>
        text.Embedded is { } bytes ? Encoding.GetString(bytes) : Text(text.TextIndex);
}

/// <summary>
/// The archives and text tables of Neverwinter Nights: the base game, the campaigns,
/// the bundled modules and the player's own.
/// </summary>
internal static class AuroraFiles
{
    public static IEnumerable<string> Modules(string gameDir, string? userDir) =>
        Files(Path.Combine(gameDir, "data", "nwm"), "*.nwm")
            .Concat(Files(Path.Combine(gameDir, "data", "mod"), "*.mod"))
            .Concat(userDir == null ? [] : Files(Path.Combine(userDir, "modules"), "*.mod"));

    public static IEnumerable<string> Haks(string gameDir, string? userDir) =>
        Files(Path.Combine(gameDir, "data", "hk"), "*.hak")
            .Concat(userDir == null ? [] : Files(Path.Combine(userDir, "hak"), "*.hak"));

    public static void ReadBaseGame(string gameDir, ushort type, Action<byte[]> read, CancellationToken ct) => IgnoreDamaged(() =>
    {
        var key = File.ReadAllBytes(Path.Combine(gameDir, "data", "nwn_base.key"));
        var resources = KeyArchive.ReadAll(key, 16, type, path =>
        {
            var full = Path.Combine(gameDir, path);
            return File.Exists(full) ? OpenShared(full) : null;
        });
        foreach (var (_, data) in resources)
        {
            ct.ThrowIfCancellationRequested();
            IgnoreDamaged(() => read(data));
        }
    });

    /// <summary>Reads the resources of the given types from a module or a hak.</summary>
    public static void ReadArchive(string path, ushort[] types, Action<ushort, byte[]> read, CancellationToken ct) => IgnoreDamaged(() =>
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
            if (!types.Contains(type)) continue;
            ct.ThrowIfCancellationRequested();
            IgnoreDamaged(() => read(type,
                stream.ReadAt((uint)locations.Int32(i * 8), locations.Int32(i * 8 + 4))));
        }
    });

    /// <param name="language">Sayeth language code: fan translations store their own code page under the English slot.</param>
    /// <param name="fileName">dialog.tlk, or dialogf.tlk for the wording used with a female player character.</param>
    public static void ReadTextTables(
        string gameDir, string? userDir, string language, string fileName, Action<TextTable> read, CancellationToken ct)
    {
        var paths = Files(Path.Combine(gameDir, "lang"), fileName, SearchOption.AllDirectories)
            .Concat(userDir == null ? [] : Files(Path.Combine(userDir, "override"), fileName));
        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            IgnoreDamaged(() =>
            {
                var tlk = File.ReadAllBytes(path);
                if (!tlk.HasSignature("TLK V3.0")) return;
                foreach (var encoding in Encodings(tlk.Int32(8), language))
                    read(new TextTable(tlk, encoding));
            });
        }
    }

    public static IEnumerable<Encoding> Encodings(int textLanguage, string playerLanguage)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var player = Encoding.GetEncoding(WindowsCodePage.For(playerLanguage));
        var declared = Encoding.GetEncoding(LanguageCodePage(textLanguage));
        return textLanguage == 0 && !player.Equals(declared) ? [declared, player] : [declared];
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

    private static IEnumerable<string> Files(string dir, string pattern, SearchOption option = SearchOption.TopDirectoryOnly) =>
        Directory.Exists(dir) ? Directory.EnumerateFiles(dir, pattern, option) : [];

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
