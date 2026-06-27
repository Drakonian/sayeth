using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using HearMe.Core.Config;
using HearMe.Core.GameAdapter;
using HearMe.Core.TextPipeline;
using HearMe.Core.TTS;
using HearMe.Games.BGEE;
using HearMe.Games.NWN1;
using HearMe.TTS.Kokoro;
using HearMe.TTS.Piper;
using HearMe.TTS.Sapi;
using HearMe.TTS.Supertonic;

namespace HearMe.App.ViewModels;

public class MainViewModel : BaseViewModel, IDisposable
{
    private readonly string _configDir;
    private readonly string _configPath;
    private HearMeConfig _config;

    // State
    private bool _isRunning;
    private string _statusText = "Stopped";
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

    // General Settings
    private string _selectedLanguage = "en";
    private string _selectedGame = "NWN1";

    // Game Settings
    private string _logFilePath = "";
    private string _logEncoding = "auto";
    private bool _readPlayerChoices;
    private bool _readSystemMessages;
    private string _bgeeGamePath = "";
    private string _bgeeModStatus = "";
    private string _bgeePlayerName = "PlayerName";
    private string _bg2eePlayerName = "PlayerName";

    // Runtime objects
    private ITtsEngine? _engine;
    private IDisposable? _engineDisposable;
    private TtsManager? _ttsManager;
    private IGameAdapter? _adapter;
    private TextPipeline? _pipeline;

    public MainViewModel()
    {
        _configDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HearMe");
        _configPath = Path.Combine(_configDir, "config.json");
        _config = ConfigManager.Load(_configPath);

        StartCommand = new AsyncRelayCommand(StartAsync, () => !IsRunning);
        StopCommand = new RelayCommand(Stop, () => IsRunning);
        StopSpeechCommand = new RelayCommand(StopSpeech);
        TestMaleVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Male));
        TestFemaleVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Female));
        TestNarratorVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Narrator));
        TestProtagonistVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Protagonist));
        SaveCommand = new RelayCommand(SaveConfig);
        InstallPiperCommand = new AsyncRelayCommand(InstallPiper);
        DownloadPiperModelCommand = new AsyncRelayCommand(DownloadPiperModel);
        FetchPiperModelsCommand = new AsyncRelayCommand(FetchPiperModels);
        BrowseLogPathCommand = new RelayCommand(BrowseLogPath);
        InstallBgeeModCommand = new RelayCommand(InstallBgeeMod);
        BrowseBgeePathCommand = new RelayCommand(BrowseBgeePath);

        LoadFromConfig();
        RefreshVoices();
    }

    // Properties
    public bool IsRunning { get => _isRunning; set { SetProperty(ref _isRunning, value); OnPropertyChanged(nameof(IsStopped)); } }
    public bool IsStopped => !_isRunning;
    private bool _isBusy;
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }
    public string StatusText { get => _statusText; set => SetProperty(ref _statusText, value); }
    public string LastDialog { get => _lastDialog; set => SetProperty(ref _lastDialog, value); }

    public string SelectedEngine
    {
        get => _selectedEngine;
        set
        {
            if (SetProperty(ref _selectedEngine, value))
            {
                OnPropertyChanged(nameof(IsPiperEngine));
                OnPropertyChanged(nameof(IsKokoroEngine));
                OnPropertyChanged(nameof(IsSupertonicEngine));
                RefreshVoices();
            }
        }
    }
    public string[] EngineOptions => ["SAPI", "Piper", "Kokoro", "Supertonic"];
    public bool IsPiperEngine => SelectedEngine == "Piper";
    public bool IsKokoroEngine => SelectedEngine == "Kokoro";
    public bool IsSupertonicEngine => SelectedEngine == "Supertonic";

    public ObservableCollection<string> AvailableVoices { get; } = new();
    public string SelectedMaleVoice { get => _selectedMaleVoice; set => SetProperty(ref _selectedMaleVoice, value); }
    public string SelectedFemaleVoice { get => _selectedFemaleVoice; set => SetProperty(ref _selectedFemaleVoice, value); }
    public string SelectedNarratorVoice { get => _selectedNarratorVoice; set => SetProperty(ref _selectedNarratorVoice, value); }
    public string SelectedProtagonistVoice { get => _selectedProtagonistVoice; set => SetProperty(ref _selectedProtagonistVoice, value); }
    public int SpeechRate { get => _speechRate; set => SetProperty(ref _speechRate, value); }
    public int SpeechVolume { get => _speechVolume; set => SetProperty(ref _speechVolume, value); }

    public string PiperModel
    {
        get => _piperModel;
        set => SetProperty(ref _piperModel, value != null && value.StartsWith("✓ ") ? value[2..] : value ?? "");
    }
    public string PiperStatus { get => _piperStatus; set => SetProperty(ref _piperStatus, value); }
    public ObservableCollection<string> PiperAvailableModels { get; } = new();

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

    public string LogFilePath { get => _logFilePath; set => SetProperty(ref _logFilePath, value); }
    public string LogEncoding { get => _logEncoding; set => SetProperty(ref _logEncoding, value); }
    public string[] EncodingOptions => ["auto", "utf-8", "windows-1251"];
    public bool ReadPlayerChoices { get => _readPlayerChoices; set => SetProperty(ref _readPlayerChoices, value); }
    public bool ReadSystemMessages { get => _readSystemMessages; set => SetProperty(ref _readSystemMessages, value); }

    // Game selection
    public string SelectedGame
    {
        get => _selectedGame;
        set { if (SetProperty(ref _selectedGame, value)) { OnPropertyChanged(nameof(IsNwn1)); OnPropertyChanged(nameof(IsBgee)); OnPropertyChanged(nameof(IsBg2ee)); } }
    }
    public string[] GameOptions => ["NWN1", "BG:EE", "BG2:EE"];
    public bool IsNwn1 => SelectedGame == "NWN1";
    public bool IsBgee => SelectedGame == "BG:EE";
    public bool IsBg2ee => SelectedGame == "BG2:EE";

    // BG:EE settings
    public string BgeeGamePath { get => _bgeeGamePath; set => SetProperty(ref _bgeeGamePath, value); }
    public string BgeeModStatus { get => _bgeeModStatus; set => SetProperty(ref _bgeeModStatus, value); }
    public string BgeePlayerName { get => _bgeePlayerName; set => SetProperty(ref _bgeePlayerName, value); }

    // BG2:EE settings — BG2 dialog is read from process memory (no mod / game path needed)
    public string Bg2eePlayerName { get => _bg2eePlayerName; set => SetProperty(ref _bg2eePlayerName, value); }

    public ObservableCollection<string> DialogLog { get; } = new();

    // Commands
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand StopSpeechCommand { get; }
    public ICommand TestMaleVoiceCommand { get; }
    public ICommand TestFemaleVoiceCommand { get; }
    public ICommand TestNarratorVoiceCommand { get; }
    public ICommand TestProtagonistVoiceCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand InstallPiperCommand { get; }
    public ICommand DownloadPiperModelCommand { get; }
    public ICommand FetchPiperModelsCommand { get; }
    public ICommand BrowseLogPathCommand { get; }
    public ICommand InstallBgeeModCommand { get; }
    public ICommand BrowseBgeePathCommand { get; }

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

        if (_config.AdapterSettings.TryGetValue("piperModel", out var pm))
            PiperModel = pm;
        if (_config.AdapterSettings.TryGetValue("game", out var game))
            _selectedGame = game;
        OnPropertyChanged(nameof(SelectedGame));
        OnPropertyChanged(nameof(IsNwn1));
        OnPropertyChanged(nameof(IsBgee));
        OnPropertyChanged(nameof(IsBg2ee));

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

        // BG:EE: auto-detect game path
        BgeeGamePath = _config.AdapterSettings.TryGetValue("bgeeGamePath", out var bgp) && !string.IsNullOrEmpty(bgp)
            ? bgp
            : BgeeConfig.DetectGamePath() ?? "";
        if (_config.AdapterSettings.TryGetValue("bgeePlayerName", out var bpn) && !string.IsNullOrEmpty(bpn))
            BgeePlayerName = bpn;
        if (_config.AdapterSettings.TryGetValue("bg2eePlayerName", out var b2pn) && !string.IsNullOrEmpty(b2pn))
            Bg2eePlayerName = b2pn;
        UpdateBgeeModStatus();
    }

    private void UpdateBgeeModStatus()
    {
        if (string.IsNullOrEmpty(BgeeGamePath))
            BgeeModStatus = "Game path not set.";
        else if (!File.Exists(Path.Combine(BgeeGamePath, "Baldur.exe")))
            BgeeModStatus = "Invalid game path (Baldur.exe not found).";
        else if (!File.Exists(Path.Combine(BgeeGamePath, "override", "M_HM.lua")))
            BgeeModStatus = "HearMe mod not installed. Click 'Install Mod'.";
        else if (!File.Exists(Path.Combine(BgeeGamePath, "override", "UI.MENU")))
            BgeeModStatus = "M_HM.lua installed. Launch BG:EE once and quit, then click Install again to patch UI.MENU.";
        else
        {
            var uiContent = File.ReadAllText(Path.Combine(BgeeGamePath, "override", "UI.MENU"));
            BgeeModStatus = uiContent.Contains("hearme_captureDialog")
                ? "HearMe mod fully installed and patched."
                : "UI.MENU exported but not patched. Click 'Install Mod' to patch it.";
        }
    }

    private void OnLanguageChanged()
    {
        // Auto-set encoding based on language
        LogEncoding = _selectedLanguage switch
        {
            "ru" or "uk" => "windows-1251",
            _ => "utf-8"
        };
    }

    private string[]? _cachedSapiVoices;

    private void RefreshVoices()
    {
        AvailableVoices.Clear();
        if (SelectedEngine == "SAPI")
        {
            try
            {
                // Cache SAPI voices to avoid creating SpeechSynthesizer repeatedly
                if (_cachedSapiVoices == null)
                {
                    using var sapi = new SapiEngine();
                    _cachedSapiVoices = sapi.GetVoices();
                }
                foreach (var v in _cachedSapiVoices) AvailableVoices.Add(v);
            }
            catch { }
        }
        else if (SelectedEngine == "Piper")
        {
            var mgr = new PiperModelManager(_configDir);
            foreach (var m in mgr.GetInstalledModels()) AvailableVoices.Add(m);
        }
        else if (SelectedEngine == "Kokoro")
        {
            try
            {
                foreach (var v in KokoroSharp.KokoroVoiceManager.Voices)
                    AvailableVoices.Add(v.Name);
            }
            catch { }
            // If voices not loaded yet, add known defaults
            if (AvailableVoices.Count == 0)
            {
                foreach (var v in new[] { "af_heart", "af_bella", "af_nova", "am_adam", "am_michael",
                    "bf_emma", "bm_george", "am_fenrir", "af_sarah", "am_puck" })
                    AvailableVoices.Add(v);
            }
        }
        else if (SelectedEngine == "Supertonic")
        {
            var installed = new SupertonicModelManager(_configDir).GetInstalledVoiceStyles();
            foreach (var v in installed.Length > 0 ? installed : SupertonicModelManager.DefaultVoices)
                AvailableVoices.Add(v);
        }

        if (AvailableVoices.Count > 0 && (string.IsNullOrEmpty(SelectedMaleVoice)
            || !AvailableVoices.Contains(SelectedMaleVoice)))
        {
            if (SelectedEngine == "SAPI")
            {
                var male = AvailableVoices.FirstOrDefault(v => v.Contains("David", StringComparison.OrdinalIgnoreCase))
                    ?? AvailableVoices.First();
                var female = AvailableVoices.FirstOrDefault(v => v.Contains("Zira", StringComparison.OrdinalIgnoreCase))
                    ?? AvailableVoices.First();
                SelectedMaleVoice = male;
                SelectedFemaleVoice = female;
                SelectedNarratorVoice = male;
            }
            else if (SelectedEngine == "Kokoro")
            {
                // Kokoro naming: am_ = American male, af_ = American female
                var male = AvailableVoices.FirstOrDefault(v => v.StartsWith("am_")) ?? AvailableVoices.First();
                var female = AvailableVoices.FirstOrDefault(v => v.StartsWith("af_")) ?? AvailableVoices.First();
                SelectedMaleVoice = male;
                SelectedFemaleVoice = female;
                SelectedNarratorVoice = male;
            }
            else if (SelectedEngine == "Supertonic")
            {
                // Supertonic naming: M1-M5 = male, F1-F5 = female
                var male = AvailableVoices.FirstOrDefault(v => v.StartsWith('M')) ?? AvailableVoices.First();
                var female = AvailableVoices.FirstOrDefault(v => v.StartsWith('F')) ?? AvailableVoices.First();
                SelectedMaleVoice = male;
                SelectedFemaleVoice = female;
                SelectedNarratorVoice = male;
            }
            else
            {
                // For Piper, default all roles to the first installed model
                var first = AvailableVoices.First();
                SelectedMaleVoice = first;
                SelectedFemaleVoice = first;
                SelectedNarratorVoice = first;
            }
        }

        if (AvailableVoices.Count > 0 && (string.IsNullOrEmpty(SelectedProtagonistVoice)
            || !AvailableVoices.Contains(SelectedProtagonistVoice)))
        {
            SelectedProtagonistVoice = SelectedMaleVoice;
        }
    }

    private async Task StartAsync()
    {
        IsBusy = true;
        try
        {
            SaveConfig();
            await Task.Run(() =>
            {
                if (NeedsEngineInit()) InitEngine();
                else ApplyVoiceProfiles();
                InitAdapter();
            });
            IsRunning = true;
            StatusText = $"Running — listening for {SelectedGame} dialog...";
        }
        catch (Exception ex)
        {
            StatusText = $"Error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Stop()
    {
        _adapter?.Stop();
        (_adapter as IDisposable)?.Dispose();
        _adapter = null;
        _ttsManager?.Stop();
        _engineDisposable?.Dispose();
        _engine = null;
        _engineDisposable = null;
        _ttsManager = null;
        IsRunning = false;
        StatusText = "Stopped";
    }

    private void StopSpeech()
    {
        try { _ttsManager?.Stop(); }
        catch (Exception ex) { StatusText = $"Stop failed: {ex.Message}"; }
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
        catch (Exception ex)
        {
            StatusText = $"Test failed: {ex.Message}";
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
            await Task.Run(() => InitEngine());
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
        return false;
    }

    private HashSet<string> RequiredPiperModelKeys()
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(SelectedMaleVoice)) keys.Add(SelectedMaleVoice);
        if (!string.IsNullOrEmpty(SelectedFemaleVoice)) keys.Add(SelectedFemaleVoice);
        if (!string.IsNullOrEmpty(SelectedNarratorVoice)) keys.Add(SelectedNarratorVoice);

        // Fallback to PiperModel if no voices selected
        if (keys.Count == 0 && !string.IsNullOrEmpty(PiperModel)) keys.Add(PiperModel);
        return keys;
    }

    private void InitEngine()
    {
        var oldEngine = _engineDisposable;
        ITtsEngine newEngine;

        if (SelectedEngine == "Piper")
        {
            var mgr = new PiperModelManager(_configDir);
            if (!mgr.IsPiperInstalled())
                throw new InvalidOperationException("Piper not installed. Click 'Install Piper' first.");

            var piperEngine = new PiperEngine(mgr)
            {
                OnError = ex => Application.Current.Dispatcher.BeginInvoke(() =>
                    StatusText = $"Piper error: {ex.Message}")
            };

            // Load all unique models referenced by voice roles
            foreach (var key in RequiredPiperModelKeys())
            {
                var model = mgr.LoadModel(key).GetAwaiter().GetResult();
                piperEngine.SetModel(key, model);
            }

            newEngine = piperEngine;
        }
        else if (SelectedEngine == "Kokoro")
        {
            var kokoroEngine = new KokoroEngine
            {
                OnError = ex => Application.Current.Dispatcher.BeginInvoke(() =>
                    StatusText = $"Kokoro error: {ex.Message}"),
                OnProgress = msg => Application.Current.Dispatcher.BeginInvoke(() =>
                    StatusText = msg)
            };
            kokoroEngine.EnsureModelLoaded().GetAwaiter().GetResult();
            newEngine = kokoroEngine;
        }
        else if (SelectedEngine == "Supertonic")
        {
            var supertonicEngine = new SupertonicEngine(new SupertonicModelManager(_configDir))
            {
                Language = SelectedLanguage,
                OnError = ex => Application.Current.Dispatcher.BeginInvoke(() =>
                    StatusText = $"Supertonic error: {ex.Message}"),
                OnProgress = msg => Application.Current.Dispatcher.BeginInvoke(() =>
                    StatusText = msg)
            };
            supertonicEngine.EnsureModelLoaded().GetAwaiter().GetResult();
            newEngine = supertonicEngine;
        }
        else
        {
            newEngine = new SapiEngine
            {
                OnError = ex => Application.Current.Dispatcher.BeginInvoke(() =>
                    StatusText = $"SAPI: {ex.Message}")
            };
        }

        // Swap before disposing: a running adapter callback may hold the old
        // manager, and the engines tolerate Speak-after-Dispose gracefully
        _engine = newEngine;
        _engineDisposable = newEngine as IDisposable;
        _ttsManager = new TtsManager(_engine) { Mode = SpeakMode.Interrupt };
        ApplyVoiceProfiles();
        oldEngine?.Dispose();
    }

    private void ApplyVoiceProfiles()
    {
        if (_ttsManager == null) return;

        if (_engine is SupertonicEngine supertonic)
            supertonic.Language = SelectedLanguage;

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
        var processors = new List<ITextProcessor> { new HtmlStripper(), new WhitespaceNormalizer() };

        // BG:EE and BG2:EE share the Infinity Engine adapter; only the voice map,
        // display name, and protagonist name differ.
        if (SelectedGame is "BG:EE" or "BG2:EE")
        {
            var dictPath = Path.Combine(AppContext.BaseDirectory, "dictionaries", "phonetic-common.json");
            if (File.Exists(dictPath))
                processors.Insert(1, PhoneticReplacer.FromJsonFile(dictPath));

            _pipeline = new TextPipeline(processors);

            var voiceMapFile = IsBg2ee ? "voices-bg2ee.json" : "voices-bgee.json";
            var voiceMapPath = Path.Combine(AppContext.BaseDirectory, "dictionaries", voiceMapFile);
            Dictionary<string, VoiceType>? voiceMap = null;
            if (File.Exists(voiceMapPath))
                voiceMap = BgeeAdapter.LoadVoiceMap(voiceMapPath);

            var playerName = IsBg2ee ? Bg2eePlayerName : BgeePlayerName;
            var bgeeConfig = new BgeeConfig
            {
                GameName = IsBg2ee ? "Baldur's Gate II: Enhanced Edition" : "Baldur's Gate: Enhanced Edition",
                GamePath = BgeeGamePath,
                ReadPlayerChoices = ReadPlayerChoices,
                PlayerName = string.IsNullOrWhiteSpace(playerName) ? "PlayerName" : playerName.Trim()
            };

            var bgeeAdapter = new BgeeAdapter(bgeeConfig, _pipeline, voiceMap);
            bgeeAdapter.OnStatus = msg => Application.Current.Dispatcher.BeginInvoke(() =>
                StatusText = msg);
            _adapter = bgeeAdapter;
        }
        else
        {
            var dictPath = Path.Combine(AppContext.BaseDirectory, "dictionaries", "phonetic-nwn1.json");
            if (File.Exists(dictPath))
                processors.Insert(1, PhoneticReplacer.FromJsonFile(dictPath));

            _pipeline = new TextPipeline(processors);

            var voiceMapPath = Path.Combine(AppContext.BaseDirectory, "dictionaries", "voices-nwn1.json");
            Dictionary<string, VoiceType>? voiceMap = null;
            if (File.Exists(voiceMapPath))
                voiceMap = Nwn1Adapter.LoadVoiceMap(voiceMapPath);

            var nwn1Config = new Nwn1Config
            {
                Language = SelectedLanguage,
                LogDirectoryPath = string.IsNullOrEmpty(LogFilePath) ? null : LogFilePath,
                LogEncoding = LogEncoding,
                ReadPlayerChoices = ReadPlayerChoices,
                ReadSystemMessages = ReadSystemMessages
            };

            _adapter = new Nwn1Adapter(nwn1Config, _pipeline, voiceMap);
        }

        _adapter.Start(OnTextEvent);
    }

    private void OnTextEvent(ITextEvent textEvent)
    {
        if (textEvent.Segments is { Count: > 1 })
        {
            _ttsManager?.SpeakSequence(textEvent.Segments);
        }
        else
        {
            var voiceType = textEvent.SuggestedVoice ?? VoiceType.Narrator;
            _ttsManager?.Speak(textEvent.Text, voiceType);
        }

        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            LastDialog = textEvent.Text;
            DialogLog.Insert(0, $"[{textEvent.Type}] {textEvent.Text}");
            while (DialogLog.Count > 100) DialogLog.RemoveAt(DialogLog.Count - 1);
        });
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
        _config.AdapterSettings["piperModel"] = PiperModel;
        _config.AdapterSettings["game"] = SelectedGame;
        _config.AdapterSettings["bgeeGamePath"] = BgeeGamePath;
        _config.AdapterSettings["bgeePlayerName"] = BgeePlayerName;
        _config.AdapterSettings["bg2eePlayerName"] = Bg2eePlayerName;
        _config.AdapterSettings["nwn1LogFolder"] = LogFilePath;
        _config.AdapterSettings["nwn1LogEncoding"] = LogEncoding;
        _config.AdapterSettings["readPlayerChoices"] = ReadPlayerChoices.ToString();
        _config.AdapterSettings["readSystemMessages"] = ReadSystemMessages.ToString();

        ConfigManager.Save(_config, _configPath);
        StatusText = "Config saved";
    }

    private async Task InstallPiper()
    {
        IsBusy = true;
        try
        {
            PiperStatus = "Downloading Piper... please wait";
            var mgr = new PiperModelManager(_configDir);
            await Task.Run(async () => await mgr.EnsurePiperInstalled());
            PiperStatus = "Piper installed!";
        }
        catch (Exception ex)
        {
            PiperStatus = $"Error: {ex.Message}";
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
            var mgr = new PiperModelManager(_configDir);
            await Task.Run(async () => await mgr.EnsureModel(PiperModel));
            PiperStatus = $"Model '{PiperModel}' ready!";
            RefreshVoices();
        }
        catch (Exception ex)
        {
            PiperStatus = $"Error: {ex.Message}";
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
            var mgr = new PiperModelManager(_configDir);
            var models = await Task.Run(async () => await mgr.GetAvailableModels());
            var installed = new HashSet<string>(mgr.GetInstalledModels());

            // Map language code to Piper prefix (e.g. "en" -> "en_", "ru" -> "ru_")
            var langPrefix = SelectedLanguage + "_";

            var filteredKeys = models.Keys
                .Where(k => k.StartsWith(langPrefix, StringComparison.OrdinalIgnoreCase))
                .OrderBy(k => k)
                .ToList();

            PiperAvailableModels.Clear();
            // Show installed models for this language first
            foreach (var key in installed.Where(k => k.StartsWith(langPrefix, StringComparison.OrdinalIgnoreCase)).OrderBy(k => k))
                PiperAvailableModels.Add($"✓ {key}");
            // Then available (not yet installed)
            foreach (var key in filteredKeys)
            {
                if (!installed.Contains(key))
                    PiperAvailableModels.Add(key);
            }

            PiperStatus = $"Found {filteredKeys.Count} {SelectedLanguage} models ({installed.Count(k => k.StartsWith(langPrefix, StringComparison.OrdinalIgnoreCase))} installed)";
        }
        catch (Exception ex)
        {
            PiperStatus = $"Error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }


    private void BrowseLogPath()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select NWN1 Log Directory"
        };
        if (dialog.ShowDialog() == true)
            LogFilePath = dialog.FolderName;
    }

    private void BrowseBgeePath()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select BG:EE Installation Folder"
        };
        if (dialog.ShowDialog() == true)
        {
            BgeeGamePath = dialog.FolderName;
            UpdateBgeeModStatus();
        }
    }

    private void InstallBgeeMod()
    {
        try
        {
            if (string.IsNullOrEmpty(BgeeGamePath))
            {
                BgeeModStatus = "Set the game path first.";
                return;
            }

            var overrideDir = Path.Combine(BgeeGamePath, "override");
            Directory.CreateDirectory(overrideDir);

            // Step 1: Copy M_HM.lua
            var modSource = Path.Combine(AppContext.BaseDirectory, "mods", "bgee", "override", "M_HM.lua");
            if (!File.Exists(modSource))
            {
                BgeeModStatus = "Mod file not found in app directory.";
                return;
            }
            File.Copy(modSource, Path.Combine(overrideDir, "M_HM.lua"), overwrite: true);

            // Step 2: Check if UI.MENU exists (needs UI Edit Mode enabled first)
            var uiMenuPath = Path.Combine(overrideDir, "UI.MENU");
            if (!File.Exists(uiMenuPath))
            {
                // Enable UI Edit Mode in Baldur.lua so next launch exports UI.MENU
                var baldurLua = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "Baldur's Gate - Enhanced Edition", "Baldur.lua");
                if (File.Exists(baldurLua))
                {
                    var content = File.ReadAllText(baldurLua);
                    if (!content.Contains("UI Edit Mode"))
                    {
                        File.AppendAllText(baldurLua,
                            "\nSetPrivateProfileString('Program Options','Debug Mode','1')\n" +
                            "SetPrivateProfileString('Program Options','UI Edit Mode','1')\n");
                    }
                }
                BgeeModStatus = "M_HM.lua installed. Launch BG:EE once and quit to export UI.MENU, then click Install again to patch it.";
                return;
            }

            // Step 3: Patch UI.MENU to add hearme dialog hooks
            PatchUiMenu(uiMenuPath);
            BgeeModStatus = "HearMe mod fully installed!";
        }
        catch (Exception ex)
        {
            BgeeModStatus = $"Install failed: {ex.Message}";
        }
    }

    private static void PatchUiMenu(string uiMenuPath)
    {
        var content = File.ReadAllText(uiMenuPath);

        // Already patched?
        if (content.Contains("hearme_captureDialog"))
            return;

        // Verify the hook site exists before touching the file — a partial patch
        // (hook installed, function missing) breaks the game's dialog UI
        const string hookTarget = "text lua \"worldNPCDialogText\"";
        if (!content.Contains(hookTarget))
            throw new InvalidOperationException(
                "UI.MENU format not recognized (worldNPCDialogText hook point not found). " +
                "The file may be from an unsupported game version — mod not installed.");

        // Match the file's own line endings; game-exported UI.MENU may use CRLF
        var nl = content.Contains("\r\n") ? "\r\n" : "\n";

        // Standalone top-level Lua block prepended to the file — avoids fragile
        // splicing into the body of an existing function
        var funcCode = string.Join(nl,
            "`",
            "-- HearMe TTS: capture dialog text changes",
            "hearme_lastText = ''",
            "hearme_seq = 0",
            "function hearme_captureDialog()",
            "\tlocal raw = worldNPCDialogText or ''",
            "\tif raw ~= '' and raw ~= hearme_lastText then",
            "\t\thearme_lastText = raw",
            "\t\tlocal clean = string.gsub(raw, '%^0x%x%x%x%x%x%x%x%x', '')",
            "\t\tclean = string.gsub(clean, '%^%-', ' ')",
            "\t\tclean = string.gsub(clean, '%s+', ' ')",
            "\t\tclean = string.gsub(clean, '^%s+', '')",
            "\t\tclean = string.gsub(clean, '%s+$', '')",
            "\t\tif clean ~= '' then",
            "\t\t\thearme_seq = hearme_seq + 1",
            "\t\t\tSetPrivateProfileString('HearMe', 'LastDialog', clean)",
            "\t\t\tSetPrivateProfileString('HearMe', 'Seq', tostring(hearme_seq))",
            "\t\tend",
            "\tend",
            "end",
            "`",
            "");

        // Hook the NPC dialog text display to call our capture function.
        // Using "X or Y" pattern: hearme_captureDialog() returns nil, so nil or worldNPCDialogText = worldNPCDialogText
        content = funcCode + content.Replace(
            hookTarget,
            "text lua \"hearme_captureDialog() or worldNPCDialogText\"");

        File.WriteAllText(uiMenuPath, content);
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }
}
