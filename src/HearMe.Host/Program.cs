using System.Text;
using HearMe.Core.Config;
using HearMe.Core.GameAdapter;
using HearMe.Core.TextPipeline;
using HearMe.Core.TTS;
using HearMe.Games.NWN1;
using HearMe.TTS.Piper;
using HearMe.TTS.Sapi;
using HearMe.TTS.Supertonic;

Console.OutputEncoding = Encoding.UTF8;

// Load or create config
var configDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HearMe");
var configPath = Path.Combine(configDir, "config.json");
var config = ConfigManager.Load(configPath);

// Check CLI args for engine override
var useSupertonic = args.Contains("--supertonic") || config.TtsEngine.Equals("Supertonic", StringComparison.OrdinalIgnoreCase);
var usePiper = !useSupertonic && (args.Contains("--piper") || config.TtsEngine.Equals("Piper", StringComparison.OrdinalIgnoreCase));

Console.WriteLine("HearMe - NWN1 TTS Companion");

// Initialize TTS engine
ITtsEngine engine;
IDisposable? engineDisposable = null;

if (useSupertonic)
{
    Console.WriteLine("TTS Engine: Supertonic (neural)");

    var supertonicEngine = new SupertonicEngine(new SupertonicModelManager(configDir))
    {
        Language = config.Language,
        OnError = ex => Console.WriteLine($"Supertonic error: {ex.Message}"),
        OnProgress = msg => Console.WriteLine(msg)
    };
    await supertonicEngine.EnsureModelLoaded();

    engine = supertonicEngine;
    engineDisposable = supertonicEngine;

    Console.WriteLine($"Voices: {string.Join(", ", supertonicEngine.GetVoices())}");
}
else if (usePiper)
{
    var modelManager = new PiperModelManager(configDir);

    Console.WriteLine("TTS Engine: Piper (neural)");

    Console.Write("Checking Piper installation... ");
    await modelManager.EnsurePiperInstalled();
    Console.WriteLine("OK");

    // Default model — can be overridden in config
    var modelKey = config.AdapterSettings.TryGetValue("piperModel", out var mk) && !string.IsNullOrEmpty(mk)
        ? mk : "en_US-lessac-medium";

    Console.Write($"Loading model '{modelKey}'... ");
    var model = await modelManager.EnsureModel(modelKey);
    Console.WriteLine("OK");

    var piperEngine = new PiperEngine(modelManager);
    piperEngine.SetModel(modelKey, model);

    // Load a second model for female voice if configured
    var femaleModelKey = config.AdapterSettings.TryGetValue("piperFemaleModel", out var fmk) && !string.IsNullOrEmpty(fmk)
        ? fmk : null;
    if (femaleModelKey != null)
    {
        Console.Write($"Loading female model '{femaleModelKey}'... ");
        var femaleModel = await modelManager.EnsureModel(femaleModelKey);
        piperEngine.SetModel(femaleModelKey, femaleModel);
        Console.WriteLine("OK");
    }

    engine = piperEngine;
    engineDisposable = piperEngine;

    Console.WriteLine($"Installed models: {string.Join(", ", modelManager.GetInstalledModels())}");
}
else
{
    var sapiEngine = new SapiEngine();
    engine = sapiEngine;
    engineDisposable = sapiEngine;

    Console.WriteLine($"TTS Engine: SAPI ({sapiEngine.GetVoices().Length} voices)");
    Console.WriteLine($"Voices: {string.Join(", ", sapiEngine.GetVoices())}");
}

var manager = new TtsManager(engine)
{
    Mode = config.DefaultSpeakMode
};

// Set up voice profiles from config, or auto-assign
if (config.VoiceProfiles.Count > 0)
{
    foreach (var (type, profile) in config.VoiceProfiles)
        manager.SetVoiceProfile(type, profile);
}
else if (!usePiper)
{
    var voices = engine.GetVoices();
    string maleVoice, femaleVoice;
    if (useSupertonic)
    {
        // Supertonic naming: M1-M5 = male, F1-F5 = female
        maleVoice = voices.FirstOrDefault(v => v.StartsWith('M')) ?? voices.FirstOrDefault() ?? "";
        femaleVoice = voices.FirstOrDefault(v => v.StartsWith('F')) ?? voices.FirstOrDefault() ?? "";
    }
    else
    {
        maleVoice = voices.FirstOrDefault(v => v.Contains("David", StringComparison.OrdinalIgnoreCase))
            ?? voices.FirstOrDefault(v => v.Contains("Mark", StringComparison.OrdinalIgnoreCase))
            ?? voices.FirstOrDefault() ?? "";
        femaleVoice = voices.FirstOrDefault(v => v.Contains("Zira", StringComparison.OrdinalIgnoreCase))
            ?? voices.FirstOrDefault() ?? "";
    }

    manager.SetVoiceProfile(VoiceType.Male, new VoiceProfile { VoiceName = maleVoice });
    manager.SetVoiceProfile(VoiceType.Female, new VoiceProfile { VoiceName = femaleVoice });
    manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = maleVoice });
    manager.SetVoiceProfile(VoiceType.Protagonist, new VoiceProfile { VoiceName = maleVoice });

    Console.WriteLine($"Male voice: {maleVoice}");
    Console.WriteLine($"Female voice: {femaleVoice}");
}

// Build text pipeline with phonetic dictionaries
var processors = new List<ITextProcessor>
{
    new HtmlStripper(),
    new WhitespaceNormalizer()
};

var nwn1DictPath = Path.Combine(AppContext.BaseDirectory, "dictionaries", "phonetic-nwn1.json");
if (File.Exists(nwn1DictPath))
{
    processors.Insert(1, PhoneticReplacer.FromJsonFile(nwn1DictPath));
    Console.WriteLine($"Loaded phonetic dictionary: {nwn1DictPath}");
}

var pipeline = new TextPipeline(processors);

// Load voice map (name -> gender)
var voiceMapPath = Path.Combine(AppContext.BaseDirectory, "dictionaries", "voices-nwn1.json");
Dictionary<string, VoiceType>? voiceMap = null;
if (File.Exists(voiceMapPath))
{
    voiceMap = Nwn1Adapter.LoadVoiceMap(voiceMapPath);
    Console.WriteLine($"Loaded voice map: {voiceMap.Count} characters");
}

// Set up NWN1 adapter
var nwn1Config = new Nwn1Config();
using var adapter = new Nwn1Adapter(nwn1Config, pipeline, voiceMap);

var logPath = nwn1Config.GetLogFilePath();
Console.WriteLine($"Watching: {logPath}");

if (!adapter.CanAttach())
    Console.WriteLine("Note: NWN EE not detected. Will still watch log file for changes.");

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
Console.WriteLine("Listening for NWN1 dialog... Press Q to quit, S to stop speech.");
Console.WriteLine();

// Main loop
while (true)
{
    if (Console.KeyAvailable)
    {
        var key = Console.ReadKey(intercept: true);
        switch (key.Key)
        {
            case ConsoleKey.Q:
                Console.WriteLine("Shutting down...");
                adapter.Stop();
                manager.Stop();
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
