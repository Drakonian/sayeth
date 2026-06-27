# Build & Technical Reference

## Prerequisites

- **OS:** Windows 10 / Windows 11
- **.NET SDK:** 8.0 or later ([download](https://dotnet.microsoft.com/download/dotnet/8.0))
- **IDE (optional):** Visual Studio 2022, JetBrains Rider, or VS Code with C# DevKit

## Build

```bash
# Clone and build
git clone <repo-url>
cd HearMe
dotnet restore
dotnet build
```

Build output goes to `bin/Debug/net8.0/` (or `net8.0-windows/` for Windows-specific projects).

## Run

```bash
# WPF app (main UI)
dotnet run --project src/HearMe.App

# Console host (headless, CLI)
dotnet run --project src/HearMe.Host

# Console host with Piper engine
dotnet run --project src/HearMe.Host -- --piper
```

## Tests

```bash
# Run all tests
dotnet test

# Run with verbose output
dotnet test -v normal

# Run specific test project
dotnet test tests/HearMe.Core.Tests
dotnet test tests/HearMe.Games.NWN1.Tests

# Run a single test by name
dotnet test --filter "FullyQualifiedName~SplitSegments_MixedQuotedAndNarration"
```

**Test counts:** 237 total (114 Core + 91 NWN1 + 32 BGEE)

## Publish

```bash
# Single-file self-contained executable
dotnet publish src/HearMe.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true

# Framework-dependent (smaller, requires .NET 8 runtime on target machine)
dotnet publish src/HearMe.App -c Release -r win-x64

# Console host
dotnet publish src/HearMe.Host -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

Published output: `src/HearMe.App/bin/Release/net8.0-windows/win-x64/publish/`

---

## Solution Structure

```
HearMe.sln
|
|-- src/
|   |-- HearMe.Core              net8.0            Core library (interfaces, pipeline, config)
|   |-- HearMe.TTS.Sapi          net8.0-windows    Windows SAPI TTS provider
|   |-- HearMe.TTS.Piper         net8.0            Piper neural TTS provider
|   |-- HearMe.TTS.Kokoro        net8.0            Kokoro neural TTS provider
|   |-- HearMe.Games.NWN1        net8.0            Neverwinter Nights 1 EE adapter
|   |-- HearMe.Games.BGEE        net8.0            Infinity Engine EE adapter — BG:EE + BG2:EE (experimental)
|   |-- HearMe.Host              net8.0-windows    Console host app
|   |-- HearMe.App               net8.0-windows    WPF settings UI app
|
|-- tests/
|   |-- HearMe.Core.Tests        net8.0            114 tests (pipeline, TtsManager, config, Piper/Supertonic engines)
|   |-- HearMe.Games.NWN1.Tests  net8.0            91 tests (parser, watcher, combat filter, segments, adapter)
|   |-- HearMe.Games.BGEE.Tests  net8.0            32 tests (config, line tracker, adapter, mechanical filter)
|
|-- dictionaries/
    |-- phonetic-common.json        Shared pronunciation fixes
    |-- phonetic-nwn1.json          28 Faerun name pronunciations
    |-- voices-nwn1.json            40 character-to-gender mappings
    |-- voices-bgee.json            BG:EE character-to-gender mappings
    |-- voices-bg2ee.json           BG2:EE character-to-gender mappings
```

## Dependencies

### Runtime

| Package | Version | Project | Purpose |
|---------|---------|---------|---------|
| System.Speech | 10.0.3 | TTS.Sapi | Windows SAPI voice synthesis |
| PiperSharp | 1.0.6 | TTS.Piper | Piper neural TTS .NET wrapper |
| KokoroSharp.CPU | 0.6.6 | TTS.Kokoro | Kokoro neural TTS (ONNX inference + playback) |
| System.Text.Encoding.CodePages | 10.0.3 | Games.NWN1 | Windows-1251 encoding for Cyrillic log files |

### Test

| Package | Version | Purpose |
|---------|---------|---------|
| xUnit | 2.5.3 | Test framework |
| xunit.runner.visualstudio | 2.5.3 | VS/CLI test runner |
| Microsoft.NET.Test.Sdk | 17.8.0 | Test platform |
| coverlet.collector | 6.0.0 | Code coverage |

### Implicit (via .NET 8)

| Library | Purpose |
|---------|---------|
| System.Text.Json | Config serialization (no Newtonsoft) |
| System.Text.RegularExpressions | GeneratedRegex for compiled patterns |
| WPF (WindowsDesktopApp SDK) | UI framework for HearMe.App |

## Target Frameworks

| Project | TFM | Why |
|---------|-----|-----|
| HearMe.Core | `net8.0` | Pure library, no platform deps |
| HearMe.TTS.Sapi | `net8.0-windows` | System.Speech requires Windows |
| HearMe.TTS.Piper | `net8.0` | Cross-platform (runs piper.exe) |
| HearMe.TTS.Kokoro | `net8.0` | Cross-platform (ONNX Runtime) |
| HearMe.Games.NWN1 | `net8.0` | Pure library, file I/O only |
| HearMe.Host | `net8.0-windows` | References SAPI (Windows) |
| HearMe.App | `net8.0-windows` | WPF requires Windows |

---

## Key Technical Details

### Piper Engine

Piper runs as an external process (`piper.exe`). HearMe invokes it directly (bypassing PiperSharp's `InferAsync`) to control stdin encoding:

```
piper.exe --model "model.onnx" --config "model.onnx.json" --output-raw --length_scale 1.0
```

- **Input:** text via stdin (UTF-8 encoded)
- **Output:** raw PCM on stdout (16-bit, mono, 22050 Hz)
- HearMe wraps the raw PCM into a WAV header before playback via NAudio
- Speed control: `--length_scale` (0.5 = 2x fast, 2.0 = 2x slow)

### SAPI Engine

Uses `System.Speech.Synthesis.SpeechSynthesizer` with per-utterance rate/volume applied directly on the synthesizer. Voice names come from Windows registry (installed TTS voices). COM-based voice enumeration is expensive, so results are cached. A pending-utterance counter backs `IsSpeaking` because `SpeakAsync` reports the Speaking state asynchronously.

### Text Processing

The pipeline uses .NET 8 `GeneratedRegex` (source-generated, zero-allocation regex) for HTML stripping and phonetic replacement. Combat log filtering uses runtime `Regex` (not `GeneratedRegex`) because patterns change based on the selected language at runtime.

### Log File Monitoring (NWN1)

Dual strategy:
1. `FileSystemWatcher` for instant change notifications
2. 500ms `System.Threading.Timer` as fallback (NWN1 buffers writes, FSW misses some)

File opened with `FileShare.ReadWrite` so NWN1 can keep writing. Seeks to end on start (only reads new lines). Detects file truncation (new game session) and resets.

### Mixed Dialog/Narration

Dialog lines with quoted speech are split into segments:
- `"I know" she smiles "so what?"` becomes 3 segments
- Quoted text uses the character voice (Male/Female)
- Unquoted text uses the Narrator voice
- Segments play sequentially as one logical utterance via `TtsManager.SpeakSequence()`

### Configuration

- Format: JSON via `System.Text.Json`
- Location: `%AppData%/HearMe/config.json`
- Piper models: `%AppData%/HearMe/models/`
- Piper executable: `%AppData%/HearMe/piper/piper.exe`

### WPF App Architecture

- MVVM pattern with manual `INotifyPropertyChanged` (no MVVM toolkit)
- `AsyncRelayCommand` with `CommandManager.InvalidateRequerySuggested()` for auto button state
- Heavy operations run on `Task.Run` to keep UI responsive
- UI updates from background threads via `Dispatcher.BeginInvoke` (non-blocking)

---

## Troubleshooting

| Problem | Cause | Fix |
|---------|-------|-----|
| Build fails with locked DLL | HearMe.App is still running | Close the app, then rebuild |
| Encoding 1251 not available | Missing CodePages provider | Call `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` |
| Piper sounds wrong for Russian | stdin encoding mismatch | Already fixed: uses BOM-less UTF-8 `StandardInputEncoding` |
| SAPI voices missing | Language pack not installed | Windows Settings > Time & Language > Speech > Add voices |
| App crashes silently on start | `Console.InputEncoding` in WPF | Don't set `Console.InputEncoding` in WPF apps (no console attached) |
| Lag/stutter with Piper | Orphaned piper.exe processes | Fixed: `Stop()` now kills piper.exe processes via `Process.Kill()` |
| Test using CodePages fails | Provider not registered in test | Add `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` in test constructor |
