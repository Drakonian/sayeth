using System.Text;
using Sayeth.Games.NWN1;

namespace Sayeth.Games.NWN1.Tests;

public class Nwn1LineDecoderTests
{
    static Nwn1LineDecoderTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Theory]
    [InlineData("en", 1252, "Garçon: “Bienvenue”")]
    [InlineData("de", 1252, "Wächter: Schöne Grüße")]
    [InlineData("ru", 1251, "Арибет: Привет, путник")]
    [InlineData("uk", 1251, "Арібет: Вітаю, мандрівнику")]
    [InlineData("pl", 1250, "Strażnik: Cześć, wędrowcze")]
    public void Decode_HandlesBothUtf8AndTheLanguagesCodePage(string language, int codePage, string line)
    {
        Assert.Equal(line, new Nwn1LineDecoder(language).Decode(Encoding.GetEncoding(codePage).GetBytes(line)));
        Assert.Equal(line, new Nwn1LineDecoder(language).Decode(Encoding.UTF8.GetBytes(line)));
    }

    [Fact]
    public void Decode_AsciiFirst_DoesNotLockInUtf8()
    {
        var decoder = new Nwn1LineDecoder("ru");

        Assert.Equal("Guard: Hello", decoder.Decode("Guard: Hello"u8.ToArray()));
        Assert.Equal("Привет", decoder.Decode(Encoding.GetEncoding(1251).GetBytes("Привет")));
    }

    [Fact]
    public void Decode_ShortAmbiguousLine_FollowsEarlierEvidence()
    {
        var cp1251 = Encoding.GetEncoding(1251);
        var decoder = new Nwn1LineDecoder("uk");
        decoder.Decode(cp1251.GetBytes("Вітаю, мандрівнику"));

        Assert.Equal("Guard: Ні", decoder.Decode(cp1251.GetBytes("Guard: Ні")));
    }

    [Fact]
    public void Decode_OneCorruptLine_DoesNotTurnAUtf8LogIntoCodePage()
    {
        var decoder = new Nwn1LineDecoder("ru");
        decoder.Decode([0x48, 0xFF, 0x6C]);

        Assert.Equal("Добро пожаловать", decoder.Decode(Encoding.UTF8.GetBytes("Добро пожаловать")));
        Assert.Equal("Да", decoder.Decode(Encoding.UTF8.GetBytes("Да")));
    }
}
