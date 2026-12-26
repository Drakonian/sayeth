using System.Text;
using Sayeth.Core.Config;
using Sayeth.Core.TTS;
using Sayeth.Runtime;

Console.OutputEncoding = Encoding.UTF8;

// Load or create config
var configDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sayeth");
var configPath = Path.Combine(configDir, "config.json");
var config = ConfigManager.Load(configPath);

// CLI overrides: --sapi/--piper/--kokoro/--supertonic/--qwen3 and --game <key>
var engineName = TtsEngineFactory.EngineNames
    .FirstOrDefault(n => args.Contains("--" + n.ToLowerInvariant()))
    ?? (TtsEngineFactory.EngineNames.Contains(config.TtsEngine, StringComparer.OrdinalIgnoreCase)
        ? TtsEngineFactory.EngineNames.First(n => n.Equals(config.TtsEngine, StringComparison.OrdinalIgnoreCase))
        : "SAPI");

var gameArgIndex = Array.IndexOf(args, "--game");
var gameKey = gameArgIndex >= 0 && gameArgIndex + 1 < args.Length
    ? args[gameArgIndex + 1]
    : config.AdapterSettings.TryGetValue("game", out var configuredGame) ? configuredGame : "NWN1";
if (!GameAdapterFactory.GameKeys.Contains(gameKey))
{
    Console.WriteLine($"Unknown game '{gameKey}' — expected one of: {string.Join(", ", GameAdapterFactory.GameKeys)}");
    return;
}

Console.WriteLine($"Sayeth - {gameKey} TTS Companion");
Console.WriteLine($"TTS Engine: {engineName}");

// Piper models to load: those of the configured voices, else the configured
// model, plus the optional female model
var piperModelKeys = new List<string>();
if (engineName == "Piper")
{
    piperModelKeys.AddRange(PiperCatalog.RequiredModelKeys(
        config.VoiceProfiles.Values.Select(p => p.VoiceName),
        TtsEngineFactory.GetVoices("Piper", configDir),
        config.AdapterSettings.TryGetValue("piperModel", out var mk) && !string.IsNullOrEmpty(mk)
            ? mk : "en_US-lessac-medium"));
    if (config.AdapterSettings.TryGetValue("piperFemaleModel", out var fmk) && !string.IsNullOrEmpty(fmk))
        piperModelKeys.Add(fmk);
}

var engine = await TtsEngineFactory.CreateAsync(new EngineSettings
{
    EngineName = engineName,
    BaseDir = configDir,
    Language = config.Language,
    PiperModelKeys = piperModelKeys,
    DownloadPiperIfMissing = true,
    Qwen3ModelKey = config.AdapterSettings.TryGetValue("qwen3Model", out var qwen3Model) ? qwen3Model : "0.6B",
    OnError = ex => Console.WriteLine($"{engineName} error: {ex.Message}"),
    OnProgress = Console.WriteLine
});
var engineDisposable = engine as IDisposable;

Console.WriteLine($"Voices: {string.Join(", ", engine.GetVoices())}");

var manager = new TtsManager(engine)
{
    Mode = config.DefaultSpeakMode
};

// Set up voice profiles from config, or auto-assign by engine naming convention
if (config.VoiceProfiles.Count > 0)
{
    foreach (var (type, profile) in config.VoiceProfiles)
        manager.SetVoiceProfile(type, profile);
}
else
{
    var (maleVoice, femaleVoice) = TtsEngineFactory.PickDefaultVoices(engineName, engine.GetVoices());
    manager.SetVoiceProfile(VoiceType.Male, new VoiceProfile { VoiceName = maleVoice });
    manager.SetVoiceProfile(VoiceType.Female, new VoiceProfile { VoiceName = femaleVoice });
    manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = maleVoice });
    manager.SetVoiceProfile(VoiceType.Protagonist, new VoiceProfile { VoiceName = maleVoice });

    Console.WriteLine($"Male voice: {maleVoice}");
    Console.WriteLine($"Female voice: {femaleVoice}");
}

var adapter = GameAdapterFactory.Create(new GameSettings
{
    GameKey = gameKey,
    Language = config.Language,
    LogDirectory = config.AdapterSettings.TryGetValue("nwn1LogFolder", out var logDir) && !string.IsNullOrEmpty(logDir) ? logDir : null,
    LogEncoding = config.AdapterSettings.TryGetValue("nwn1LogEncoding", out var logEnc) && !string.IsNullOrEmpty(logEnc) ? logEnc : "auto",
    PlayerName = config.AdapterSettings.TryGetValue(gameKey == "BG2:EE" ? "bg2eePlayerName" : "bgeePlayerName", out var pn) ? pn : "PlayerName",
    OnStatus = msg => Console.WriteLine($"[status] {msg}")
});

Console.WriteLine($"Game: {adapter.GameName}");
if (!adapter.CanAttach())
    Console.WriteLine("Note: game process not detected. Will keep watching for it.");

// Save default config if it doesn't exist
if (!File.Exists(configPath))
{
    ConfigManager.Save(config, configPath);
    Console.WriteLine($"Config saved: {configPath}");
}

// Start listening
adapter.Start(textEvent =>
{
    Console.WriteLine($"[{textEvent.Type}] {textEvent.Text}");
    if (textEvent.Segments is { Count: > 1 })
    {
        manager.SpeakSequence(textEvent.Segments);
    }
    else
    {
        var voiceType = textEvent.SuggestedVoice ?? VoiceType.Narrator;
        manager.Speak(textEvent.Text, voiceType);
    }
});

Console.WriteLine();
Console.WriteLine($"Listening for {gameKey} dialog... Press Q to quit, S to stop speech.");
Console.WriteLine();

// Main loop
while (true)
{
    // With redirected input (piped/service usage) there are no key commands;
    // Console.KeyAvailable would throw
    if (Console.IsInputRedirected)
    {
        Thread.Sleep(1000);
        continue;
    }
    if (Console.KeyAvailable)
    {
        var key = Console.ReadKey(intercept: true);
        switch (key.Key)
        {
            case ConsoleKey.Q:
                Console.WriteLine("Shutting down...");
                adapter.Stop();
                (adapter as IDisposable)?.Dispose();
                manager.Dispose();
                engineDisposable?.Dispose();
                return;
            case ConsoleKey.S:
                manager.Stop();
                Console.WriteLine("(Speech stopped)");
                break;
        }
    }
    Thread.Sleep(50);
}
