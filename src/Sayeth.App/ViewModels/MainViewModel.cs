using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Sayeth.App.Input;
using Sayeth.Core.Config;
using Sayeth.Core.GameAdapter;
using Sayeth.Core.TTS;
using Sayeth.Games.NWN1;
using Sayeth.Runtime;
using Sayeth.TTS.Piper;
using Sayeth.TTS.Qwen3;
using Sayeth.TTS.Supertonic;

namespace Sayeth.App.ViewModels;

public class MainViewModel : BaseViewModel, IDisposable
{
    private readonly string _configDir;
    private readonly string _configPath;
    // UI-thread marshaller — engine/adapter callbacks arrive on background
    // threads; injectable so tests can run the ViewModel without WPF
    private readonly Action<Action> _dispatch;
    private readonly Func<EngineSettings, CancellationToken, Task<ITtsEngine>> _createEngine;
    private readonly Func<bool> _isNwnRunning;
    private SayethConfig _config;

    // State
    private bool _isRunning;
    private string _statusText = "Stopped";
    private bool _hasError;
    private string _lastDialog = "";

    // TTS Settings
    private string _selectedEngine = "SAPI";
    private string _selectedMaleVoice = "";
    private string _selectedFemaleVoice = "";
    private string _selectedNarratorVoice = "";
    private string _selectedProtagonistVoice = "";
    private int _speechRate;
    private int _speechVolume = 100;
    private string _piperModel = "en_US-lessac-medium";
    private string _piperStatus = "";
    private string _selectedQwen3Model = Qwen3Model.Small.Key;
    private string _qwen3Status = "";

    private const int EscScanCode = 0x01;
    private KeyCombo _skipKey = KeyCombo.ScrollLock;
    private bool _isChoosingSkipKey;
    private KeyCombo? _skipKeyCandidate;
    private int _heldScanCode;

    // General Settings
    private string _selectedLanguage = "en";
    private string _selectedGame = "NWN1";

    // Game Settings
    private string _logFilePath = "";
    private string _logEncoding = "auto";
    private bool _readPlayerChoices;
    private bool _readSystemMessages;
    private string? _gameProblem;
    private string? _chatLogNotice;
    private bool _canTurnOnChatLog;

    // Runtime objects
    private ITtsEngine? _engine;
    private IDisposable? _engineDisposable;
    private TtsManager? _ttsManager;
    private IGameAdapter? _adapter;

    // TtsManager.SpeakingVoice has no change event; sampling it off the UI thread
    // and marshalling only changes avoids ordering races between worker callbacks
    private const int SpeakingPollMs = 100;
    private readonly Timer _speakingPoll;
    private VoiceType? _polledVoice;
    private VoiceType? _speakingVoice;

    private CancellationTokenSource? _engineLoadCts;
    private bool _isRefreshingVoices;
    private bool _disposed;

    public MainViewModel() : this(null) { }

    internal MainViewModel(
        Action<Action>? dispatch,
        string? configDir = null,
        Func<EngineSettings, CancellationToken, Task<ITtsEngine>>? createEngine = null,
        Func<bool>? isNwnRunning = null)
    {
        _createEngine = createEngine ?? TtsEngineFactory.CreateAsync;
        _isNwnRunning = isNwnRunning ?? Nwn1Adapter.IsGameRunning;
        // Application.Current is null once shutdown begins, while timer callbacks may still be in flight
        _dispatch = dispatch ?? (action => Application.Current?.Dispatcher.BeginInvoke(action));
        _configDir = configDir ?? App.DataFolder;
        _configPath = Path.Combine(_configDir, "config.json");
        _config = ConfigManager.Load(_configPath);

        // One operation at a time: two engine loads running together would
        // collide on the same download, and one of the engines would leak
        StartCommand = new AsyncRelayCommand(StartAsync, () => !IsRunning && !IsBusy);
        StopCommand = new RelayCommand(Stop, () => IsRunning);
        StopSpeechCommand = new RelayCommand(StopSpeech, () => IsSpeaking);
        ChooseSkipKeyCommand = new RelayCommand(() => IsChoosingSkipKey = !IsChoosingSkipKey);
        CancelLoadCommand = new RelayCommand(CancelLoad, () => IsLoadingEngine);
        TestMaleVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Male), () => !IsBusy);
        TestFemaleVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Female), () => !IsBusy);
        TestNarratorVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Narrator), () => !IsBusy);
        TestProtagonistVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Protagonist), () => !IsBusy);
        SaveCommand = new RelayCommand(SaveConfig);
        OpenLogFolderCommand = new RelayCommand(OpenLogFolder);
        InstallPiperCommand = new AsyncRelayCommand(InstallPiper, () => !IsBusy);
        DownloadPiperModelCommand = new AsyncRelayCommand(DownloadPiperModel, () => !IsBusy);
        FetchPiperModelsCommand = new AsyncRelayCommand(FetchPiperModels, () => !IsBusy);
        BrowseLogPathCommand = new RelayCommand(BrowseLogPath);
        TurnOnChatLogCommand = new RelayCommand(TurnOnChatLog);
        ReplayCommand = new AsyncRelayCommand<DialogLogEntry>(Replay, () => !IsBusy);

        LoadFromConfig();
        RefreshVoices();

        _speakingPoll = new Timer(PollSpeakingVoice, null, SpeakingPollMs, SpeakingPollMs);
    }

    // Properties
    public bool IsRunning { get => _isRunning; set { SetProperty(ref _isRunning, value); OnPropertyChanged(nameof(IsStopped)); } }
    public bool IsStopped => !_isRunning;
    private bool _isBusy;
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }
    private bool _isLoadingEngine;
    public bool IsLoadingEngine { get => _isLoadingEngine; private set => SetProperty(ref _isLoadingEngine, value); }
    public string StatusText { get => _statusText; set { SetProperty(ref _statusText, value); HasError = false; } }
    public bool HasError { get => _hasError; private set => SetProperty(ref _hasError, value); }
    public string LastDialog { get => _lastDialog; set => SetProperty(ref _lastDialog, value); }

    public VoiceType? SpeakingVoice
    {
        get => _speakingVoice;
        private set
        {
            if (!SetProperty(ref _speakingVoice, value)) return;
            OnPropertyChanged(nameof(IsSpeaking));
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public bool IsSpeaking => _speakingVoice != null;

    public string SelectedEngine
    {
        get => _selectedEngine;
        set
        {
            if (SetProperty(ref _selectedEngine, value))
            {
                OnPropertyChanged(nameof(IsSapiEngine));
                OnPropertyChanged(nameof(IsPiperEngine));
                OnPropertyChanged(nameof(IsKokoroEngine));
                OnPropertyChanged(nameof(IsSupertonicEngine));
                OnPropertyChanged(nameof(IsQwen3Engine));
                RefreshVoices();
            }
        }
    }
    public string[] EngineOptions => TtsEngineFactory.EngineNames;
    public bool IsSapiEngine => SelectedEngine == "SAPI";
    public bool IsPiperEngine => SelectedEngine == "Piper";
    public bool IsKokoroEngine => SelectedEngine == "Kokoro";
    public bool IsSupertonicEngine => SelectedEngine == "Supertonic";
    public bool IsQwen3Engine => SelectedEngine == "Qwen3";

    public ObservableCollection<string> AvailableVoices { get; } = new();
    public string SelectedMaleVoice { get => _selectedMaleVoice; set { if (SetProperty(ref _selectedMaleVoice, value)) OnVoiceSettingChanged(); } }
    public string SelectedFemaleVoice { get => _selectedFemaleVoice; set { if (SetProperty(ref _selectedFemaleVoice, value)) OnVoiceSettingChanged(); } }
    public string SelectedNarratorVoice { get => _selectedNarratorVoice; set { if (SetProperty(ref _selectedNarratorVoice, value)) OnVoiceSettingChanged(); } }
    public string SelectedProtagonistVoice { get => _selectedProtagonistVoice; set { if (SetProperty(ref _selectedProtagonistVoice, value)) OnVoiceSettingChanged(); } }
    public int SpeechRate { get => _speechRate; set { if (SetProperty(ref _speechRate, value)) OnVoiceSettingChanged(); } }
    public int SpeechVolume { get => _speechVolume; set { if (SetProperty(ref _speechVolume, value)) OnVoiceSettingChanged(); } }

    public string SkipKeyText => IsChoosingSkipKey ? "Press a key, or Esc to cancel" : KeyComboText.Describe(_skipKey);
    public bool IsChoosingSkipKey
    {
        get => _isChoosingSkipKey;
        set
        {
            _skipKeyCandidate = null;
            if (SetProperty(ref _isChoosingSkipKey, value)) OnPropertyChanged(nameof(SkipKeyText));
        }
    }

    public string PiperModel
    {
        get => _piperModel;
        set => SetProperty(ref _piperModel, value != null ? PiperCatalog.ToModelKey(value) : "");
    }
    public string PiperStatus { get => _piperStatus; set => SetProperty(ref _piperStatus, value); }
    public ObservableCollection<string> PiperAvailableModels { get; } = new();

    public string[] Qwen3ModelOptions => Qwen3Model.All.Select(m => m.Key).ToArray();
    public string SelectedQwen3Model
    {
        get => _selectedQwen3Model;
        set
        {
            if (SetProperty(ref _selectedQwen3Model, Qwen3Model.FromKey(value).Key))
                RefreshQwen3Status();
        }
    }
    public string Qwen3Status { get => _qwen3Status; set => SetProperty(ref _qwen3Status, value); }

    public string SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (SetProperty(ref _selectedLanguage, value))
                OnLanguageChanged();
        }
    }
    public string SelectedLanguageDisplay
    {
        get => Languages.FirstOrDefault(l => l.Code == _selectedLanguage).Name ?? "English";
        set
        {
            var code = Languages.FirstOrDefault(l => l.Name == value).Code ?? "en";
            SelectedLanguage = code;
            OnPropertyChanged();
        }
    }

    public static readonly (string Code, string Name)[] Languages =
    [
        ("en", "English"), ("uk", "Ukrainian"),
        ("de", "German"), ("fr", "French"), ("es", "Spanish"), ("ru", "Russian"),
        ("pt", "Portuguese"), ("it", "Italian"),
        ("pl", "Polish"), ("cs", "Czech"), ("nl", "Dutch"), ("sv", "Swedish"),
        ("da", "Danish"), ("no", "Norwegian"), ("fi", "Finnish"), ("hu", "Hungarian"),
        ("ro", "Romanian"), ("el", "Greek"), ("tr", "Turkish"), ("ar", "Arabic"),
        ("zh", "Chinese"), ("ja", "Japanese"), ("ko", "Korean"), ("vi", "Vietnamese")
    ];
    public string[] LanguageDisplayNames => Languages.Select(l => l.Name).ToArray();

    public string LogFilePath { get => _logFilePath; set { if (SetProperty(ref _logFilePath, value)) ChatLogNotice = null; } }
    public string LogEncoding { get => _logEncoding; set => SetProperty(ref _logEncoding, value); }
    public string[] EncodingOptions => ["auto", "utf-8", "windows-1251"];
    public bool ReadPlayerChoices { get => _readPlayerChoices; set => SetProperty(ref _readPlayerChoices, value); }
    public bool ReadSystemMessages { get => _readSystemMessages; set => SetProperty(ref _readSystemMessages, value); }

    // Game selection
    public string SelectedGame
    {
        get => _selectedGame;
        set { if (SetProperty(ref _selectedGame, value)) { ChatLogNotice = null; OnPropertyChanged(nameof(IsNwn1)); OnPropertyChanged(nameof(IsInfinityEngine)); OnPropertyChanged(nameof(IsMorrowind)); OnPropertyChanged(nameof(IsFallout)); OnPropertyChanged(nameof(IsShadowrun)); } }
    }
    public GameOption[] GameOptions => GameAdapterFactory.Games;
    public bool IsNwn1 => SelectedGame == "NWN1";
    public bool IsInfinityEngine => SelectedGame is "BG:EE" or "BG2:EE" or "IWD:EE" or "PST:EE";
    public bool IsMorrowind => SelectedGame == "Morrowind";
    public bool IsFallout => SelectedGame is "Fallout1" or "Fallout2";
    public bool IsShadowrun => SelectedGame == "Dragonfall";

    /// <summary>Why the running adapter can't read the game; null when it can or is still waiting for it.</summary>
    public string? GameProblem
    {
        get => _gameProblem;
        private set
        {
            if (!SetProperty(ref _gameProblem, value)) return;
            OnPropertyChanged(nameof(HasGameProblem));
            if (value != null) Trace.WriteLine($"Game problem: {value}");
        }
    }
    public bool HasGameProblem => _gameProblem != null;

    public string? ChatLogNotice
    {
        get => _chatLogNotice;
        private set { if (SetProperty(ref _chatLogNotice, value)) OnPropertyChanged(nameof(HasChatLogNotice)); }
    }
    public bool HasChatLogNotice => _chatLogNotice != null;
    public bool CanTurnOnChatLog { get => _canTurnOnChatLog; private set => SetProperty(ref _canTurnOnChatLog, value); }

    public ObservableCollection<DialogLogEntry> DialogLog { get; } = new();

    // Commands
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand StopSpeechCommand { get; }
    public ICommand ChooseSkipKeyCommand { get; }
    public ICommand CancelLoadCommand { get; }
    public ICommand TestMaleVoiceCommand { get; }
    public ICommand TestFemaleVoiceCommand { get; }
    public ICommand TestNarratorVoiceCommand { get; }
    public ICommand TestProtagonistVoiceCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand OpenLogFolderCommand { get; }
    public ICommand InstallPiperCommand { get; }
    public ICommand DownloadPiperModelCommand { get; }
    public ICommand FetchPiperModelsCommand { get; }
    public ICommand BrowseLogPathCommand { get; }
    public ICommand TurnOnChatLogCommand { get; }
    public ICommand ReplayCommand { get; }

    private void LoadFromConfig()
    {
        _selectedLanguage = _config.Language; // avoid triggering OnLanguageChanged
        OnPropertyChanged(nameof(SelectedLanguage));
        OnPropertyChanged(nameof(SelectedLanguageDisplay));

        SelectedEngine = _config.TtsEngine;
        SpeechRate = _config.VoiceProfiles.TryGetValue(VoiceType.Narrator, out var np) ? np.Rate : 0;
        SpeechVolume = _config.VoiceProfiles.TryGetValue(VoiceType.Narrator, out var np2) ? np2.Volume : 100;

        if (_config.VoiceProfiles.TryGetValue(VoiceType.Male, out var mp)) SelectedMaleVoice = mp.VoiceName;
        if (_config.VoiceProfiles.TryGetValue(VoiceType.Female, out var fp)) SelectedFemaleVoice = fp.VoiceName;
        if (_config.VoiceProfiles.TryGetValue(VoiceType.Narrator, out var nrp)) SelectedNarratorVoice = nrp.VoiceName;
        if (_config.VoiceProfiles.TryGetValue(VoiceType.Protagonist, out var pp)) SelectedProtagonistVoice = pp.VoiceName;

        _skipKey = _config.SkipKey;
        OnPropertyChanged(nameof(SkipKeyText));

        if (_config.AdapterSettings.TryGetValue("piperModel", out var pm))
            PiperModel = pm;
        if (_config.AdapterSettings.TryGetValue("qwen3Model", out var qm))
            _selectedQwen3Model = Qwen3Model.FromKey(qm).Key;
        OnPropertyChanged(nameof(SelectedQwen3Model));
        RefreshQwen3Status();
        if (_config.AdapterSettings.TryGetValue("game", out var game))
            _selectedGame = game;
        OnPropertyChanged(nameof(SelectedGame));
        OnPropertyChanged(nameof(IsNwn1));
        OnPropertyChanged(nameof(IsInfinityEngine));
        OnPropertyChanged(nameof(IsMorrowind));
        OnPropertyChanged(nameof(IsFallout));
        OnPropertyChanged(nameof(IsShadowrun));

        LogFilePath = _config.AdapterSettings.TryGetValue("nwn1LogFolder", out var lf) && !string.IsNullOrEmpty(lf)
            ? lf
            : Nwn1Config.GetDefaultLogDirectory();
        LogEncoding = _config.AdapterSettings.TryGetValue("nwn1LogEncoding", out var le) && !string.IsNullOrEmpty(le)
            ? le
            : "auto";
        if (_config.AdapterSettings.TryGetValue("readPlayerChoices", out var rpc) && bool.TryParse(rpc, out var rpcVal))
            ReadPlayerChoices = rpcVal;
        if (_config.AdapterSettings.TryGetValue("readSystemMessages", out var rsm) && bool.TryParse(rsm, out var rsmVal))
            ReadSystemMessages = rsmVal;

    }

    private void OnLanguageChanged()
    {
        // A log is UTF-8 or the language's own code page; auto tells which
        LogEncoding = "auto";
    }

    internal void RefreshVoices()
    {
        // Clearing the list makes the bound combo boxes null their selections
        var (male, female, narrator, protagonist) =
            (SelectedMaleVoice, SelectedFemaleVoice, SelectedNarratorVoice, SelectedProtagonistVoice);

        _isRefreshingVoices = true;
        AvailableVoices.Clear();
        foreach (var v in TtsEngineFactory.GetVoices(SelectedEngine, _configDir))
            AvailableVoices.Add(v);

        var (defaultMale, defaultFemale) = TtsEngineFactory.PickDefaultVoices(SelectedEngine, AvailableVoices);
        SelectedMaleVoice = KeepOr(male, defaultMale);
        SelectedFemaleVoice = KeepOr(female, defaultFemale);
        SelectedNarratorVoice = KeepOr(narrator, SelectedMaleVoice);
        SelectedProtagonistVoice = KeepOr(protagonist, SelectedMaleVoice);
        _isRefreshingVoices = false;
        OnVoiceSettingChanged();

        string KeepOr(string? current, string fallback) =>
            AvailableVoices.Count == 0 || AvailableVoices.Contains(current ?? "") ? current ?? "" : fallback;
    }

    /// <summary>Lines from now on use the new settings; the one being spoken keeps the old.</summary>
    private void OnVoiceSettingChanged()
    {
        // Another engine selected while running takes over only at the next start,
        // and the running one doesn't know its voices
        if (!_isRefreshingVoices && _engine?.Name == SelectedEngine) ApplyVoiceProfiles();
    }

    private async Task StartAsync()
    {
        IsBusy = true;
        Trace.WriteLine($"Start: {SelectedGame}, {SelectedEngine}, language {SelectedLanguage}");
        try
        {
            SaveConfig();
            CheckChatLog();
            if (NeedsEngineInit()) await InitEngineAsync();
            else ApplyVoiceProfiles();
            InitAdapter();
            IsRunning = true;
            StatusText = $"Running — listening for {GameAdapterFactory.DisplayName(SelectedGame)} dialog...";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Loading cancelled";
        }
        catch (Exception ex)
        {
            ReportError($"Error: {ex.Message}", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string NwnLogFolder => string.IsNullOrEmpty(LogFilePath) ? Nwn1Config.GetDefaultLogDirectory() : LogFilePath;

    private void CheckChatLog()
    {
        ChatLogNotice = null;
        if (!IsNwn1) return;

        ChatLogState state;
        try { state = Nwn1ChatLog.GetState(NwnLogFolder); }
        // Unreadable for now, as when the game is saving it; not a reason to refuse to start
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }

        CanTurnOnChatLog = state == ChatLogState.Off;
        ChatLogNotice = state switch
        {
            ChatLogState.Off => "Neverwinter Nights isn't writing its chat log, so there is nothing to read. "
                + "If the game is open, close it first.",
            ChatLogState.NoSettingsFile => "Sayeth can't find the settings of Neverwinter Nights. Start the game once and close it, "
                + "or check the log folder in Game Settings. Then press Stop and Start.",
            _ => null
        };
    }

    private void TurnOnChatLog()
    {
        if (_isNwnRunning())
        {
            ChatLogNotice = "Neverwinter Nights is still open. Close it first, then turn the chat log on.";
            return;
        }

        try
        {
            Nwn1ChatLog.TurnOn(NwnLogFolder);
            ChatLogNotice = null;
            StatusText = "Chat log turned on. Start Neverwinter Nights and play.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ChatLogNotice = $"The settings of Neverwinter Nights could not be changed: {ex.Message}";
        }
    }

    internal void ReportError(string message, Exception? exception = null)
    {
        Trace.WriteLine(exception == null ? message : $"{message}\n{exception}");
        StatusText = message;
        HasError = true;
    }

    private void CancelLoad() => _engineLoadCts?.Cancel();

    private void Stop()
    {
        CancelLoad();
        _adapter?.Stop();
        (_adapter as IDisposable)?.Dispose();
        _adapter = null;
        ReleaseEngine();
        IsRunning = false;
        GameProblem = null;
        ChatLogNotice = null;
        StatusText = "Stopped";
        if (IsQwen3Engine) RefreshQwen3Status();
    }

    private void StopSpeech()
    {
        try { _ttsManager?.Stop(); }
        catch (Exception ex) { ReportError($"Stop failed: {ex.Message}", ex); }
    }

    internal void OnKey(KeyStroke stroke)
    {
        var scanCode = stroke.Key.ScanCode;
        if (!stroke.IsDown)
        {
            if (_heldScanCode == scanCode) _heldScanCode = 0;
            if (_skipKeyCandidate?.ScanCode == scanCode) SetSkipKey(_skipKeyCandidate);
            return;
        }

        // A key held down repeats
        if (_heldScanCode == scanCode) return;
        _heldScanCode = scanCode;

        // The choice is made when the key is released: until then the window ignores
        // the keyboard, so Enter or Space doesn't also press the button in focus
        if (IsChoosingSkipKey) _skipKeyCandidate = stroke.Key;
        else if (stroke.Key == _skipKey) _ttsManager?.SkipLine();
    }

    private void SetSkipKey(KeyCombo key)
    {
        if (key.ScanCode != EscScanCode) _skipKey = key;
        IsChoosingSkipKey = false;
    }

    private async Task TestVoiceForRole(VoiceType role)
    {
        var label = role switch
        {
            VoiceType.Male => "Male",
            VoiceType.Female => "Female",
            VoiceType.Protagonist => "Your Character",
            _ => "Narrator"
        };
        IsBusy = true;
        try
        {
            await EnsureEngineReady();
            StatusText = $"Testing {label} voice...";
            _ttsManager!.Speak($"This is the {label} voice.", role);
        }
        catch (OperationCanceledException)
        {
            StatusText = "Loading cancelled";
        }
        catch (Exception ex)
        {
            ReportError($"Test failed: {ex.Message}", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task EnsureEngineReady()
    {
        if (NeedsEngineInit())
        {
            StatusText = "Initializing engine...";
            await InitEngineAsync();
        }
        else
        {
            // Engine already matches the selection — just refresh profiles (cheap).
            // Avoids reloading the Kokoro ONNX model / Piper voices on every test click.
            ApplyVoiceProfiles();
        }
    }

    private bool NeedsEngineInit()
    {
        if (_ttsManager == null || _engine == null) return true;
        if (_engine.Name != SelectedEngine) return true;
        if (_engine is PiperEngine piper)
            return RequiredPiperModelKeys().Any(k => !piper.HasModel(k));
        if (_engine is Qwen3Engine qwen)
            return !qwen.IsAvailable || qwen.Model.Key != SelectedQwen3Model;
        return false;
    }

    private IReadOnlyCollection<string> RequiredPiperModelKeys() => PiperCatalog.RequiredModelKeys(
        [SelectedMaleVoice, SelectedFemaleVoice, SelectedNarratorVoice, SelectedProtagonistVoice],
        AvailableVoices,
        PiperModel);

    private async Task InitEngineAsync()
    {
        var engineName = SelectedEngine;
        // Qwen3's download, device choice, GPU fallback and slow-PC notice also
        // go to its settings panel, where they stay put instead of being
        // overwritten in the status bar a moment later
        var mirrorToQwen3Panel = engineName == "Qwen3";

        using var cts = new CancellationTokenSource();
        _engineLoadCts = cts;
        IsLoadingEngine = true;
        ITtsEngine newEngine;
        try
        {
            newEngine = await _createEngine(new EngineSettings
            {
                EngineName = engineName,
                BaseDir = _configDir,
                Language = SelectedLanguage,
                PiperModelKeys = RequiredPiperModelKeys(),
                Qwen3ModelKey = SelectedQwen3Model,
                OnError = ex => _dispatch(() => ReportError($"{engineName} error: {ex.Message}", ex)),
                OnProgress = msg =>
                {
                    Trace.WriteLine(msg);
                    _dispatch(() =>
                    {
                        StatusText = msg;
                        if (mirrorToQwen3Panel) Qwen3Status = msg;
                    });
                },
                OnBeforeLoad = ReleaseQwen3Engine
            }, cts.Token);

            // Not every load step can be interrupted, so a cancelled one may still complete
            if (cts.IsCancellationRequested)
            {
                (newEngine as IDisposable)?.Dispose();
                throw new OperationCanceledException(cts.Token);
            }
        }
        catch (OperationCanceledException) when (mirrorToQwen3Panel)
        {
            RefreshQwen3Status();
            throw;
        }
        catch (Exception ex) when (mirrorToQwen3Panel)
        {
            Qwen3Status = ex.Message;
            throw;
        }
        finally
        {
            _engineLoadCts = null;
            IsLoadingEngine = false;
        }

        // Swap before disposing: a running adapter callback may hold the old
        // manager, and both the manager and engines tolerate use-after-Dispose
        var oldManager = _ttsManager;
        var oldEngine = _engineDisposable;
        _engine = newEngine;
        _engineDisposable = newEngine as IDisposable;
        _ttsManager = new TtsManager(_engine) { Mode = _config.DefaultSpeakMode };
        ApplyVoiceProfiles();
        oldManager?.Dispose();
        oldEngine?.Dispose();
        if (newEngine is Qwen3Engine) RefreshQwen3Status();
    }

    // Two Qwen3 models may not fit in video memory together, which would push
    // the new one onto the CPU
    private void ReleaseQwen3Engine()
    {
        if (_engine is Qwen3Engine) ReleaseEngine();
    }

    private void ReleaseEngine()
    {
        var (manager, engine) = (_ttsManager, _engineDisposable);
        _ttsManager = null;
        _engine = null;
        _engineDisposable = null;
        manager?.Dispose();
        engine?.Dispose();
    }

    private void ApplyVoiceProfiles()
    {
        if (_ttsManager == null) return;

        if (_engine is SupertonicEngine supertonic)
            supertonic.Language = SelectedLanguage;
        if (_engine is Qwen3Engine qwen)
            qwen.Language = SelectedLanguage;

        var maleProfile = new VoiceProfile { VoiceName = SelectedMaleVoice, Rate = SpeechRate, Volume = SpeechVolume };
        _ttsManager.SetVoiceProfile(VoiceType.Male, maleProfile);
        _ttsManager.SetVoiceProfile(VoiceType.Female,
            new VoiceProfile { VoiceName = SelectedFemaleVoice, Rate = SpeechRate, Volume = SpeechVolume });
        _ttsManager.SetVoiceProfile(VoiceType.Narrator,
            new VoiceProfile { VoiceName = SelectedNarratorVoice, Rate = SpeechRate, Volume = SpeechVolume });
        _ttsManager.SetVoiceProfile(VoiceType.Protagonist, string.IsNullOrEmpty(SelectedProtagonistVoice)
            ? maleProfile
            : new VoiceProfile { VoiceName = SelectedProtagonistVoice, Rate = SpeechRate, Volume = SpeechVolume });
    }

    private void InitAdapter()
    {
        _adapter = GameAdapterFactory.Create(new GameSettings
        {
            GameKey = SelectedGame,
            Language = SelectedLanguage,
            LogDirectory = string.IsNullOrEmpty(LogFilePath) ? null : LogFilePath,
            LogEncoding = LogEncoding,
            ReadPlayerChoices = ReadPlayerChoices,
            ReadSystemMessages = ReadSystemMessages,
            OnStatus = msg =>
            {
                Trace.WriteLine(msg);
                _dispatch(() => StatusText = msg);
            },
            OnProblem = msg => _dispatch(() => OnGameProblem(msg))
        });
        _adapter.Start(OnTextEvent);
    }

    internal void OnGameProblem(string? problem)
    {
        // Reported just before Stop, it can arrive after it
        if (_adapter != null) GameProblem = problem;
    }

    private void OnTextEvent(ITextEvent textEvent)
    {
        var time = textEvent.Timestamp.ToLocalTime().ToString("HH:mm:ss");
        var detail = textEvent.Type.ToString();
        List<DialogLogEntry> entries;

        if (textEvent.Segments is { Count: > 1 } segments)
        {
            _ttsManager?.SpeakSequence(segments);
            entries = segments.Select(s => new DialogLogEntry(time, s.Text, s.VoiceType, detail)).ToList();
        }
        else
        {
            var voiceType = textEvent.SuggestedVoice ?? VoiceType.Narrator;
            _ttsManager?.Speak(textEvent.Text, voiceType);
            entries = [new DialogLogEntry(time, textEvent.Text, voiceType, detail)];
        }

        _dispatch(() =>
        {
            LastDialog = textEvent.Text;
            // Newest event first, but an event's own segments keep their reading order
            for (var i = entries.Count - 1; i >= 0; i--)
                DialogLog.Insert(0, entries[i]);
            while (DialogLog.Count > 100) DialogLog.RemoveAt(DialogLog.Count - 1);
        });
    }

    private async Task Replay(DialogLogEntry entry)
    {
        IsBusy = true;
        try
        {
            await EnsureEngineReady();
            _ttsManager!.Speak(entry.Text, entry.Voice);
        }
        catch (OperationCanceledException)
        {
            StatusText = "Loading cancelled";
        }
        catch (Exception ex)
        {
            ReportError($"Replay failed: {ex.Message}", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void PollSpeakingVoice(object? state)
    {
        var voice = _ttsManager?.SpeakingVoice;
        if (voice == _polledVoice) return;
        _polledVoice = voice;
        _dispatch(() => SpeakingVoice = voice);
    }

    public void SaveConfig()
    {
        _config.Language = SelectedLanguage;
        _config.TtsEngine = SelectedEngine;
        _config.VoiceProfiles[VoiceType.Male] = new VoiceProfile { VoiceName = SelectedMaleVoice, Rate = SpeechRate, Volume = SpeechVolume };
        _config.VoiceProfiles[VoiceType.Female] = new VoiceProfile { VoiceName = SelectedFemaleVoice, Rate = SpeechRate, Volume = SpeechVolume };
        _config.VoiceProfiles[VoiceType.Narrator] = new VoiceProfile { VoiceName = SelectedNarratorVoice, Rate = SpeechRate, Volume = SpeechVolume };
        if (!string.IsNullOrEmpty(SelectedProtagonistVoice))
            _config.VoiceProfiles[VoiceType.Protagonist] = new VoiceProfile { VoiceName = SelectedProtagonistVoice, Rate = SpeechRate, Volume = SpeechVolume };
        _config.SkipKey = _skipKey;
        _config.AdapterSettings["piperModel"] = PiperModel;
        _config.AdapterSettings["qwen3Model"] = SelectedQwen3Model;
        _config.AdapterSettings["game"] = SelectedGame;
        _config.AdapterSettings["nwn1LogFolder"] = LogFilePath;
        _config.AdapterSettings["nwn1LogEncoding"] = LogEncoding;
        _config.AdapterSettings["readPlayerChoices"] = ReadPlayerChoices.ToString();
        _config.AdapterSettings["readSystemMessages"] = ReadSystemMessages.ToString();

        try
        {
            ConfigManager.Save(_config, _configPath);
            StatusText = "Config saved";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportError($"The settings could not be saved: {ex.Message}", ex);
        }
    }

    private void OpenLogFolder()
    {
        try
        {
            var folder = Directory.CreateDirectory(LogFile.FolderIn(_configDir)).FullName;
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            ReportError($"The log folder could not be opened: {ex.Message}", ex);
        }
    }

    private void ReportPiperError(Exception ex)
    {
        Trace.WriteLine($"Piper: {ex}");
        PiperStatus = $"Error: {ex.Message}";
    }

    private async Task InstallPiper()
    {
        IsBusy = true;
        try
        {
            PiperStatus = "Downloading Piper... please wait";
            await PiperCatalog.InstallPiper(_configDir);
            PiperStatus = "Piper installed!";
        }
        catch (Exception ex)
        {
            ReportPiperError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DownloadPiperModel()
    {
        IsBusy = true;
        try
        {
            PiperStatus = $"Downloading model '{PiperModel}'... please wait";
            await PiperCatalog.DownloadModel(_configDir, PiperModel);
            PiperStatus = $"Model '{PiperModel}' ready!";
            RefreshVoices();
        }
        catch (Exception ex)
        {
            ReportPiperError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task FetchPiperModels()
    {
        IsBusy = true;
        try
        {
            PiperStatus = "Fetching model list from HuggingFace...";
            var listing = await PiperCatalog.ListForLanguage(_configDir, SelectedLanguage);

            PiperAvailableModels.Clear();
            foreach (var item in listing.Items)
                PiperAvailableModels.Add(item);

            PiperStatus = $"Found {listing.AvailableCount} {SelectedLanguage} models ({listing.InstalledCount} installed)";
        }
        catch (Exception ex)
        {
            ReportPiperError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RefreshQwen3Status()
    {
        var model = Qwen3Model.FromKey(SelectedQwen3Model);
        if (!Qwen3ModelManager.IsNativeRuntimeAvailable(out var error))
            Qwen3Status = error ?? "Qwen3-TTS engine files could not be loaded. Reinstall Sayeth.";
        else if (_engine is Qwen3Engine { IsAvailable: true } running && running.Model.Key == model.Key)
            Qwen3Status = $"{model.Key} model running on {running.DeviceSummary}.";
        else if (new Qwen3ModelManager(_configDir).IsDownloaded(model))
            Qwen3Status = $"{model.Key} model downloaded. Loads when you press Start or a ▶ button.";
        else
            Qwen3Status = $"The {model.Key} model (~{model.DownloadBytes / 1e9:F1}GB) downloads automatically when you press Start or a ▶ button.";
    }

    private void BrowseLogPath()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select the Neverwinter Nights log folder"
        };
        if (dialog.ShowDialog() == true)
            LogFilePath = dialog.FolderName;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _speakingPoll.Dispose();
        Stop();
        GC.SuppressFinalize(this);
    }
}
