using Sayeth.Core.TTS;
using Sayeth.TTS.Kokoro;
using Sayeth.TTS.Piper;
using Sayeth.TTS.Qwen3;
using Sayeth.TTS.Sapi;
using Sayeth.TTS.Supertonic;

namespace Sayeth.Runtime;

public record EngineSettings
{
    /// <summary>One of <see cref="TtsEngineFactory.EngineNames"/>; unknown names fall back to SAPI.</summary>
    public required string EngineName { get; init; }

    /// <summary>Root for downloaded models/executables; %AppData%\Sayeth when null.</summary>
    public string? BaseDir { get; init; }

    /// <summary>Sayeth language code, used by engines that synthesize per-language (Supertonic, Qwen3).</summary>
    public string Language { get; init; } = "en";

    /// <summary>Piper model keys to load — one per distinct voice role.</summary>
    public IReadOnlyCollection<string> PiperModelKeys { get; init; } = [];

    /// <summary>
    /// Download missing Piper models (and Piper itself) instead of failing.
    /// The UI keeps this off because it has explicit install/download buttons.
    /// </summary>
    public bool DownloadPiperIfMissing { get; init; }

    /// <summary>Qwen3-TTS checkpoint key, see <see cref="Qwen3Model"/>; unknown keys use the 0.6B model.</summary>
    public string Qwen3ModelKey { get; init; } = Qwen3Model.Small.Key;

    public Action<Exception>? OnError { get; init; }
    public Action<string>? OnProgress { get; init; }

    /// <summary>See <see cref="Qwen3Engine.OnBeforeLoad"/>; the other engines never invoke it.</summary>
    public Action? OnBeforeLoad { get; init; }
}

/// <summary>
/// The one place that knows how to construct and initialize each TTS engine.
/// Adding an engine means adding a case here (and its voice heuristics below);
/// callers select purely by name.
/// </summary>
public static class TtsEngineFactory
{
    public static readonly string[] EngineNames = ["SAPI", "Piper", "Kokoro", "Supertonic", "Qwen3"];

    /// <summary>
    /// Creates the engine and finishes any first-use initialization (model
    /// download/load). Progress is reported via <see cref="EngineSettings.OnProgress"/>.
    /// </summary>
    public static async Task<ITtsEngine> CreateAsync(EngineSettings settings, CancellationToken ct = default)
    {
        if (settings.EngineName is "Piper" or "Kokoro" or "Supertonic" or "Qwen3")
            VisualCppRuntime.EnsureInstalled(settings.EngineName);

        switch (settings.EngineName)
        {
            case "Piper":
            {
                var manager = new PiperModelManager(settings.BaseDir);
                if (settings.DownloadPiperIfMissing)
                {
                    settings.OnProgress?.Invoke("Checking Piper installation...");
                    await manager.EnsurePiperInstalled();
                }
                else if (!manager.IsPiperInstalled())
                {
                    throw new InvalidOperationException("Piper not installed. Click 'Install Piper' first.");
                }

                var engine = new PiperEngine(manager)
                {
                    OnError = settings.OnError,
                    OnProgress = settings.OnProgress
                };
                foreach (var key in settings.PiperModelKeys)
                {
                    settings.OnProgress?.Invoke($"Loading Piper model '{key}'...");
                    var model = settings.DownloadPiperIfMissing
                        ? await manager.EnsureModel(key)
                        : await manager.LoadModel(key);
                    engine.SetModel(key, model);
                }
                return engine;
            }
            case "Kokoro":
            {
                var engine = new KokoroEngine(new KokoroModelManager(settings.BaseDir))
                {
                    OnError = settings.OnError,
                    OnProgress = settings.OnProgress
                };
                return await LoadOrDispose(engine, engine.EnsureModelLoaded(ct));
            }
            case "Supertonic":
            {
                var engine = new SupertonicEngine(new SupertonicModelManager(settings.BaseDir))
                {
                    Language = settings.Language,
                    OnError = settings.OnError,
                    OnProgress = settings.OnProgress
                };
                return await LoadOrDispose(engine, engine.EnsureModelLoaded(ct));
            }
            case "Qwen3":
            {
                var engine = new Qwen3Engine(
                    new Qwen3ModelManager(settings.BaseDir), Qwen3Model.FromKey(settings.Qwen3ModelKey))
                {
                    Language = settings.Language,
                    OnError = settings.OnError,
                    OnProgress = settings.OnProgress,
                    OnBeforeLoad = settings.OnBeforeLoad
                };
                return await LoadOrDispose(engine, engine.EnsureModelLoaded(ct));
            }
            default:
            {
                return new SapiEngine
                {
                    OnError = settings.OnError,
                    OnProgress = settings.OnProgress
                };
            }
        }
    }

    private static async Task<ITtsEngine> LoadOrDispose<T>(T engine, Task load) where T : ITtsEngine, IDisposable
    {
        try
        {
            await load;
            return engine;
        }
        catch
        {
            engine.Dispose();
            throw;
        }
    }

    private static string[]? _cachedSapiVoices;

    /// <summary>
    /// Lists an engine's selectable voices without constructing a playing
    /// engine (for voice pickers). SAPI voices are cached — enumerating them
    /// creates a SpeechSynthesizer each time.
    /// </summary>
    public static string[] GetVoices(string engineName, string? baseDir = null)
    {
        switch (engineName)
        {
            case "Piper":
                return new PiperModelManager(baseDir).GetInstalledModels();
            case "Kokoro":
            {
                string[] voices = [];
                try { voices = KokoroSharp.KokoroVoiceManager.Voices.Select(v => v.Name).ToArray(); }
                catch { /* voice list unavailable before first model load */ }
                return voices.Length > 0 ? voices :
                [
                    "af_heart", "af_bella", "af_nova", "am_adam", "am_michael",
                    "bf_emma", "bm_george", "am_fenrir", "af_sarah", "am_puck"
                ];
            }
            case "Supertonic":
            {
                var installed = new SupertonicModelManager(baseDir).GetInstalledVoiceStyles();
                return installed.Length > 0 ? installed : SupertonicModelManager.DefaultVoices;
            }
            case "Qwen3":
                return Qwen3Voices.All;
            default:
            {
                if (_cachedSapiVoices == null)
                {
                    try
                    {
                        using var sapi = new SapiEngine();
                        _cachedSapiVoices = sapi.GetVoices();
                    }
                    catch { _cachedSapiVoices = []; }
                }
                return _cachedSapiVoices;
            }
        }
    }

    /// <summary>
    /// Picks sensible default male/female voices from an engine's voice list,
    /// using each engine's naming convention.
    /// </summary>
    public static (string Male, string Female) PickDefaultVoices(string engineName, IReadOnlyList<string> voices)
    {
        if (voices.Count == 0) return ("", "");
        var first = voices[0];

        return engineName switch
        {
            "Kokoro" => (
                // Kokoro naming: am_ = American male, af_ = American female
                voices.FirstOrDefault(v => v.StartsWith("am_")) ?? first,
                voices.FirstOrDefault(v => v.StartsWith("af_")) ?? first),
            "Supertonic" => (
                // Supertonic naming: M1-M5 = male, F1-F5 = female
                voices.FirstOrDefault(v => v.StartsWith('M')) ?? first,
                voices.FirstOrDefault(v => v.StartsWith('F')) ?? first),
            "Qwen3" => (
                voices.FirstOrDefault(Qwen3Voices.IsMale) ?? first,
                voices.FirstOrDefault(Qwen3Voices.IsFemale) ?? first),
            "SAPI" => (
                voices.FirstOrDefault(v => v.Contains("David", StringComparison.OrdinalIgnoreCase))
                    ?? voices.FirstOrDefault(v => v.Contains("Mark", StringComparison.OrdinalIgnoreCase))
                    ?? first,
                voices.FirstOrDefault(v => v.Contains("Zira", StringComparison.OrdinalIgnoreCase)) ?? first),
            // Piper voices are whole models with no gender convention
            _ => (first, first)
        };
    }
}
