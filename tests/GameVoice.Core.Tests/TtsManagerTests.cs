using GameVoice.Core.TTS;

namespace GameVoice.Core.Tests;

public class FakeEngine : ITtsEngine
{
    public string Name => "Fake";
    public bool IsAvailable => true;
    public bool IsSpeaking { get; set; }
    public List<(string Text, VoiceProfile Profile)> SpokenItems { get; } = [];
    public int StopCount { get; private set; }

    public string[] GetVoices() => ["FakeVoice"];

    public void Speak(string text, VoiceProfile profile)
    {
        SpokenItems.Add((text, profile));
    }

    public void Stop()
    {
        StopCount++;
    }
}

public class TtsManagerTests
{
    [Fact]
    public void Speak_Interrupt_StopsBeforeSpeaking()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "Test" });

        manager.Speak("Hello");

        Assert.Equal(1, engine.StopCount);
        Assert.Single(engine.SpokenItems);
        Assert.Equal("Hello", engine.SpokenItems[0].Text);
    }

    [Fact]
    public void Speak_UsesCorrectVoiceProfile()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        var femaleProfile = new VoiceProfile { VoiceName = "Female Voice", Rate = 3 };
        manager.SetVoiceProfile(VoiceType.Female, femaleProfile);

        manager.Speak("Hello", VoiceType.Female);

        Assert.Equal("Female Voice", engine.SpokenItems[0].Profile.VoiceName);
        Assert.Equal(3, engine.SpokenItems[0].Profile.Rate);
    }

    [Fact]
    public void Speak_FallsBackToNarrator_WhenTypeNotSet()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        var narratorProfile = new VoiceProfile { VoiceName = "Narrator" };
        manager.SetVoiceProfile(VoiceType.Narrator, narratorProfile);

        manager.Speak("Hello", VoiceType.Male);

        Assert.Equal("Narrator", engine.SpokenItems[0].Profile.VoiceName);
    }

    [Fact]
    public void Stop_ClearsQueueAndStopsEngine()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);

        manager.Stop();

        Assert.Equal(1, engine.StopCount);
    }
}
