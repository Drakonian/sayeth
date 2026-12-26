using System.IO;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Sayeth.App.ViewModels;
using Sayeth.Core.Config;
using Sayeth.Core.TTS;
using Sayeth.Runtime;

namespace Sayeth.App.Tests;

public sealed class MainViewModelTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sayeth_app_").FullName;
    private readonly List<EngineSettings> _requests = [];
    private readonly List<FakeEngine> _engines = [];
    private Func<CancellationToken, Task> _load = _ => Task.CompletedTask;

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class FakeEngine(string name) : ITtsEngine, IDisposable
    {
        public bool Disposed { get; private set; }
        public string Name => name;
        public bool IsAvailable => true;
        public bool IsSpeaking => false;
        public Action<Exception>? OnError { get; set; }
        public Action<string>? OnProgress { get; set; }
        public string[] GetVoices() => [];
        public void Speak(string text, VoiceProfile profile) { }
        public void Stop() { }
        public void Dispose() => Disposed = true;
    }

    private MainViewModel CreateViewModel(SayethConfig config)
    {
        config.AdapterSettings["nwn1LogFolder"] = _dir;
        ConfigManager.Save(config, Path.Combine(_dir, "config.json"));
        return new MainViewModel(action => action(), _dir, async (settings, ct) =>
        {
            _requests.Add(settings);
            await _load(ct);
            var engine = new FakeEngine(settings.EngineName);
            _engines.Add(engine);
            return engine;
        });
    }

    private void InstallPiperModels(params string[] keys)
    {
        foreach (var key in keys)
        {
            var dir = Directory.CreateDirectory(Path.Combine(_dir, "models", key)).FullName;
            File.WriteAllText(Path.Combine(dir, "model.json"), "{}");
        }
    }

    private static SayethConfig PiperConfig() => new()
    {
        TtsEngine = "Piper",
        VoiceProfiles =
        {
            [VoiceType.Male] = new VoiceProfile { VoiceName = "male" },
            [VoiceType.Female] = new VoiceProfile { VoiceName = "female" },
            [VoiceType.Narrator] = new VoiceProfile { VoiceName = "narrator" },
            [VoiceType.Protagonist] = new VoiceProfile { VoiceName = "hero" }
        }
    };

    [Fact]
    public void Piper_LoadsTheProtagonistsModelToo()
    {
        InstallPiperModels("male", "female", "narrator", "hero", "unused");
        using var vm = CreateViewModel(PiperConfig());

        vm.TestProtagonistVoiceCommand.Execute(null);

        Assert.Equal(["female", "hero", "male", "narrator"], Assert.Single(_requests).PiperModelKeys.Order());
    }

    [Fact]
    public void WhileAnEngineLoads_NoSecondLoadCanStart()
    {
        var loading = new TaskCompletionSource();
        _load = _ => loading.Task;
        using var vm = CreateViewModel(new SayethConfig { TtsEngine = "Qwen3" });

        vm.TestMaleVoiceCommand.Execute(null);

        Assert.True(vm.IsLoadingEngine);
        ICommand[] blocked = [vm.StartCommand, vm.TestMaleVoiceCommand, vm.TestFemaleVoiceCommand,
            vm.TestNarratorVoiceCommand, vm.TestProtagonistVoiceCommand, vm.DownloadPiperModelCommand];
        Assert.All(blocked, c => Assert.False(c.CanExecute(null)));
        Assert.False(vm.ReplayCommand.CanExecute(new DialogLogEntry("", "Hi", VoiceType.Male, "")));

        loading.SetResult();
        Assert.True(SpinWait.SpinUntil(() => !vm.IsBusy, 5000));
        Assert.True(vm.StartCommand.CanExecute(null));
    }

    [Fact]
    public void CancelLoad_WhileStarting_LeavesTheAppStoppedAndUsable()
    {
        _load = ct => Task.Delay(Timeout.Infinite, ct);
        using var vm = CreateViewModel(new SayethConfig { TtsEngine = "Kokoro" });

        vm.StartCommand.Execute(null);
        Assert.True(vm.CancelLoadCommand.CanExecute(null));
        vm.CancelLoadCommand.Execute(null);

        Assert.True(SpinWait.SpinUntil(() => !vm.IsBusy, 5000));
        Assert.False(vm.IsRunning);
        Assert.False(vm.IsLoadingEngine);
        Assert.Equal("Loading cancelled", vm.StatusText);
    }

    [Fact]
    public void CancelledLoadThatCompletesAnyway_IsDisposed()
    {
        var loading = new TaskCompletionSource();
        _load = _ => loading.Task;
        using var vm = CreateViewModel(new SayethConfig { TtsEngine = "Kokoro" });

        vm.TestMaleVoiceCommand.Execute(null);
        vm.CancelLoadCommand.Execute(null);
        loading.SetResult();

        Assert.True(SpinWait.SpinUntil(() => !vm.IsBusy, 5000));
        Assert.True(Assert.Single(_engines).Disposed);
    }

    [Fact]
    public void LanguageChange_LeavesEncodingToAutoDetection()
    {
        using var vm = CreateViewModel(new SayethConfig());
        vm.LogEncoding = "utf-8";

        vm.SelectedLanguage = "de";

        Assert.Equal("auto", vm.LogEncoding);
    }

    [Fact]
    public void RefreshVoices_KeepsTheChosenVoices()
    {
        InstallPiperModels("male", "female", "narrator", "hero");
        var kept = new List<string>();
        var thread = new Thread(() =>
        {
            using var vm = CreateViewModel(PiperConfig());
            BindVoice(vm, nameof(vm.SelectedMaleVoice));
            BindVoice(vm, nameof(vm.SelectedFemaleVoice));
            BindVoice(vm, nameof(vm.SelectedNarratorVoice));
            BindVoice(vm, nameof(vm.SelectedProtagonistVoice));

            InstallPiperModels("another");
            vm.RefreshVoices();
            Assert.Contains("another", vm.AvailableVoices);
            kept.AddRange([vm.SelectedMaleVoice, vm.SelectedFemaleVoice, vm.SelectedNarratorVoice, vm.SelectedProtagonistVoice]);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Equal(["male", "female", "narrator", "hero"], kept);
    }

    private static void BindVoice(MainViewModel vm, string property)
    {
        var box = new ComboBox { DataContext = vm };
        box.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(vm.AvailableVoices)));
        box.SetBinding(ComboBox.SelectedItemProperty, new Binding(property));
    }

    [Fact]
    public void FailedLoad_ShowsAsError_UntilTheNextStatus()
    {
        _load = _ => throw new InvalidOperationException("model file is missing");
        using var vm = CreateViewModel(new SayethConfig { TtsEngine = "Kokoro" });

        vm.TestMaleVoiceCommand.Execute(null);

        Assert.True(vm.HasError);
        Assert.Contains("model file is missing", vm.StatusText);

        vm.SaveCommand.Execute(null);

        Assert.False(vm.HasError);
    }

    [Fact]
    public void Silence_IsUnavailable_WhenNothingIsSpoken()
    {
        using var vm = CreateViewModel(new SayethConfig { TtsEngine = "Kokoro" });

        Assert.False(vm.StopSpeechCommand.CanExecute(null));
    }
}
