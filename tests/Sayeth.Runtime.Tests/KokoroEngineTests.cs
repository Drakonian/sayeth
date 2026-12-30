using KokoroSharp.Processing;
using Sayeth.TTS.Kokoro;

namespace Sayeth.Runtime.Tests;

public class KokoroEngineTests
{
    [Theory]
    [InlineData("Олена")]
    [InlineData("José")]
    public void PrepareESpeak_InAFolderWithOtherLetters_StillFindsThePhonemes(string userName)
    {
        var expected = Tokenizer.Phonemize("Hello, traveler.");
        Assert.Contains("lˈoʊ", expected);

        var root = Directory.CreateTempSubdirectory("sayeth_espeak_").FullName;
        var (currentFolder, eSpeakFolder) = (Environment.CurrentDirectory, Tokenizer.eSpeakNGPath);
        try
        {
            var appFolder = Path.Combine(root, userName);
            foreach (var file in Directory.GetFiles(eSpeakFolder, "*", SearchOption.AllDirectories))
            {
                var copy = Path.Combine(appFolder, "espeak", Path.GetRelativePath(eSpeakFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }

            KokoroEngine.PrepareESpeak(appFolder);

            Assert.Equal(expected, Tokenizer.Phonemize("Hello, traveler."));
        }
        finally
        {
            Environment.CurrentDirectory = currentFolder;
            Tokenizer.eSpeakNGPath = eSpeakFolder;
            Directory.Delete(root, true);
        }
    }
}
