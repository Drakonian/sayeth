using System.Text;
using Sayeth.Core.TTS;
using Sayeth.TTS.Piper;

namespace Sayeth.Core.Tests;

public class PiperEngineTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _modelDir;

    public PiperEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"sayeth_piper_test_{Guid.NewGuid()}");
        _modelDir = Path.Combine(_tempDir, "models", "test-model", "test-model");
        Directory.CreateDirectory(_modelDir);

        // Create fake model files so Speak() gets past the file checks
        File.WriteAllText(Path.Combine(_modelDir, "test.onnx"), "fake");
        File.WriteAllText(Path.Combine(_modelDir, "test.onnx.json"), "{}");
    }

    private PiperEngine CreateEngine()
    {
        var mgr = new PiperModelManager(_tempDir);
        return new PiperEngine(mgr);
    }

    [Theory]
    [InlineData("Олена")]
    [InlineData("José")]
    public void CreateStartInfo_KeepsTheUserNameOutOfTheArguments(string userName)
    {
        var root = $@"C:\Users\{userName}\AppData\Roaming\Sayeth";
        var folder = $@"{root}\models\en_US-lessac-medium\en_US-lessac-medium";

        var info = PiperEngine.CreateStartInfo($@"{root}\piper\piper.exe",
            $@"{folder}\en_US-lessac-medium.onnx", $@"{folder}\en_US-lessac-medium.onnx.json", 1);

        Assert.True(Ascii.IsValid(info.Arguments), info.Arguments);
        Assert.Equal(folder, info.WorkingDirectory);
        Assert.Contains(@"--espeak_data ""..\..\..\piper\espeak-ng-data""", info.Arguments);
    }

    /// <summary>
    /// Fix #4: When piper.exe doesn't exist, OnError should fire
    /// instead of silently swallowing the exception.
    /// </summary>
    [Fact]
    public void Speak_OnError_FiresWhenPiperExeNotFound()
    {
        using var engine = CreateEngine();

        Exception? captured = null;
        var errorReceived = new ManualResetEventSlim(false);
        engine.OnError = ex =>
        {
            captured = ex;
            errorReceived.Set();
        };

        // SetModel with a fake VoiceModel pointing to our temp dir
        var model = new PiperSharp.Models.VoiceModel { ModelLocation = _modelDir };
        engine.SetModel("test-model", model);

        // Speak will try to run piper.exe which doesn't exist — should trigger OnError
        engine.Speak("Hello", new VoiceProfile { VoiceName = "test-model" });

        var fired = errorReceived.Wait(TimeSpan.FromSeconds(3));
        Assert.True(fired, "OnError callback was not invoked");
        Assert.NotNull(captured);
    }

    /// <summary>
    /// Fix #4: When OnError is not set, Speak should not throw
    /// even when piper.exe is missing.
    /// </summary>
    [Fact]
    public void Speak_NoOnError_DoesNotThrow()
    {
        using var engine = CreateEngine();

        var model = new PiperSharp.Models.VoiceModel { ModelLocation = _modelDir };
        engine.SetModel("test-model", model);

        // No OnError set — should not crash
        var ex = Record.Exception(() =>
        {
            engine.Speak("Hello", new VoiceProfile { VoiceName = "test-model" });
            Thread.Sleep(500); // give Task.Run time to execute
        });
        Assert.Null(ex);
    }

    /// <summary>
    /// Fix #3: Stop() should not throw and should be safe to call
    /// even when no process has been started.
    /// </summary>
    [Fact]
    public void Stop_WithNoActiveProcess_DoesNotThrow()
    {
        using var engine = CreateEngine();

        var ex = Record.Exception(() => engine.Stop());
        Assert.Null(ex);
    }

    /// <summary>
    /// Fix #3: Stop() should cancel inference and clean up
    /// without killing unrelated processes.
    /// </summary>
    [Fact]
    public void Stop_AfterSpeak_CancelsInference()
    {
        using var engine = CreateEngine();

        Exception? captured = null;
        engine.OnError = ex => captured = ex;

        var model = new PiperSharp.Models.VoiceModel { ModelLocation = _modelDir };
        engine.SetModel("test-model", model);

        engine.Speak("Hello", new VoiceProfile { VoiceName = "test-model" });

        // Stop immediately — should cancel the pending inference
        var ex2 = Record.Exception(() => engine.Stop());
        Assert.Null(ex2);

        // IsSpeaking should be false after stop
        Assert.False(engine.IsSpeaking);
    }

    /// <summary>
    /// Fix #3: Verify that calling Stop() multiple times is safe.
    /// </summary>
    [Fact]
    public void Stop_CalledMultipleTimes_DoesNotThrow()
    {
        using var engine = CreateEngine();

        var ex = Record.Exception(() =>
        {
            engine.Stop();
            engine.Stop();
            engine.Stop();
        });
        Assert.Null(ex);
    }

    /// <summary>
    /// Runs cmd.exe in piper's place: it ignores piper's arguments and
    /// executes the "spoken" text it receives on stdin.
    /// </summary>
    private PiperEngine CreateEngineWithFakePiper()
    {
        var piperDir = Path.Combine(_tempDir, "piper");
        Directory.CreateDirectory(piperDir);
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(piperDir, "piper.exe"));

        var engine = CreateEngine();
        engine.SetModel("test-model", new PiperSharp.Models.VoiceModel { ModelLocation = _modelDir });
        return engine;
    }

    [Fact]
    public void Speak_PiperFails_ReportsExitCodeAndStderr()
    {
        using var engine = CreateEngineWithFakePiper();
        var errors = new System.Collections.Concurrent.BlockingCollection<Exception>();
        engine.OnError = errors.Add;

        engine.Speak("echo broken model 1>&2 & exit 3", new VoiceProfile { VoiceName = "test-model" });

        Assert.True(errors.TryTake(out var error, TimeSpan.FromSeconds(10)), "OnError was not invoked");
        Assert.Contains("exit code 3", error.Message);
        Assert.Contains("broken model", error.Message);
    }

    [Fact]
    public void Speak_LoadsAnInstalledVoiceChosenAfterTheStart()
    {
        using var engine = CreateEngineWithFakePiper();
        var folder = Directory.CreateDirectory(Path.Combine(_tempDir, "models", "later", "later")).FullName;
        File.WriteAllText(Path.Combine(folder, "model.json"), "{}");

        engine.Speak("exit", new VoiceProfile { VoiceName = "not-installed" });
        Assert.False(engine.HasModel("not-installed"));

        engine.Speak("exit", new VoiceProfile { VoiceName = "later" });
        Assert.True(engine.HasModel("later"));
    }

    [Fact]
    public void Stop_KillsRunningPiper_WithoutReportingAnError()
    {
        using var engine = CreateEngineWithFakePiper();
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        engine.OnError = errors.Enqueue;
        var exe = Path.Combine(_tempDir, "piper", "piper.exe");
        var started = Path.Combine(_tempDir, "started");

        engine.Speak($"echo x>\"{started}\" & for /L %i in (0,0,1) do @rem", new VoiceProfile { VoiceName = "test-model" });
        Assert.True(SpinWait.SpinUntil(() => File.Exists(started), TimeSpan.FromSeconds(10)));

        engine.Stop();

        // Windows refuses to delete a running executable
        Assert.True(SpinWait.SpinUntil(() =>
        {
            try { File.Delete(exe); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }, TimeSpan.FromSeconds(10)), "piper is still running");
        Assert.Empty(errors);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }
}
