using GameVoice.Core.GameAdapter;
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

    [Fact]
    public void Speak_MultipleVoiceProfiles_RoutesCorrectly()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.SetVoiceProfile(VoiceType.Male, new VoiceProfile { VoiceName = "David" });
        manager.SetVoiceProfile(VoiceType.Female, new VoiceProfile { VoiceName = "Zira" });
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "Mark" });

        manager.Speak("Hello", VoiceType.Male);
        manager.Speak("World", VoiceType.Female);
        manager.Speak("Narration", VoiceType.Narrator);

        Assert.Equal(3, engine.SpokenItems.Count);
        Assert.Equal("David", engine.SpokenItems[0].Profile.VoiceName);
        Assert.Equal("Zira", engine.SpokenItems[1].Profile.VoiceName);
        Assert.Equal("Mark", engine.SpokenItems[2].Profile.VoiceName);
    }

    [Fact]
    public void Speak_Protagonist_FallsBackToNarrator_WhenNotSet()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "Narrator" });

        manager.Speak("My choice", VoiceType.Protagonist);

        Assert.Equal("Narrator", engine.SpokenItems[0].Profile.VoiceName);
    }

    [Fact]
    public void Speak_NoProfilesSet_UsesEmptyDefault()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.Speak("Hello", VoiceType.Male);

        Assert.Single(engine.SpokenItems);
        Assert.Equal("", engine.SpokenItems[0].Profile.VoiceName);
    }

    [Fact]
    public void GetVoiceProfile_ReturnsSetProfile()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);

        var profile = new VoiceProfile { VoiceName = "Test", Rate = 5, Volume = 80 };
        manager.SetVoiceProfile(VoiceType.Male, profile);

        var retrieved = manager.GetVoiceProfile(VoiceType.Male);
        Assert.NotNull(retrieved);
        Assert.Equal("Test", retrieved.VoiceName);
        Assert.Equal(5, retrieved.Rate);
        Assert.Equal(80, retrieved.Volume);
    }

    [Fact]
    public void GetVoiceProfile_ReturnsNull_WhenNotSet()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);

        Assert.Null(manager.GetVoiceProfile(VoiceType.Female));
    }

    [Fact]
    public void Speak_Interrupt_StopsMultipleTimes()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        manager.Speak("Line 1");
        manager.Speak("Line 2");
        manager.Speak("Line 3");

        Assert.Equal(3, engine.StopCount);
        Assert.Equal(3, engine.SpokenItems.Count);
    }

    [Fact]
    public void Speak_VoiceProfileRate_PassedToEngine()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V", Rate = 7, Volume = 50 });
        manager.Speak("Test");

        Assert.Equal(7, engine.SpokenItems[0].Profile.Rate);
        Assert.Equal(50, engine.SpokenItems[0].Profile.Volume);
    }

    [Fact]
    public void IsSpeaking_ReturnsFalse_Initially()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);

        Assert.False(manager.IsSpeaking);
    }

    [Fact]
    public void IsSpeaking_ReturnsTrue_WhenEngineSpeaking()
    {
        var engine = new FakeEngine { IsSpeaking = true };
        var manager = new TtsManager(engine);

        Assert.True(manager.IsSpeaking);
    }

    [Fact]
    public void SpeakSequence_EnqueuesAllSegments()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);

        manager.SetVoiceProfile(VoiceType.Female, new VoiceProfile { VoiceName = "Zira" });
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "Mark" });

        var segments = new List<TextSegment>
        {
            new("I know", VoiceType.Female),
            new("she smiles", VoiceType.Narrator),
            new("so what?", VoiceType.Female)
        };

        manager.SpeakSequence(segments);

        // Give the queue processor a moment to run
        Thread.Sleep(100);

        Assert.Equal(3, engine.SpokenItems.Count);
        Assert.Equal("I know", engine.SpokenItems[0].Text);
        Assert.Equal("Zira", engine.SpokenItems[0].Profile.VoiceName);
        Assert.Equal("she smiles", engine.SpokenItems[1].Text);
        Assert.Equal("Mark", engine.SpokenItems[1].Profile.VoiceName);
        Assert.Equal("so what?", engine.SpokenItems[2].Text);
        Assert.Equal("Zira", engine.SpokenItems[2].Profile.VoiceName);
    }

    [Fact]
    public void SpeakSequence_StopsCurrentSpeech()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);

        manager.SpeakSequence(new List<TextSegment>
        {
            new("Hello", VoiceType.Narrator)
        });

        Assert.True(engine.StopCount >= 1);
    }

    [Fact]
    public void SpeakSequence_EmptyList_DoesNothing()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);

        manager.SpeakSequence(new List<TextSegment>());

        Assert.Equal(0, engine.StopCount);
        Assert.Empty(engine.SpokenItems);
    }

    [Fact]
    public void SpeakSequence_FallsBackToNarrator_ForUnknownVoiceType()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "Narrator" });

        // Protagonist has no profile set — should fall back to Narrator
        manager.SpeakSequence(new List<TextSegment>
        {
            new("Hello", VoiceType.Protagonist)
        });

        Thread.Sleep(100);

        Assert.Single(engine.SpokenItems);
        Assert.Equal("Narrator", engine.SpokenItems[0].Profile.VoiceName);
    }

    [Fact]
    public void Speak_ConcurrentAccess_DoesNotThrow()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };
        manager.SetVoiceProfile(VoiceType.Male, new VoiceProfile { VoiceName = "David" });
        manager.SetVoiceProfile(VoiceType.Female, new VoiceProfile { VoiceName = "Zira" });

        // Simulate concurrent speaks from different threads
        var tasks = Enumerable.Range(0, 20).Select(i =>
            Task.Run(() => manager.Speak($"Line {i}", i % 2 == 0 ? VoiceType.Male : VoiceType.Female))
        ).ToArray();

        var ex = Record.Exception(() => Task.WaitAll(tasks));
        Assert.Null(ex);
    }

    // --- #6: Queue mode ---

    [Fact]
    public void Speak_Queue_DoesNotCallStop()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        manager.Speak("Hello");

        // Queue mode should not call Stop on the engine
        Assert.Equal(0, engine.StopCount);
    }

    [Fact]
    public void Speak_Queue_EnqueuesMultipleItems()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        manager.Speak("Line 1");
        manager.Speak("Line 2");
        manager.Speak("Line 3");

        // Give the queue processor time to run
        Thread.Sleep(200);

        Assert.Equal(3, engine.SpokenItems.Count);
        Assert.Equal("Line 1", engine.SpokenItems[0].Text);
        Assert.Equal("Line 2", engine.SpokenItems[1].Text);
        Assert.Equal("Line 3", engine.SpokenItems[2].Text);
    }

    [Fact]
    public void Speak_Queue_UsesCorrectVoiceProfiles()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };
        manager.SetVoiceProfile(VoiceType.Male, new VoiceProfile { VoiceName = "David" });
        manager.SetVoiceProfile(VoiceType.Female, new VoiceProfile { VoiceName = "Zira" });

        manager.Speak("Hello", VoiceType.Male);
        manager.Speak("World", VoiceType.Female);

        Thread.Sleep(200);

        Assert.Equal(2, engine.SpokenItems.Count);
        Assert.Equal("David", engine.SpokenItems[0].Profile.VoiceName);
        Assert.Equal("Zira", engine.SpokenItems[1].Profile.VoiceName);
    }

    [Fact]
    public void Stop_ClearsQueuedItems()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        manager.Speak("Line 1");
        manager.Speak("Line 2");

        // Stop should clear the queue and stop the engine
        manager.Stop();

        Assert.True(engine.StopCount >= 1);
        Assert.False(manager.IsSpeaking);
    }

    [Fact]
    public void IsSpeaking_TrueWhenQueueHasItems()
    {
        var engine = new FakeEngine { IsSpeaking = true };
        var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        // Engine is "speaking", so IsSpeaking should be true
        Assert.True(manager.IsSpeaking);
    }
}
