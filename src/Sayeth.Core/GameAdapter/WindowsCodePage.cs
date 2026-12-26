namespace Sayeth.Core.GameAdapter;

/// <summary>The Windows code page older games use for text in a language.</summary>
public static class WindowsCodePage
{
    public static int For(string language) => language switch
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
