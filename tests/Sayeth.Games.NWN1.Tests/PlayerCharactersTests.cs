using System.Text;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;
using Sayeth.Games.NWN1;
using static Sayeth.Games.NWN1.Tests.GameFiles;

namespace Sayeth.Games.NWN1.Tests;

public sealed class PlayerCharactersTests : IDisposable
{
    private readonly string _user = Directory.CreateTempSubdirectory("sayeth_nwnuser_").FullName;
    private readonly Nwn1Config _config = new();
    private readonly Nwn1TextParser _parser;

    static PlayerCharactersTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public PlayerCharactersTests()
    {
        _parser = new Nwn1TextParser(_config, new Dictionary<string, VoiceType> { ["Tanarell"] = VoiceType.Male });
        _parser.UsePlayerCharacters(Characters("en"));
    }

    public void Dispose() => Directory.Delete(_user, true);

    private PlayerCharacters Characters(string language) =>
        new(_user, language, new Nwn1LineDecoder(language).Decode);

    private void WriteSave(string folder, Name first, Name last) =>
        Write(Creatures(area: false, (first, last, 0)), _user, "saves", folder, "player.bic");

    private TextEvent? Parse(string line) => _parser.Parse($"[CHAT WINDOW TEXT] [Tue Dec 29 07:16:45] {line}");

    [Fact]
    public void PlayersReply_IsNotRead_ByDefault()
    {
        WriteSave("000003 - 444", "Westan", "Fryar");

        Assert.Null(Parse("Westan Fryar: \"Goodbye.\""));
        Assert.NotNull(Parse("Tanarell: \"Goodbye.\""));
        Assert.NotNull(Parse("Westan: \"Goodbye.\""));
    }

    [Fact]
    public void PlayersReply_WhenEnabled_HasTheProtagonistsVoice()
    {
        _config.ReadPlayerChoices = true;
        WriteSave("000003 - 444", "Westan", "Fryar");

        var result = Parse("Westan Fryar: \"Goodbye.\"");

        Assert.Equal(VoiceType.Protagonist, result!.SuggestedVoice);
        Assert.Equal(TextEventType.Dialog, result.Type);
    }

    [Fact]
    public void CharacterWithTheNameOfAPlayersCharacter_IsRead()
    {
        WriteSave("000003 - 444", "Tanarell", "");

        Assert.Equal(VoiceType.Male, Parse("Tanarell: \"Goodbye.\"")!.SuggestedVoice);
    }

    [Fact]
    public void CharacterMadeAfterTheStart_IsKnown()
    {
        Assert.NotNull(Parse("Westan Fryar: \"Goodbye.\""));

        Write(Creatures(area: false, ("Westan", "Fryar", 0)), _user, "localvault", "westanfryar.bic");

        Assert.Null(Parse("Westan Fryar: \"Goodbye.\""));
    }

    [Fact]
    public void OverwrittenSave_IsReadAgain()
    {
        WriteSave("000001 - Auto Save", "Westan", "Fryar");
        Assert.Null(Parse("Westan Fryar: \"Goodbye.\""));

        WriteSave("000001 - Auto Save", "Damien", "Oneknife");
        File.SetLastWriteTimeUtc(Path.Combine(_user, "saves", "000001 - Auto Save", "player.bic"), DateTime.UtcNow.AddMinutes(1));

        Assert.Null(Parse("Damien Oneknife: \"Goodbye.\""));
    }

    [Fact]
    public void DamagedFile_DoesNotHideTheOthers()
    {
        Write([1, 2, 3], _user, "saves", "000001 - Auto Save", "player.bic");
        WriteSave("000003 - 444", "Westan", "Fryar");

        Assert.Null(Parse("Westan Fryar: \"Goodbye.\""));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ru")]
    public void NameIsDecodedLikeTheLog_EvenInAnotherLanguagesCodePage(string language)
    {
        var name = Encoding.GetEncoding(1251).GetBytes("Божественный воин");
        WriteSave("000003 - 444", new Name(-1, name), "");

        Assert.True(Characters(language).Contains(new Nwn1LineDecoder(language).Decode(name)));
    }

    [Fact]
    public void WithoutSavesOrCharacterFiles_NobodyIsThePlayer()
    {
        Assert.False(Characters("en").Contains("Westan Fryar"));
        Assert.False(Characters("en").Contains(""));
    }
}
