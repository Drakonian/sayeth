using HearMe.Core.GameAdapter;
using HearMe.Core.TextPipeline;
using HearMe.Core.TTS;
using HearMe.Games.BGEE;
using HearMe.Games.Fallout1;
using HearMe.Games.Morrowind;
using HearMe.Games.NWN1;

namespace HearMe.Runtime;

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

    // Shared (NWN1 + Infinity Engine)
    public bool ReadPlayerChoices { get; init; }

    // Infinity Engine (BG:EE / BG2:EE)
    public string PlayerName { get; init; } = "PlayerName";

    public Action<string>? OnStatus { get; init; }
}

/// <summary>
/// The one place that knows how to construct each game adapter with its text
/// pipeline and voice map. Adding a game means adding a case here; callers
/// select purely by key.
/// </summary>
public static class GameAdapterFactory
{
    public static readonly string[] GameKeys = ["NWN1", "BG:EE", "BG2:EE", "Morrowind", "Fallout1"];

    public static IGameAdapter Create(GameSettings settings)
    {
        var dictDir = settings.DictionariesDir
            ?? Path.Combine(AppContext.BaseDirectory, "dictionaries");

        switch (settings.GameKey)
        {
            // BG:EE and BG2:EE share the Infinity Engine adapter; only the
            // voice map, display name, and protagonist name differ.
            case "BG:EE" or "BG2:EE":
            {
                var isBg2 = settings.GameKey == "BG2:EE";
                var adapter = new BgeeAdapter(
                    new BgeeConfig
                    {
                        GameName = isBg2 ? "Baldur's Gate II: Enhanced Edition" : "Baldur's Gate: Enhanced Edition",
                        ReadPlayerChoices = settings.ReadPlayerChoices,
                        PlayerName = string.IsNullOrWhiteSpace(settings.PlayerName) ? "PlayerName" : settings.PlayerName.Trim()
                    },
                    BuildPipeline(dictDir, "phonetic-common.json"),
                    TryLoadVoiceMap(dictDir, isBg2 ? "voices-bg2ee.json" : "voices-bgee.json"));
                adapter.OnStatus = settings.OnStatus;
                return adapter;
            }
            case "Morrowind":
            {
                var adapter = new MorrowindAdapter(
                    new MorrowindConfig(),
                    BuildPipeline(dictDir, "phonetic-common.json"));
                adapter.OnStatus = settings.OnStatus;
                return adapter;
            }
            case "Fallout1":
            {
                var adapter = new Fallout1Adapter(
                    new Fallout1Config(),
                    BuildPipeline(dictDir, "phonetic-common.json"));
                adapter.OnStatus = settings.OnStatus;
                return adapter;
            }
            default:
            {
                return new Nwn1Adapter(
                    new Nwn1Config
                    {
                        Language = settings.Language,
                        LogDirectoryPath = string.IsNullOrEmpty(settings.LogDirectory) ? null : settings.LogDirectory,
                        LogEncoding = settings.LogEncoding,
                        ReadPlayerChoices = settings.ReadPlayerChoices,
                        ReadSystemMessages = settings.ReadSystemMessages
                    },
                    BuildPipeline(dictDir, "phonetic-nwn1.json"),
                    TryLoadVoiceMap(dictDir, "voices-nwn1.json"));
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
