using System.Text;
using System.Text.RegularExpressions;

namespace Sayeth.Games.NWN1;

public enum ChatLogState { On, Off, NoSettingsFile }

/// <summary>
/// The game's own setting that writes the chat window, and with it every dialog line,
/// to the log. It is off by default, and without it there is nothing to read.
/// </summary>
public static partial class Nwn1ChatLog
{
    private const string Table = "game.log.chat.all";
    private const string Setting = Table + ".enabled";

    // One char per byte: whatever else the file holds is written back unchanged
    private static readonly Encoding RawBytes = Encoding.Latin1;

    private sealed record Entry(int Line, string Path, bool IsTable);

    public static ChatLogState GetState(string logFolder)
    {
        var path = GetSettingsPath(logFolder);
        if (!File.Exists(path)) return ChatLogState.NoSettingsFile;
        return IsOn(RawBytes.GetString(File.ReadAllBytes(path))) ? ChatLogState.On : ChatLogState.Off;
    }

    /// <summary>The game must be closed: it saves its settings on exit and would undo the change.</summary>
    public static void TurnOn(string logFolder)
    {
        var path = GetSettingsPath(logFolder);
        var edited = path + ".sayeth-new";
        try
        {
            File.WriteAllBytes(edited, RawBytes.GetBytes(WithLogOn(RawBytes.GetString(File.ReadAllBytes(path)))));
            File.Replace(edited, path, path + ".sayeth-backup");
        }
        finally
        {
            File.Delete(edited);
        }
    }

    internal static bool IsOn(string toml)
    {
        var lines = toml.Split('\n');
        return ReadEntries(lines).Any(e => e is { IsTable: false, Path: Setting }
            && ValuePattern().Match(lines[e.Line]).Groups["value"].Value == "true");
    }

    internal static string WithLogOn(string toml)
    {
        var lineEnd = toml.Contains("\r\n") ? "\r" : "";
        var lines = toml.Split('\n').ToList();

        // Guides, ours included, used to say "game.log.chat.all = true". The game doesn't
        // know it, and beside the table of the same name it makes the file invalid
        foreach (var wrong in ReadEntries(lines).Where(e => e is { IsTable: false, Path: Table }).Reverse().ToList())
            lines.RemoveAt(wrong.Line);

        var entries = ReadEntries(lines).ToList();
        if (entries.FirstOrDefault(e => e is { IsTable: false, Path: Setting }) is { } setting)
        {
            lines[setting.Line] = ValuePattern().Replace(lines[setting.Line], "${key}true${rest}");
        }
        else if (entries.FirstOrDefault(e => e is { IsTable: true, Path: Table }) is { } table)
        {
            lines.Insert(table.Line + 1, "enabled = true" + lineEnd);
        }
        else
        {
            if (lines[^1].Trim().Length > 0) lines[^1] += lineEnd;
            else lines.RemoveAt(lines.Count - 1);
            lines.AddRange([$"[{Table}]{lineEnd}", $"enabled = true{lineEnd}", ""]);
        }
        return string.Join('\n', lines);
    }

    private static string GetSettingsPath(string logFolder) =>
        Path.GetFullPath(Path.Combine(logFolder, "..", "settings.tml"));

    private static IEnumerable<Entry> ReadEntries(IReadOnlyList<string> lines)
    {
        var table = "";
        for (var i = 0; i < lines.Count; i++)
        {
            if (TablePattern().Match(lines[i]) is { Success: true } header)
            {
                table = Normalize(header.Groups["path"].Value);
                yield return new Entry(i, table, IsTable: true);
            }
            else if (ValuePattern().Match(lines[i]) is { Success: true } value)
            {
                var key = Normalize(value.Groups["path"].Value);
                yield return new Entry(i, table.Length == 0 ? key : $"{table}.{key}", IsTable: false);
            }
        }
    }

    private static string Normalize(string path) => path.Replace(" ", "").Replace("\t", "").Replace("\"", "");

    [GeneratedRegex(@"^\s*\[{1,2}(?<path>[^\[\]]+)\]{1,2}\s*(#.*)?$")]
    private static partial Regex TablePattern();

    [GeneratedRegex(@"^(?<key>\s*(?<path>[\w\-.""~ \t]+?)\s*=\s*)(?<value>[^\s#]*)(?<rest>.*)$", RegexOptions.Singleline)]
    private static partial Regex ValuePattern();
}
