namespace Sayeth.Games.NWN1;

/// <summary>
/// The names of the player's own characters, from saved games and character
/// files. The log gives a reply the player picked under the character's name,
/// just like the speech of others.
/// </summary>
/// <param name="userDir">The player's "Documents/Neverwinter Nights" folder.</param>
/// <param name="language">Sayeth language code of the game's text.</param>
/// <param name="decodeLog">Reads a name the way it is read from the log.</param>
public sealed class PlayerCharacters(string userDir, string language, Func<byte[], string> decodeLog)
{
    private static readonly EnumerationOptions SaveFolders = new() { RecurseSubdirectories = true, MaxRecursionDepth = 1 };

    private readonly Dictionary<string, (DateTime Written, HashSet<string> Names)> _files = new();

    /// <summary>Looks at the folders each time: a character can be made or saved while Sayeth is running.</summary>
    public bool Contains(string name)
    {
        var found = false;
        foreach (var folder in new[] { "saves", "localvault" })
            AuroraFiles.IgnoreDamaged(() =>
            {
                var directory = new DirectoryInfo(Path.Combine(userDir, folder));
                if (directory.Exists)
                    found |= directory.EnumerateFiles("*.bic", SaveFolders).Any(file => Names(file).Contains(name));
            });
        return found;
    }

    private HashSet<string> Names(FileInfo file)
    {
        if (_files.TryGetValue(file.FullName, out var known) && known.Written == file.LastWriteTimeUtc)
            return known.Names;

        var names = new HashSet<string>(StringComparer.Ordinal);
        AuroraFiles.IgnoreDamaged(() =>
        {
            var gff = new GffFile(File.ReadAllBytes(file.FullName));
            var first = LocalizedText.Read(gff, 0, "FirstName");
            var last = LocalizedText.Read(gff, 0, "LastName");
            var decoders = AuroraFiles.Encodings(first.EmbeddedLanguage ?? 0, language)
                .Select(e => (Func<byte[], string>)e.GetString)
                .Append(decodeLog);
            foreach (var decode in decoders)
                if ($"{decode(first.Embedded ?? []).Trim()} {decode(last.Embedded ?? []).Trim()}".Trim() is { Length: > 0 } name)
                    names.Add(name);
            _files[file.FullName] = (file.LastWriteTimeUtc, names);
        });
        return names;
    }
}
