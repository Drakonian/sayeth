using System.Text;

namespace Sayeth.Games.NWN1;

/// <summary>
/// Decodes log lines whose encoding is unknown: UTF-8 where the bytes are
/// valid UTF-8, otherwise the Windows code page of the player's language.
/// Decided per line because a log can stay pure ASCII, which fits both, long
/// after the watcher started.
/// </summary>
internal sealed class Nwn1LineDecoder
{
    private static readonly UTF8Encoding StrictUtf8 =
        new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // A short code-page word can happen to be valid UTF-8 (Ukrainian "Ні" in
    // Windows-1251 is), so it takes this many characters to overrule an
    // earlier line that was certainly not UTF-8
    private const int ConvincingUtf8Chars = 3;

    private readonly Encoding _codePage;
    private bool _codePageSeen;

    static Nwn1LineDecoder()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public Nwn1LineDecoder(string language)
    {
        _codePage = Encoding.GetEncoding(CodePageFor(language));
    }

    public string Decode(byte[] line)
    {
        string text;
        try
        {
            text = StrictUtf8.GetString(line);
        }
        catch (DecoderFallbackException)
        {
            _codePageSeen = true;
            return _codePage.GetString(line);
        }

        var nonAscii = text.Count(c => c > 0x7F);
        if (nonAscii == 0) return text;
        if (_codePageSeen && nonAscii < ConvincingUtf8Chars) return _codePage.GetString(line);

        _codePageSeen = false;
        return text;
    }

    internal static int CodePageFor(string language) => language switch
    {
        "ru" or "uk" => 1251,
        "pl" or "cs" or "hu" or "ro" => 1250,
        "el" => 1253,
        "tr" => 1254,
        "ar" => 1256,
        "vi" => 1258,
        "ja" => 932,
        "zh" => 936,
        "ko" => 949,
        _ => 1252
    };
}
