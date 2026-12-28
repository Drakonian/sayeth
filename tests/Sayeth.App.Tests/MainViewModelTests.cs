using System.IO;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Sayeth.App.Input;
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
    private bool _nwnRunning;

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class FakeEngine(string name) : ITtsEngine, IDisposable
    {
        public bool Disposed { get; private set; }
        public int StopCount { get; private set; }
        public string Name => name;
        public bool IsAvailable => true;
        public bool IsSpeaking => false;
        public Action<Exception>? OnError { get; set; }
        public Action<string>? OnProgress { get; set; }
        public string[] GetVoices() => [];
        public System.Collections.Concurrent.ConcurrentQueue<(string Text, VoiceProfile Profile)> Spoken { get; } = new();
        public void Speak(string text, VoiceProfile profile) => Spoken.Enqueue((text, profile));
        public void Stop() => StopCount++;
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
        }, () => _nwnRunning);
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

    private string WriteNwnSettings(bool chatLog)
    {
        Directory.CreateDirectory(Path.Combine(_dir, "logs"));
        var path = Path.Combine(_dir, "settings.tml");
        File.WriteAllText(path, $"[game.log.chat.all]\nenabled = {(chatLog ? "true" : "false")}\n");
        return path;
    }

    private MainViewModel StartNwn()
    {
        var vm = CreateViewModel(new SayethConfig { TtsEngine = "Kokoro" });
        vm.LogFilePath = Path.Combine(_dir, "logs");
        vm.StartCommand.Execute(null);
        Assert.True(SpinWait.SpinUntil(() => vm.IsRunning, 5000));
        return vm;
    }

    [Fact]
    public void Start_OffersToTurnOnTheChatLog_AndTurnsItOn()
    {
        var settings = WriteNwnSettings(chatLog: false);
        using var vm = StartNwn();

        Assert.True(vm.HasChatLogNotice);
        Assert.True(vm.CanTurnOnChatLog);

        vm.TurnOnChatLogCommand.Execute(null);

        Assert.False(vm.HasChatLogNotice);
        Assert.Contains("enabled = true", File.ReadAllText(settings));
        Assert.True(vm.IsRunning);
    }

    [Fact]
    public void ChatLog_IsNotTouched_WhileTheGameIsOpen()
    {
        var settings = WriteNwnSettings(chatLog: false);
        using var vm = StartNwn();
        _nwnRunning = true;

        vm.TurnOnChatLogCommand.Execute(null);

        Assert.Contains("still open", vm.ChatLogNotice);
        Assert.True(vm.CanTurnOnChatLog);
        Assert.Contains("enabled = false", File.ReadAllText(settings));
    }

    [Fact]
    public void Start_SaysNothing_WhenTheChatLogIsOn()
    {
        WriteNwnSettings(chatLog: true);
        using var vm = StartNwn();

        Assert.False(vm.HasChatLogNotice);
    }

    [Fact]
    public void Start_WithoutTheGamesSettings_ExplainsButOffersNoChange()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "logs"));
        using var vm = StartNwn();

        Assert.True(vm.HasChatLogNotice);
        Assert.False(vm.CanTurnOnChatLog);
    }

    [Fact]
    public void ChatLogNotice_GoesAway_WithTheGameItIsAbout()
    {
        WriteNwnSettings(chatLog: false);
        using var vm = StartNwn();

        vm.SelectedGame = "Morrowind";

        Assert.False(vm.HasChatLogNotice);
    }

    [Fact]
    public void ReadOnlySettings_AreReported_AndLeftAsTheyWere()
    {
        var settings = WriteNwnSettings(chatLog: false);
        File.SetAttributes(settings, FileAttributes.ReadOnly);
        try
        {
            using var vm = StartNwn();

            vm.TurnOnChatLogCommand.Execute(null);

            Assert.Contains("could not be changed", vm.ChatLogNotice);
            Assert.Contains("enabled = false", File.ReadAllText(settings));
        }
        finally
        {
            File.SetAttributes(settings, FileAttributes.Normal);
        }
    }

    private VoiceProfile ProfileOfNextLine()
    {
        var engine = Assert.Single(_engines);
        engine.Spoken.Clear();
        File.AppendAllText(Path.Combine(_dir, "logs", "nwclientLog1.txt"),
            "[CHAT WINDOW TEXT] [Sat Mar  7 00:45:12] Bob: Hello there.\n");
        Assert.True(SpinWait.SpinUntil(() => !engine.Spoken.IsEmpty, 5000), "the line was not spoken");
        return engine.Spoken.First().Profile;
    }

    [Fact]
    public void VoiceSettings_ChangedWhileRunning_ApplyToTheNextLine()
    {
        WriteNwnSettings(chatLog: true);
        using var vm = StartNwn();

        vm.SpeechVolume = 35;
        vm.SpeechRate = 4;
        vm.SelectedMaleVoice = "am_michael";

        var profile = ProfileOfNextLine();
        Assert.Equal((35, 4, "am_michael"), (profile.Volume, profile.Rate, profile.VoiceName));
    }

    [Fact]
    public void AnotherEngineSelectedWhileRunning_LeavesTheRunningOneItsVoices()
    {
        WriteNwnSettings(chatLog: true);
        using var vm = StartNwn();
        var voice = vm.SelectedMaleVoice;

        vm.SelectedEngine = "Supertonic";

        Assert.NotEqual(voice, vm.SelectedMaleVoice);
        Assert.Equal(voice, ProfileOfNextLine().VoiceName);
    }

    [Fact]
    public void SettingsThatCannotBeSaved_AreReported_AndDoNotKeepTheAppFromStarting()
    {
        WriteNwnSettings(chatLog: true);
        using var vm = CreateViewModel(new SayethConfig { TtsEngine = "Kokoro" });
        var config = Path.Combine(_dir, "config.json");
        File.SetAttributes(config, FileAttributes.ReadOnly);
        try
        {
            vm.SaveCommand.Execute(null);
            Assert.True(vm.HasError);
            Assert.Contains("could not be saved", vm.StatusText);

            vm.StartCommand.Execute(null);
            Assert.True(SpinWait.SpinUntil(() => vm.IsRunning, 5000));
        }
        finally
        {
            File.SetAttributes(config, FileAttributes.Normal);
        }
    }

    [Fact]
    public void GameProblem_OutlastsOtherStatuses_AndEndsWithStop()
    {
        WriteNwnSettings(chatLog: true);
        using var vm = StartNwn();

        vm.OnGameProblem("This version of the game is not supported.");
        vm.SaveCommand.Execute(null);
        Assert.True(vm.HasGameProblem);

        vm.StopCommand.Execute(null);
        Assert.False(vm.HasGameProblem);

        vm.OnGameProblem("too late");
        Assert.False(vm.HasGameProblem);
    }

    private static readonly KeyCombo CtrlF9 = new(0x43, KeyModifiers.Ctrl);
    private static readonly KeyCombo Esc = new(0x01);
    private static readonly KeyCombo Enter = new(0x1C);

    private static void Press(MainViewModel vm, KeyCombo key)
    {
        vm.OnKey(new KeyStroke(key, IsDown: true));
        vm.OnKey(new KeyStroke(key, IsDown: false));
    }

    private KeyCombo SavedSkipKey(MainViewModel vm)
    {
        vm.SaveConfig();
        return ConfigManager.Load(Path.Combine(_dir, "config.json")).SkipKey;
    }

    [Fact]
    public void SkipKey_EndsTheLine_OncePerPress()
    {
        using var vm = CreateViewModel(new SayethConfig { TtsEngine = "Kokoro", SkipKey = CtrlF9 });
        vm.TestMaleVoiceCommand.Execute(null);
        var engine = Assert.Single(_engines);
        var before = engine.StopCount;

        Press(vm, CtrlF9 with { Modifiers = KeyModifiers.None });
        Press(vm, KeyCombo.ScrollLock);
        Assert.Equal(before, engine.StopCount);

        vm.OnKey(new KeyStroke(CtrlF9, IsDown: true));
        vm.OnKey(new KeyStroke(CtrlF9, IsDown: true));
        Assert.Equal(before + 1, engine.StopCount);

        vm.OnKey(new KeyStroke(CtrlF9, IsDown: false));
        Press(vm, CtrlF9);
        Assert.Equal(before + 2, engine.StopCount);
    }

    [Fact]
    public void SkipKey_BeforeAnEngineIsLoaded_DoesNothing()
    {
        using var vm = CreateViewModel(new SayethConfig());

        Press(vm, KeyCombo.ScrollLock);

        Assert.Empty(_engines);
    }

    [Fact]
    public void ChoosingASkipKey_TakesTheNextKey_AndSavesIt()
    {
        using var vm = CreateViewModel(new SayethConfig());

        vm.ChooseSkipKeyCommand.Execute(null);
        // Ctrl may be let go before the key itself
        vm.OnKey(new KeyStroke(CtrlF9, IsDown: true));
        Assert.True(vm.IsChoosingSkipKey);
        vm.OnKey(new KeyStroke(CtrlF9 with { Modifiers = KeyModifiers.None }, IsDown: false));

        Assert.False(vm.IsChoosingSkipKey);
        Assert.Equal("Ctrl + F9", vm.SkipKeyText);
        Assert.Equal(CtrlF9, SavedSkipKey(vm));
    }

    [Fact]
    public void ChoosingASkipKey_IsCancelledByEsc()
    {
        using var vm = CreateViewModel(new SayethConfig { SkipKey = CtrlF9 });

        vm.ChooseSkipKeyCommand.Execute(null);
        Press(vm, Esc);

        Assert.False(vm.IsChoosingSkipKey);
        Assert.Equal(CtrlF9, SavedSkipKey(vm));
    }

    [Fact]
    public void ChoosingASkipKey_IgnoresTheEnterThatStartedIt()
    {
        using var vm = CreateViewModel(new SayethConfig());

        vm.OnKey(new KeyStroke(Enter, IsDown: true));
        vm.ChooseSkipKeyCommand.Execute(null);
        vm.OnKey(new KeyStroke(Enter, IsDown: true));
        vm.OnKey(new KeyStroke(Enter, IsDown: false));
        Assert.True(vm.IsChoosingSkipKey);

        Press(vm, Enter);
        Assert.Equal(Enter, SavedSkipKey(vm));
    }
}
