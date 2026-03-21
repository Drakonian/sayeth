using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using GameVoice.Core.Config;
using GameVoice.Core.GameAdapter;
using GameVoice.Core.TextPipeline;
using GameVoice.Core.TTS;
using GameVoice.Games.NWN1;
using GameVoice.TTS.Piper;
using GameVoice.TTS.Sapi;

namespace GameVoice.App.ViewModels;

public class MainViewModel : BaseViewModel, IDisposable
{
    private readonly string _configDir;
    private readonly string _configPath;
    private GameVoiceConfig _config;

    // State
    private bool _isRunning;
    private string _statusText = "Stopped";
    private string _lastDialog = "";

    // TTS Settings
    private string _selectedEngine = "SAPI";
    private string _selectedMaleVoice = "";
    private string _selectedFemaleVoice = "";
    private string _selectedNarratorVoice = "";
    private int _speechRate;
    private int _speechVolume = 100;
    private string _piperModel = "en_US-lessac-medium";
    private string _piperStatus = "";
    private bool _piperUseCuda;

    // General Settings
    private string _selectedLanguage = "en";

    // NWN1 Settings
    private string _logFilePath = "";
    private string _logEncoding = "auto";
    private bool _readPlayerChoices;
    private bool _readSystemMessages;

    // Runtime objects
    private ITtsEngine? _engine;
    private IDisposable? _engineDisposable;
    private TtsManager? _ttsManager;
    private Nwn1Adapter? _adapter;
    private TextPipeline? _pipeline;

    public MainViewModel()
    {
        _configDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameVoice");
        _configPath = Path.Combine(_configDir, "config.json");
        _config = ConfigManager.Load(_configPath);

        StartCommand = new AsyncRelayCommand(StartAsync, () => !IsRunning);
        StopCommand = new RelayCommand(Stop, () => IsRunning);
        StopSpeechCommand = new RelayCommand(StopSpeech);
        TestVoiceCommand = new AsyncRelayCommand(TestVoiceAsync);
        TestMaleVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Male));
        TestFemaleVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Female));
        TestNarratorVoiceCommand = new AsyncRelayCommand(() => TestVoiceForRole(VoiceType.Narrator));
        SaveCommand = new RelayCommand(SaveConfig);
        InstallPiperCommand = new AsyncRelayCommand(InstallPiper);
        DownloadPiperModelCommand = new AsyncRelayCommand(DownloadPiperModel);
        FetchPiperModelsCommand = new AsyncRelayCommand(FetchPiperModels);
        BrowseLogPathCommand = new RelayCommand(BrowseLogPath);

        LoadFromConfig();
        RefreshVoices();
    }

    // Properties
    public bool IsRunning { get => _isRunning; set { SetProperty(ref _isRunning, value); OnPropertyChanged(nameof(IsStopped)); } }
    public bool IsStopped => !_isRunning;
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
                RefreshVoices();
            }
        }
    }
    public string[] EngineOptions => ["SAPI", "Piper"];
    public bool IsPiperEngine => SelectedEngine == "Piper";

    public ObservableCollection<string> AvailableVoices { get; } = new();
    public string SelectedMaleVoice { get => _selectedMaleVoice; set => SetProperty(ref _selectedMaleVoice, value); }
    public string SelectedFemaleVoice { get => _selectedFemaleVoice; set => SetProperty(ref _selectedFemaleVoice, value); }
    public string SelectedNarratorVoice { get => _selectedNarratorVoice; set => SetProperty(ref _selectedNarratorVoice, value); }
    public int SpeechRate { get => _speechRate; set => SetProperty(ref _speechRate, value); }
    public int SpeechVolume { get => _speechVolume; set => SetProperty(ref _speechVolume, value); }

    public string PiperModel
    {
        get => _piperModel;
        set => SetProperty(ref _piperModel, value != null && value.StartsWith("✓ ") ? value[2..] : value ?? "");
    }
    public string PiperStatus { get => _piperStatus; set => SetProperty(ref _piperStatus, value); }
    public bool PiperUseCuda
    {
        get => _piperUseCuda;
        set
        {
            if (SetProperty(ref _piperUseCuda, value) && value)
                CheckCudaAvailability();
        }
    }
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

    public ObservableCollection<string> DialogLog { get; } = new();

    // Commands
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand StopSpeechCommand { get; }
    public ICommand TestVoiceCommand { get; }
    public ICommand TestMaleVoiceCommand { get; }
    public ICommand TestFemaleVoiceCommand { get; }
    public ICommand TestNarratorVoiceCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand InstallPiperCommand { get; }
    public ICommand DownloadPiperModelCommand { get; }
    public ICommand FetchPiperModelsCommand { get; }
    public ICommand BrowseLogPathCommand { get; }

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

        if (_config.AdapterSettings.TryGetValue("piperModel", out var pm))
            PiperModel = pm;
        if (_config.AdapterSettings.TryGetValue("piperUseCuda", out var cuda))
            PiperUseCuda = string.Equals(cuda, "true", StringComparison.OrdinalIgnoreCase);

        LogFilePath = Nwn1Config.GetDefaultLogDirectory();
        LogEncoding = "auto";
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
        else
        {
            var mgr = new PiperModelManager(_configDir);
            foreach (var m in mgr.GetInstalledModels()) AvailableVoices.Add(m);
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
            else
            {
                // For Piper, default all roles to the first installed model
                var first = AvailableVoices.First();
                SelectedMaleVoice = first;
                SelectedFemaleVoice = first;
                SelectedNarratorVoice = first;
            }
        }
    }

    private async Task StartAsync()
    {
        try
        {
            SaveConfig();
            await Task.Run(() =>
            {
                InitEngine();
                InitAdapter();
            });
            IsRunning = true;
            StatusText = "Running — listening for NWN1 dialog...";
        }
        catch (Exception ex)
        {
            StatusText = $"Error: {ex.Message}";
        }
    }

    private void Stop()
    {
        _adapter?.Stop();
        _adapter?.Dispose();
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

    private async Task TestVoiceAsync()
    {
        try
        {
            await EnsureEngineReady();
            _ttsManager!.Speak("Hello from GameVoice!", VoiceType.Narrator);
            StatusText = "Playing test...";
        }
        catch (Exception ex)
        {
            StatusText = $"Test failed: {ex.Message}";
        }
    }

    private async Task TestVoiceForRole(VoiceType role)
    {
        var label = role switch { VoiceType.Male => "Male", VoiceType.Female => "Female", _ => "Narrator" };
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
    }

    private async Task EnsureEngineReady()
    {
        if (_ttsManager == null || SelectedEngine == "Piper")
        {
            // Piper needs full reinit to load any new model keys
            // SAPI first init also goes here
            StatusText = "Initializing engine...";
            await Task.Run(() => InitEngine());
        }
        else
        {
            // SAPI with existing engine — just refresh profiles (cheap)
            ApplyVoiceProfiles();
        }
    }

    private void InitEngine()
    {
        _engineDisposable?.Dispose();

        if (SelectedEngine == "Piper")
        {
            var mgr = new PiperModelManager(_configDir);
            if (!mgr.IsPiperInstalled())
                throw new InvalidOperationException("Piper not installed. Click 'Install Piper' first.");

            var piperEngine = new PiperEngine(mgr)
            {
                UseCuda = PiperUseCuda,
                OnError = ex => Application.Current.Dispatcher.BeginInvoke(() =>
                    StatusText = $"Piper error: {ex.Message}")
            };

            // Load all unique models referenced by voice roles
            var modelKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(SelectedMaleVoice)) modelKeys.Add(SelectedMaleVoice);
            if (!string.IsNullOrEmpty(SelectedFemaleVoice)) modelKeys.Add(SelectedFemaleVoice);
            if (!string.IsNullOrEmpty(SelectedNarratorVoice)) modelKeys.Add(SelectedNarratorVoice);

            // Fallback to PiperModel if no voices selected
            if (modelKeys.Count == 0 && !string.IsNullOrEmpty(PiperModel))
                modelKeys.Add(PiperModel);

            foreach (var key in modelKeys)
            {
                var model = mgr.LoadModel(key).GetAwaiter().GetResult();
                piperEngine.SetModel(key, model);
            }

            _engine = piperEngine;
            _engineDisposable = piperEngine;
        }
        else
        {
            var sapiEngine = new SapiEngine
            {
                OnError = ex => Application.Current.Dispatcher.BeginInvoke(() =>
                    StatusText = $"SAPI: {ex.Message}")
            };
            _engine = sapiEngine;
            _engineDisposable = sapiEngine;
        }

        _ttsManager = new TtsManager(_engine) { Mode = SpeakMode.Interrupt };
        ApplyVoiceProfiles();
    }

    private void ApplyVoiceProfiles()
    {
        if (_ttsManager == null) return;

        var maleProfile = new VoiceProfile { VoiceName = SelectedMaleVoice, Rate = SpeechRate, Volume = SpeechVolume };
        _ttsManager.SetVoiceProfile(VoiceType.Male, maleProfile);
        _ttsManager.SetVoiceProfile(VoiceType.Female,
            new VoiceProfile { VoiceName = SelectedFemaleVoice, Rate = SpeechRate, Volume = SpeechVolume });
        _ttsManager.SetVoiceProfile(VoiceType.Narrator,
            new VoiceProfile { VoiceName = SelectedNarratorVoice, Rate = SpeechRate, Volume = SpeechVolume });
        _ttsManager.SetVoiceProfile(VoiceType.Protagonist, maleProfile);
    }

    private void InitAdapter()
    {
        var processors = new List<ITextProcessor> { new HtmlStripper(), new WhitespaceNormalizer() };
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

    private void SaveConfig()
    {
        _config.Language = SelectedLanguage;
        _config.TtsEngine = SelectedEngine;
        _config.VoiceProfiles[VoiceType.Male] = new VoiceProfile { VoiceName = SelectedMaleVoice, Rate = SpeechRate, Volume = SpeechVolume };
        _config.VoiceProfiles[VoiceType.Female] = new VoiceProfile { VoiceName = SelectedFemaleVoice, Rate = SpeechRate, Volume = SpeechVolume };
        _config.VoiceProfiles[VoiceType.Narrator] = new VoiceProfile { VoiceName = SelectedNarratorVoice, Rate = SpeechRate, Volume = SpeechVolume };
        _config.AdapterSettings["piperModel"] = PiperModel;
        _config.AdapterSettings["piperUseCuda"] = PiperUseCuda.ToString();

        ConfigManager.Save(_config, _configPath);
        StatusText = "Config saved";
    }

    private async Task InstallPiper()
    {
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
    }

    private async Task DownloadPiperModel()
    {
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
    }

    private async Task FetchPiperModels()
    {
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
    }

    private void CheckCudaAvailability()
    {
        Task.Run(() =>
        {
            var hasGpu = false;
            var gpuName = "";
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = "--query-gpu=name,driver_version --format=csv,noheader,nounits",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    gpuName = proc.StandardOutput.ReadToEnd().Trim();
                    proc.WaitForExit(3000);
                    hasGpu = proc.ExitCode == 0 && !string.IsNullOrEmpty(gpuName);
                }
            }
            catch { /* nvidia-smi not found — no NVIDIA driver */ }

            // Check for CUDA toolkit by looking for nvcc or cudart DLL
            var hasCudaToolkit = false;
            var cudaVersion = "";

            // Check CUDA_PATH env var (set by toolkit installer)
            var cudaPath = Environment.GetEnvironmentVariable("CUDA_PATH");
            if (!string.IsNullOrEmpty(cudaPath) && Directory.Exists(cudaPath))
            {
                hasCudaToolkit = true;
                // Try to get version from the path (e.g. "C:\Program Files\NVIDIA GPU Computing Toolkit\CUDA\v12.4")
                var dirName = Path.GetFileName(cudaPath);
                if (dirName.StartsWith("v"))
                    cudaVersion = dirName[1..];
            }

            // Fallback: check for cudart64_*.dll on PATH
            if (!hasCudaToolkit)
            {
                var pathDirs = Environment.GetEnvironmentVariable("PATH")?.Split(';') ?? [];
                foreach (var dir in pathDirs)
                {
                    try
                    {
                        if (Directory.Exists(dir) && Directory.GetFiles(dir, "cudart64_*.dll").Length > 0)
                        {
                            hasCudaToolkit = true;
                            break;
                        }
                    }
                    catch { }
                }
            }

            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                if (!hasGpu)
                {
                    PiperStatus = "Warning: No NVIDIA GPU detected. CUDA will not work.";
                }
                else if (!hasCudaToolkit)
                {
                    PiperStatus = $"GPU: {gpuName}. Warning: CUDA toolkit not found — install from developer.nvidia.com/cuda-toolkit";
                }
                else
                {
                    var ver = !string.IsNullOrEmpty(cudaVersion) ? $" v{cudaVersion}" : "";
                    PiperStatus = $"GPU: {gpuName}. CUDA toolkit{ver} found.";
                }
            });
        });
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

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }
}
