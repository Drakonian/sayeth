using System.Diagnostics;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;

namespace Sayeth.Core.Tests;

public class FakeEngine : ITtsEngine
{
    private readonly object _lock = new();
    private readonly List<(string Text, VoiceProfile Profile)> _spokenItems = [];

    public string Name => "Fake";
    public bool IsAvailable => true;
    public bool IsSpeaking { get; set; }
    // Lets a test step through utterances: each Speak holds IsSpeaking until the test clears it
    public bool HoldWhileSpeaking { get; init; }
    public int StopCount { get; private set; }
    public Action<Exception>? OnError { get; set; }
    public Action<string>? OnProgress { get; set; }

    public List<(string Text, VoiceProfile Profile)> SpokenItems
    {
        get { lock (_lock) return [.. _spokenItems]; }
    }

    public string[] GetVoices() => ["FakeVoice"];

    public void Speak(string text, VoiceProfile profile)
    {
        lock (_lock) _spokenItems.Add((text, profile));
        if (HoldWhileSpeaking) IsSpeaking = true;
    }

    public void Stop()
    {
        lock (_lock) StopCount++;
    }
}

public class TtsManagerTests
{
    /// <summary>
    /// All speech runs on the manager's background worker, so tests poll
    /// for the expected engine state instead of asserting immediately.
    /// </summary>
    private static void WaitFor(Func<bool> condition, int timeoutMs = 2000)
    {
        var sw = Stopwatch.StartNew();
        while (!condition() && sw.ElapsedMilliseconds < timeoutMs)
            Thread.Sleep(10);
    }

    [Fact]
    public void Speak_Interrupt_StopsBeforeSpeaking()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "Test" });

        manager.Speak("Hello");

        // Stop is called synchronously inside Speak, before the worker speaks
        Assert.Equal(1, engine.StopCount);

        WaitFor(() => engine.SpokenItems.Count == 1);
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

        WaitFor(() => engine.SpokenItems.Count == 1);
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

        WaitFor(() => engine.SpokenItems.Count == 1);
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

        // Interrupt mode drops not-yet-spoken lines, so wait for each one
        manager.Speak("Hello", VoiceType.Male);
        WaitFor(() => engine.SpokenItems.Count == 1);
        manager.Speak("World", VoiceType.Female);
        WaitFor(() => engine.SpokenItems.Count == 2);
        manager.Speak("Narration", VoiceType.Narrator);
        WaitFor(() => engine.SpokenItems.Count == 3);

        Assert.Equal(3, engine.SpokenItems.Count);
        Assert.Equal("David", engine.SpokenItems[0].Profile.VoiceName);
        Assert.Equal("Zira", engine.SpokenItems[1].Profile.VoiceName);
        Assert.Equal("Mark", engine.SpokenItems[2].Profile.VoiceName);
    }

    [Fact]
    public void Speak_Interrupt_ReplacesQueuedLine()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        // Rapid-fire interrupts: each call clears whatever is still queued.
        // The final line must always be spoken.
        manager.Speak("Line 1");
        manager.Speak("Line 2");
        manager.Speak("Line 3");

        WaitFor(() => engine.SpokenItems.Any(i => i.Text == "Line 3"));
        Assert.Equal(3, engine.StopCount);
        Assert.Equal("Line 3", engine.SpokenItems[^1].Text);
    }

    [Fact]
    public void Speak_Protagonist_FallsBackToNarrator_WhenNotSet()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "Narrator" });

        manager.Speak("My choice", VoiceType.Protagonist);

        WaitFor(() => engine.SpokenItems.Count == 1);
        Assert.Equal("Narrator", engine.SpokenItems[0].Profile.VoiceName);
    }

    [Fact]
    public void Speak_NoProfilesSet_UsesEmptyDefault()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.Speak("Hello", VoiceType.Male);

        WaitFor(() => engine.SpokenItems.Count == 1);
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
    public void Speak_VoiceProfileRate_PassedToEngine()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V", Rate = 7, Volume = 50 });
        manager.Speak("Test");

        WaitFor(() => engine.SpokenItems.Count == 1);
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

        WaitFor(() => engine.SpokenItems.Count == 3);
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

        WaitFor(() => engine.SpokenItems.Count == 1);
        Assert.Single(engine.SpokenItems);
        Assert.Equal("Narrator", engine.SpokenItems[0].Profile.VoiceName);
    }

    [Fact]
    public void SpeakSequence_QueueMode_DoesNotInterrupt()
    {
        var engine = new FakeEngine { HoldWhileSpeaking = true };
        using var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };

        manager.Speak("First");
        WaitFor(() => engine.SpokenItems.Count == 1);
        manager.SpeakSequence([new TextSegment("Second", VoiceType.Narrator), new TextSegment("Third", VoiceType.Narrator)]);
        Assert.Equal(0, engine.StopCount);

        for (var spoken = 1; spoken < 3; spoken++)
        {
            engine.IsSpeaking = false;
            WaitFor(() => engine.SpokenItems.Count == spoken + 1);
        }
        Assert.Equal(["First", "Second", "Third"], engine.SpokenItems.Select(i => i.Text));
    }

    [Fact]
    public void SkipLine_DropsTheRestOfTheLine_AndGoesOnWithTheNext()
    {
        var engine = new FakeEngine { HoldWhileSpeaking = true };
        using var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };
        manager.SpeakSequence([new TextSegment("One", VoiceType.Male), new TextSegment("she smiles", VoiceType.Narrator)]);
        manager.SpeakSequence([new TextSegment("Two", VoiceType.Male), new TextSegment("she nods", VoiceType.Narrator)]);
        WaitFor(() => engine.SpokenItems.Count == 1);

        manager.SkipLine();
        Assert.Equal(1, engine.StopCount);

        for (var spoken = 1; spoken < 3; spoken++)
        {
            engine.IsSpeaking = false;
            WaitFor(() => engine.SpokenItems.Count == spoken + 1);
        }
        Assert.Equal(["One", "Two", "she nods"], engine.SpokenItems.Select(i => i.Text));
    }

    [Fact]
    public void SkipLine_WhenNothingIsSpoken_LeavesTheNextLineAlone()
    {
        var engine = new FakeEngine();
        using var manager = new TtsManager(engine);

        manager.SkipLine();
        manager.Speak("Hello");

        WaitFor(() => engine.SpokenItems.Count == 1);
        Assert.Equal("Hello", Assert.Single(engine.SpokenItems).Text);
    }

    private sealed class SlowStopEngine : ITtsEngine
    {
        public volatile string? Current;
        public string Name => "SlowStop";
        public bool IsAvailable => true;
        public bool IsSpeaking => Current != null;
        public Action<Exception>? OnError { get; set; }
        public Action<string>? OnProgress { get; set; }
        public string[] GetVoices() => [];
        public void Speak(string text, VoiceProfile profile) => Current = text;

        public void Stop()
        {
            Thread.Sleep(150);
            Current = null;
        }
    }

    [Fact]
    public void Speak_Interrupt_NeverCancelsItsOwnLine()
    {
        var engine = new SlowStopEngine();
        using var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.Speak("Old");
        WaitFor(() => engine.Current == "Old");
        // The worker notices the line has ended while the next Speak is inside Stop
        engine.Current = null;
        manager.Speak("New");

        WaitFor(() => engine.Current == "New");
        Assert.Equal("New", engine.Current);
    }

    [Fact]
    public async Task Speak_ConcurrentAccess_DoesNotThrow()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };
        manager.SetVoiceProfile(VoiceType.Male, new VoiceProfile { VoiceName = "David" });
        manager.SetVoiceProfile(VoiceType.Female, new VoiceProfile { VoiceName = "Zira" });

        // Simulate concurrent speaks from different threads
        var tasks = Enumerable.Range(0, 20).Select(i =>
            Task.Run(() => manager.Speak($"Line {i}", i % 2 == 0 ? VoiceType.Male : VoiceType.Female))
        ).ToArray();

        var ex = await Record.ExceptionAsync(() => Task.WhenAll(tasks));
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

        WaitFor(() => engine.SpokenItems.Count == 3);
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

        WaitFor(() => engine.SpokenItems.Count == 2);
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

    /// <summary>
    /// Regression: an item enqueued exactly while the worker was shutting down
    /// used to be stranded in the queue until the next Speak call (lost wakeup).
    /// Hammer the enqueue/drain boundary and verify nothing is ever lost.
    /// </summary>
    [Fact]
    public void Speak_Queue_ConcurrentEnqueues_NothingStranded()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        const int total = 200;
        Parallel.For(0, total, i => manager.Speak($"Line {i}"));

        WaitFor(() => engine.SpokenItems.Count == total, timeoutMs: 10_000);
        Assert.Equal(total, engine.SpokenItems.Count);
    }

    [Fact]
    public void Dispose_StopsEngine_AndIsIdempotent()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine);

        manager.Dispose();
        manager.Dispose();

        Assert.Equal(1, engine.StopCount);
    }

    [Fact]
    public void Speak_AfterDispose_IsNoOp()
    {
        var engine = new FakeEngine();
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        manager.Dispose();
        manager.Speak("Hello");
        manager.SpeakSequence([new TextSegment("World", VoiceType.Narrator)]);

        Thread.Sleep(100);
        Assert.Empty(engine.SpokenItems);
        // Only Dispose's own engine Stop — Speak after dispose must not touch the engine
        Assert.Equal(1, engine.StopCount);
    }

    [Fact]
    public void Dispose_WhileEngineSpeaking_UnblocksWorker()
    {
        // Engine reports IsSpeaking forever; without cancellation the worker
        // would sit in its poll loop for up to two minutes
        var engine = new FakeEngine { IsSpeaking = true };
        var manager = new TtsManager(engine) { Mode = SpeakMode.Queue };
        manager.SetVoiceProfile(VoiceType.Narrator, new VoiceProfile { VoiceName = "V" });

        manager.Speak("Line 1");
        WaitFor(() => engine.SpokenItems.Count == 1);

        manager.Speak("Line 2");
        manager.Dispose();

        // The queued second line must never be spoken once disposed
        Thread.Sleep(200);
        Assert.Single(engine.SpokenItems);
    }

    [Fact]
    public void SpeakingVoice_IsNullBeforeAnythingIsSpoken()
    {
        var manager = new TtsManager(new FakeEngine());

        Assert.Null(manager.SpeakingVoice);
    }

    [Fact]
    public void SpeakingVoice_ReportsRoleWhileSpeaking_ThenClears()
    {
        var engine = new FakeEngine { IsSpeaking = true };
        var manager = new TtsManager(engine) { Mode = SpeakMode.Interrupt };

        manager.Speak("Welcome to Neverwinter", VoiceType.Female);
        WaitFor(() => engine.SpokenItems.Count == 1);
        Assert.Equal(VoiceType.Female, manager.SpeakingVoice);

        engine.IsSpeaking = false;
        WaitFor(() => manager.SpeakingVoice == null);
        Assert.Null(manager.SpeakingVoice);
    }

    [Fact]
    public void SpeakingVoice_FollowsSegmentRoles()
    {
        var engine = new FakeEngine { HoldWhileSpeaking = true };
        var manager = new TtsManager(engine);

        manager.SpeakSequence(
        [
            new TextSegment("She smiles.", VoiceType.Narrator),
            new TextSegment("Welcome.", VoiceType.Female)
        ]);
        WaitFor(() => engine.SpokenItems.Count == 1);
        Assert.Equal(VoiceType.Narrator, manager.SpeakingVoice);

        engine.IsSpeaking = false;
        WaitFor(() => engine.SpokenItems.Count == 2);
        Assert.Equal(VoiceType.Female, manager.SpeakingVoice);

        engine.IsSpeaking = false;
        WaitFor(() => manager.SpeakingVoice == null);
        Assert.Null(manager.SpeakingVoice);
    }

    [Fact]
    public void SpeakingVoice_ClearsOnDispose()
    {
        var engine = new FakeEngine { IsSpeaking = true };
        var manager = new TtsManager(engine);

        manager.Speak("Hello", VoiceType.Male);
        WaitFor(() => engine.SpokenItems.Count == 1);
        manager.Dispose();

        Assert.Null(manager.SpeakingVoice);
    }
}
