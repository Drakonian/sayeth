using Sayeth.Core.GameAdapter;
using Sayeth.Core.TextPipeline;
using Sayeth.Core.TTS;
using Sayeth.Games.BGEE;
using Sayeth.Games.Fallout;
using Sayeth.Games.Morrowind;
using Sayeth.Games.NWN1;
using Sayeth.Games.Shadowrun;

namespace Sayeth.Runtime;

public record GameSettings
{
    /// <summary>One of <see cref="GameAdapterFactory.GameKeys"/>; unknown keys fall back to NWN1.</summary>
    public required string GameKey { get; init; }

    /// <summary>Where the phonetic/voice-map JSON files live; the app's dictionaries folder when null.</summary>
    public string? DictionariesDir { get; init; }

    public string Language { get; init; } = "en";

    // NWN1
    public string? LogDirectory { get; init; }
    public string LogEncoding { get; init; } = "auto";
    public bool ReadSystemMessages { get; init; }

    // Shared (NWN1, Infinity Engine, Shadowrun)
    public bool ReadPlayerChoices { get; init; }

    public Action<string>? OnStatus { get; init; }

    /// <summary>What keeps the game from being read, for the player to act on; null once it is solved.</summary>
    public Action<string?>? OnProblem { get; init; }
}

/// <param name="Key">Stable identifier: saved in the config and accepted by the console host's --game.</param>
public sealed record GameOption(string Key, string DisplayName)
{
    // Screen readers announce a drop-down item by its ToString
    public override string ToString() => DisplayName;
}

/// <summary>
/// The one place that knows how to construct each game adapter with its text
/// pipeline and voice map. Adding a game means adding a case here; callers
/// select purely by key.
/// </summary>
public static class GameAdapterFactory
{
    public static readonly GameOption[] Games =
    [
        new("NWN1", "Neverwinter Nights: Enhanced Edition"),
        new("BG:EE", "Baldur's Gate: Enhanced Edition"),
        new("BG2:EE", "Baldur's Gate II: Enhanced Edition"),
        new("IWD:EE", "Icewind Dale: Enhanced Edition"),
        new("PST:EE", "Planescape: Torment: Enhanced Edition"),
        new("Morrowind", "The Elder Scrolls III: Morrowind"),
        new("Fallout1", "Fallout"),
        new("Fallout2", "Fallout 2"),
        new("Dragonfall", "Shadowrun: Dragonfall - Director's Cut")
    ];

    public static readonly string[] GameKeys = Games.Select(g => g.Key).ToArray();

    public static string DisplayName(string key) => Games.FirstOrDefault(g => g.Key == key)?.DisplayName ?? key;

    public static IGameAdapter Create(GameSettings settings)
    {
        var dictDir = settings.DictionariesDir
            ?? Path.Combine(AppContext.BaseDirectory, "dictionaries");

        switch (settings.GameKey)
        {
            case "BG:EE" or "BG2:EE" or "IWD:EE" or "PST:EE":
            {
                var (process, folder, voiceMap) = settings.GameKey switch
                {
                    "BG:EE" => ("Baldur", "Baldur's Gate Enhanced Edition", "voices-bgee.json"),
                    "BG2:EE" => ("Baldur", "Baldur's Gate II Enhanced Edition", "voices-bg2ee.json"),
                    "IWD:EE" => ("icewind", "Icewind Dale Enhanced Edition", "voices-iwdee.json"),
                    _ => ("Torment", "Project P", "voices-pstee.json")
                };
                var adapter = new BgeeAdapter(
                    new BgeeConfig
                    {
                        GameName = DisplayName(settings.GameKey),
                        ProcessName = process,
                        SteamFolder = folder,
                        IsTorment = settings.GameKey == "PST:EE",
                        Language = settings.Language,
                        ReadPlayerChoices = settings.ReadPlayerChoices
                    },
                    BuildPipeline(dictDir, "phonetic-common.json"),
                    TryLoadVoiceMap(dictDir, voiceMap));
                adapter.OnStatus = settings.OnStatus;
                adapter.OnProblem = settings.OnProblem;
                return adapter;
            }
            case "Morrowind":
            {
                var adapter = new MorrowindAdapter(
                    new MorrowindConfig { Language = settings.Language },
                    BuildPipeline(dictDir, "phonetic-common.json"));
                adapter.OnStatus = settings.OnStatus;
                adapter.OnProblem = settings.OnProblem;
                return adapter;
            }
            case "Fallout1" or "Fallout2":
            {
                var isFallout2 = settings.GameKey == "Fallout2";
                var adapter = new FalloutAdapter(
                    new FalloutConfig
                    {
                        GameName = DisplayName(settings.GameKey),
                        Language = settings.Language,
                        ProcessNames = isFallout2 ? ["fallout2HR", "fallout2"] : ["falloutwHR", "falloutw", "fallout"],
                        SteamFolder = isFallout2 ? "Fallout 2" : "Fallout"
                    },
                    BuildPipeline(dictDir, "phonetic-common.json"));
                adapter.OnStatus = settings.OnStatus;
                adapter.OnProblem = settings.OnProblem;
                return adapter;
            }
            case "Dragonfall":
            {
                var adapter = new ShadowrunAdapter(
                    new ShadowrunConfig
                    {
                        GameName = DisplayName(settings.GameKey),
                        ReadPlayerChoices = settings.ReadPlayerChoices
                    },
                    BuildPipeline(dictDir, "phonetic-common.json"),
                    TryLoadVoiceMap(dictDir, "voices-dragonfall.json"));
                adapter.OnStatus = settings.OnStatus;
                adapter.OnProblem = settings.OnProblem;
                return adapter;
            }
            default:
            {
                var adapter = new Nwn1Adapter(
                    new Nwn1Config
                    {
                        Language = settings.Language,
                        LogDirectoryPath = string.IsNullOrEmpty(settings.LogDirectory) ? null : settings.LogDirectory,
                        LogEncoding = settings.LogEncoding,
                        ReadGameFiles = true,
                        ReadPlayerChoices = settings.ReadPlayerChoices,
                        ReadSystemMessages = settings.ReadSystemMessages
                    },
                    BuildPipeline(dictDir, "phonetic-nwn1.json"),
                    TryLoadVoiceMap(dictDir, "voices-nwn1.json"));
                adapter.OnStatus = settings.OnStatus;
                return adapter;
            }
        }
    }

    private static TextPipeline BuildPipeline(string dictionariesDir, string phoneticFile)
    {
        var processors = new List<ITextProcessor> { new HtmlStripper(), new WhitespaceNormalizer() };
        var dictPath = Path.Combine(dictionariesDir, phoneticFile);
        if (File.Exists(dictPath))
            processors.Insert(1, PhoneticReplacer.FromJsonFile(dictPath));
        return new TextPipeline(processors);
    }

    private static Dictionary<string, VoiceType>? TryLoadVoiceMap(string dictionariesDir, string file)
    {
        var path = Path.Combine(dictionariesDir, file);
        return File.Exists(path) ? VoiceMap.LoadFromJson(path) : null;
    }
}
