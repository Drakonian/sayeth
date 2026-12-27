using Sayeth.Core.GameAdapter;
using Sayeth.Core.GameData;
using Sayeth.Core.TTS;

namespace Sayeth.Core.Tests;

public class SpeakerVoicesTests
{
    private static SpeakerVoices Voices(
        Dictionary<string, VoiceType>? corrections = null, Dictionary<string, VoiceType>? gameData = null)
    {
        var voices = new SpeakerVoices(corrections);
        if (gameData != null) voices.UseGameData(gameData);
        return voices;
    }

    [Fact]
    public void Corrections_WinOverGameData()
    {
        var voices = Voices(new() { ["Solar"] = VoiceType.Female }, new() { ["solar"] = VoiceType.Male });

        Assert.Equal(VoiceType.Female, voices.Resolve("SOLAR"));
    }

    [Fact]
    public void ExactGameName_WinsOverPartialCorrection()
    {
        var voices = Voices(new() { ["Jan"] = VoiceType.Male }, new() { ["Jan the Seer"] = VoiceType.Female });

        Assert.Equal(VoiceType.Female, voices.Resolve("Jan the Seer"));
    }

    [Theory]
    [InlineData("Lady Aribeth", VoiceType.Female)]
    [InlineData("Valsharess", VoiceType.Female)]
    [InlineData("Captain of the Guard", VoiceType.Female)]
    [InlineData("Guardian", VoiceType.Male)]
    [InlineData("Elf", VoiceType.Male)]
    public void PartialNames_MatchWholeWords_ClosestFirst(string speaker, VoiceType expected)
    {
        var voices = Voices(gameData: new()
        {
            ["Aribeth"] = VoiceType.Female,
            ["The Valsharess"] = VoiceType.Female,
            ["Hand of the Valsharess"] = VoiceType.Male,
            ["Guard"] = VoiceType.Female,
            ["Elf Maiden"] = VoiceType.Female,
            ["Elf Warrior"] = VoiceType.Male
        });

        Assert.Equal(expected, voices.Resolve(speaker));
    }

    [Fact]
    public void GameDataArrivingLater_ReplacesEarlierGuesses()
    {
        var voices = Voices();
        Assert.Equal(VoiceType.Male, voices.Resolve("Bodhi"));

        voices.UseGameData(new Dictionary<string, VoiceType> { ["Bodhi"] = VoiceType.Female });

        Assert.Equal(VoiceType.Female, voices.Resolve("Bodhi"));
    }

    [Fact]
    public void GenderReadFromTheCharacter_IsOverruledOnlyByAnExactCorrection()
    {
        var voices = Voices(new() { ["Edwina"] = VoiceType.Female }, new() { ["Guard"] = VoiceType.Male });

        Assert.Equal(VoiceType.Female, voices.Resolve("Edwina", VoiceType.Male));
        Assert.Equal(VoiceType.Male, voices.Resolve("Edwina the Red", VoiceType.Male));
        Assert.Equal(VoiceType.Female, voices.Resolve("Guard", VoiceType.Female));
    }

    [Fact]
    public void CharacterGenders_MajorityWins_AndTiesAreLeftOut()
    {
        var genders = new CharacterGenders();
        foreach (var female in new[] { true, true, false }) genders.Add(" Guard ", female);
        foreach (var female in new[] { true, false }) genders.Add("Cook", female);
        genders.Add("", true);

        var voice = Assert.Single(genders.ToVoices());
        Assert.Equal("Guard", voice.Key);
        Assert.Equal(VoiceType.Female, voice.Value);
    }

    [Fact]
    public void ParseLibraryFolders_ReadsEveryLibraryPath()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path"  "C:\\Program Files (x86)\\Steam" "label" "" }
                "1" { "path"  "D:\\SteamLibrary" }
            }
            """;

        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], GameFolder.ParseLibraryFolders(vdf));
    }

    [Fact]
    public async Task Loader_WaitsForTheGame_ThenAppliesItsVoices()
    {
        var voices = Voices();
        var attempts = 0;
        using var loader = new GameVoiceLoader<string>(
            () => ++attempts < 3 ? null : "game",
            (folder, _) => new Dictionary<string, VoiceType> { [folder] = VoiceType.Female },
            voices.UseGameData,
            retryMs: 10);

        await loader.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(VoiceType.Female, voices.Resolve("game"));
    }

    [Fact]
    public async Task Loader_ReportsFailure_AndKeepsTheCorrections()
    {
        var voices = Voices(new() { ["Aribeth"] = VoiceType.Female });
        var messages = new List<string>();
        using var loader = new GameVoiceLoader<string>(() => "game",
            (_, _) => throw new InvalidDataException("damaged"), voices.UseGameData, messages.Add);

        await loader.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Contains("damaged", Assert.Single(messages));
        Assert.Equal(VoiceType.Female, voices.Resolve("Aribeth"));
    }

    [Fact]
    public async Task Loader_Disposed_StopsWaiting()
    {
        var loader = new GameVoiceLoader<string>(() => null, (_, _) => throw new InvalidOperationException(), _ => { });

        loader.Dispose();

        await loader.Completion.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
