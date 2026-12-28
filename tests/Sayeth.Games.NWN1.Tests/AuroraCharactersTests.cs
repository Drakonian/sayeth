using System.Text;
using Sayeth.Core.TTS;
using Sayeth.Games.NWN1;
using static Sayeth.Games.NWN1.Tests.GameFiles;

namespace Sayeth.Games.NWN1.Tests;

public sealed class AuroraCharactersTests : IDisposable
{
    private readonly string _game = Directory.CreateTempSubdirectory("sayeth_nwn_").FullName;
    private readonly string _user = Directory.CreateTempSubdirectory("sayeth_nwnuser_").FullName;

    static AuroraCharactersTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public void Dispose()
    {
        Directory.Delete(_game, true);
        Directory.Delete(_user, true);
    }

    [Fact]
    public void Read_CollectsBlueprintsAndPlacedCreatures_FromCampaignsAndPlayerModules()
    {
        Write(Module((2027, Creatures(false, ("Aribeth", "de Tylmarande", 1)))), _game, "data", "nwm", "Prelude.nwm");
        Write(Module((2023, Creatures(true, ("Nasher", "", 0), ("Ophala", "", 1), ("Golem", "", 2)))), _user, "modules", "mine.mod");

        var voices = AuroraCharacters.Read(_game, _user, "en");

        Assert.Equal(3, voices.Count);
        Assert.Equal(VoiceType.Female, voices["Aribeth de Tylmarande"]);
        Assert.Equal(VoiceType.Male, voices["Nasher"]);
        Assert.Equal(VoiceType.Female, voices["Ophala"]);
    }

    [Fact]
    public void Read_FanTranslation_UsesThePlayersCodePage()
    {
        var cp1251 = Encoding.GetEncoding(1251);
        Write(Module((2027, Creatures(false, (0, -1, 1))), (2027, Creatures(false, (new Name(-1, cp1251.GetBytes("Нашер")), "", 0)))),
            _game, "data", "nwm", "Prelude.nwm");
        Write(Tlk(cp1251, "Арибет"), _game, "lang", "en", "data", "dialog.tlk");

        var voices = AuroraCharacters.Read(_game, null, "ru");

        Assert.Equal(VoiceType.Female, voices["Арибет"]);
        Assert.Equal(VoiceType.Male, voices["Нашер"]);
    }

    [Fact]
    public void Read_DamagedModuleOrResource_DoesNotLoseTheOthers()
    {
        var damaged = Creatures(false, ("Lost", "", 1));
        BitConverter.TryWriteBytes(damaged.AsSpan(16), int.MaxValue);
        Write(Module((2027, damaged), (2027, Creatures(false, ("Linu", "", 1)))), _game, "data", "nwm", "a.nwm");
        Write([1, 2, 3], _game, "data", "nwm", "b.nwm");

        Assert.Equal("Linu", Assert.Single(AuroraCharacters.Read(_game, null, "en")).Key);
    }
}
