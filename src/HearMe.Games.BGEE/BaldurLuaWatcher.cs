using System.Text.RegularExpressions;

namespace HearMe.Games.BGEE;

/// <summary>
/// Watches Baldur.lua for dialog text written by the UI.MENU patch.
/// Each dialog line is stored as a separate key (D1, D2, D3...) so no data is lost.
/// The Seq key tracks the latest sequence number.
/// </summary>
public partial class BaldurLuaWatcher : IDisposable
{
    private readonly string _luaPath;
    private readonly Action<string> _onNewDialog;
    private readonly int _pollIntervalMs;
    private Timer? _pollTimer;
    private int _lastSeq;
    private bool _disposed;

    // Match both 'text' and [[text]] Lua string formats
    [GeneratedRegex(@"SetPrivateProfileString\('HearMe','D(\d+)',(?:'(.+?)'|\[\[(.+?)\]\])\)")]
    private static partial Regex DialogEntryRegex();

    [GeneratedRegex(@"SetPrivateProfileString\('HearMe','Seq','(\d+)'\)")]
    private static partial Regex SeqRegex();

    public BaldurLuaWatcher(string luaPath, Action<string> onNewDialog, int pollIntervalMs = 200)
    {
        _luaPath = luaPath;
        _onNewDialog = onNewDialog;
        _pollIntervalMs = pollIntervalMs;
    }

    public void Start()
    {
        // Read initial state so we don't replay old dialog
        _lastSeq = ReadCurrentSeq();
        _pollTimer = new Timer(_ => CheckForChanges(), null, _pollIntervalMs, _pollIntervalMs);
    }

    public void Stop()
    {
        _pollTimer?.Dispose();
        _pollTimer = null;
    }

    private int ReadCurrentSeq()
    {
        try
        {
            if (!File.Exists(_luaPath)) return 0;
            var content = ReadFile();
            var match = SeqRegex().Match(content);
            return match.Success && int.TryParse(match.Groups[1].Value, out var seq) ? seq : 0;
        }
        catch (IOException) { return 0; }
    }

    private void CheckForChanges()
    {
        try
        {
            if (!File.Exists(_luaPath)) return;

            var content = ReadFile();

            var seqMatch = SeqRegex().Match(content);
            if (!seqMatch.Success) return;
            if (!int.TryParse(seqMatch.Groups[1].Value, out var currentSeq)) return;
            if (currentSeq <= _lastSeq) return;

            // Find all new dialog entries since _lastSeq, sorted by sequence
            var newEntries = new SortedList<int, string>();
            foreach (Match m in DialogEntryRegex().Matches(content))
            {
                if (int.TryParse(m.Groups[1].Value, out var entrySeq) && entrySeq > _lastSeq)
                {
                    // Group 2 = single-quoted, Group 3 = double-bracket [[...]]
                    var text = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                    if (!string.IsNullOrWhiteSpace(text))
                        newEntries[entrySeq] = text;
                }
            }

            // Fire callbacks in order
            foreach (var (_, text) in newEntries)
                _onNewDialog(text);

            _lastSeq = currentSeq;
        }
        catch (IOException) { }
    }

    private string ReadFile()
    {
        using var fs = new FileStream(_luaPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(fs);
        return reader.ReadToEnd();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}
