using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GameVoice.Core.GameAdapter;
using GameVoice.Core.TextPipeline;
using GameVoice.Core.TTS;

namespace GameVoice.Games.NWN1;

public class Nwn1Adapter : IGameAdapter, IDisposable
{
    private readonly Nwn1Config _config;
    private readonly Nwn1TextParser _parser;
    private readonly TextPipeline? _textPipeline;
    private LogFileWatcher? _watcher;
    private Action<ITextEvent>? _onText;
    private bool _disposed;

    static Nwn1Adapter()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public Action<string>? OnRawLine { get; set; }
    public string GameName => "Neverwinter Nights: Enhanced Edition";

    public Nwn1Adapter(Nwn1Config config, TextPipeline? textPipeline = null, Dictionary<string, VoiceType>? voiceMap = null)
    {
        _config = config;
        _parser = new Nwn1TextParser(config, voiceMap);
        _textPipeline = textPipeline;
    }

    public static Dictionary<string, VoiceType> LoadVoiceMap(string jsonPath)
    {
        var json = File.ReadAllText(jsonPath);
        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
            ?? throw new InvalidOperationException($"Failed to parse voice map: {jsonPath}");

        var map = new Dictionary<string, VoiceType>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in raw)
        {
            if (Enum.TryParse<VoiceType>(value, ignoreCase: true, out var voiceType))
                map[name] = voiceType;
        }
        return map;
    }

    public bool CanAttach()
    {
        // Check if NWN EE process is running
        var processes = Process.GetProcessesByName("nwmain");
        if (processes.Length == 0)
            processes = Process.GetProcessesByName("nwmain-linux");

        foreach (var p in processes) p.Dispose();

        return processes.Length > 0;
    }

    public void Start(Action<ITextEvent> onText)
    {
        _onText = onText;
        var logPath = _config.GetLogFilePath();

        var dir = Path.GetDirectoryName(logPath);
        if (dir != null && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var encoding = DetectEncoding(logPath);
        _watcher = new LogFileWatcher(logPath, OnNewLogLine, encoding);
        _watcher.Start();
    }

    public void Stop()
    {
        _watcher?.Stop();
        _watcher?.Dispose();
        _watcher = null;
        _onText = null;
    }

    private void OnNewLogLine(string line)
    {
        OnRawLine?.Invoke(line);
        var textEvent = _parser.Parse(line);
        if (textEvent == null) return;

        if (_textPipeline != null)
        {
            var processed = _textPipeline.Process(textEvent.Text);
            if (string.IsNullOrWhiteSpace(processed)) return;

            var processedSegments = textEvent.Segments?
                .Select(s => new TextSegment(_textPipeline.Process(s.Text), s.VoiceType))
                .Where(s => !string.IsNullOrWhiteSpace(s.Text))
                .ToList();

            textEvent = textEvent with
            {
                Text = processed,
                Segments = processedSegments is { Count: > 1 } ? processedSegments : null
            };
        }

        _onText?.Invoke(textEvent);
    }

    private Encoding DetectEncoding(string filePath)
    {
        // If user explicitly set encoding, use it
        if (!string.IsNullOrEmpty(_config.LogEncoding) && _config.LogEncoding != "auto")
            return Encoding.GetEncoding(_config.LogEncoding);

        // Auto-detect: try reading a chunk and check if it's valid UTF-8
        if (File.Exists(filePath))
        {
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var buffer = new byte[Math.Min(4096, fs.Length)];
                var bytesRead = fs.Read(buffer, 0, buffer.Length);

                if (IsValidUtf8(buffer.AsSpan(0, bytesRead)))
                    return Encoding.UTF8;

                return Encoding.GetEncoding("windows-1251");
            }
            catch (IOException)
            {
                // Fall through to default
            }
        }

        return Encoding.UTF8;
    }

    internal static bool IsValidUtf8(ReadOnlySpan<byte> bytes)
    {
        // Pure ASCII is valid UTF-8, so English logs return true (UTF-8)
        // Windows-1251 Cyrillic (0xC0-0xFF) forms invalid UTF-8 sequences
        int i = 0;
        while (i < bytes.Length)
        {
            byte b = bytes[i];
            if (b <= 0x7F) { i++; continue; }

            int expected;
            if ((b & 0xE0) == 0xC0) expected = 1;
            else if ((b & 0xF0) == 0xE0) expected = 2;
            else if ((b & 0xF8) == 0xF0) expected = 3;
            else return false; // invalid UTF-8 lead byte

            if (i + expected >= bytes.Length) break; // incomplete at end, inconclusive

            for (int j = 1; j <= expected; j++)
            {
                if ((bytes[i + j] & 0xC0) != 0x80)
                    return false; // not a valid continuation byte
            }
            i += expected + 1;
        }

        // If all ASCII (no high bytes), UTF-8 is fine
        return true;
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
