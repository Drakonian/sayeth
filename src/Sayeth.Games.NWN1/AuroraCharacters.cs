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
    /// <param name="language">Sayeth language code of the game's text.</param>
    public static IReadOnlyDictionary<string, VoiceType> Read(
        string gameDir, string? userDir, string language, CancellationToken ct = default)
    {
        var characters = new List<Character>();
        AuroraFiles.ReadBaseGame(gameDir, BlueprintType, data => ReadResource(BlueprintType, data, characters), ct);
        foreach (var module in AuroraFiles.Modules(gameDir, userDir))
            AuroraFiles.ReadArchive(module, [AreaType, BlueprintType], (type, data) => ReadResource(type, data, characters), ct);

        var genders = new CharacterGenders();
        foreach (var c in characters)
            foreach (var encoding in AuroraFiles.Encodings(c.FirstName.EmbeddedLanguage ?? c.LastName.EmbeddedLanguage ?? 0, language))
                AddName(c, s => s.Embedded is { } bytes ? encoding.GetString(bytes) : "", genders, whenEmbedded: true);

        AuroraFiles.ReadTextTables(gameDir, userDir, language, "dialog.tlk", table =>
        {
            foreach (var c in characters)
                AddName(c, table.Text, genders, whenEmbedded: false);
        }, ct);
        return genders.ToVoices();
    }

    private readonly record struct Character(LocalizedText FirstName, LocalizedText LastName, bool IsFemale);

    private static void AddName(Character c, Func<LocalizedText, string> text, CharacterGenders genders, bool whenEmbedded)
    {
        if (whenEmbedded == (c.FirstName.NeedsTextTable || c.LastName.NeedsTextTable)) return;
        genders.Add($"{text(c.FirstName).Trim()} {text(c.LastName).Trim()}", c.IsFemale);
    }

    private static void ReadResource(ushort type, byte[] data, List<Character> characters)
    {
        var gff = new GffFile(data);
        var structs = type == BlueprintType ? [0] : gff.List(0, "Creature List");
        foreach (var index in structs)
        {
            var gender = gff.Byte(index, "Gender");
            if (gender is not (0 or 1)) continue;
            characters.Add(new Character(
                LocalizedText.Read(gff, index, "FirstName"), LocalizedText.Read(gff, index, "LastName"), gender == 1));
        }
    }
}
