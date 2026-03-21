# Build & Technical Reference

## Prerequisites

- **OS:** Windows 10 / Windows 11
- **.NET SDK:** 8.0 or later ([download](https://dotnet.microsoft.com/download/dotnet/8.0))
- **IDE (optional):** Visual Studio 2022, JetBrains Rider, or VS Code with C# DevKit

## Build

```bash
# Clone and build
git clone <repo-url>
cd GameVoice
dotnet restore
dotnet build
```

Build output goes to `bin/Debug/net8.0/` (or `net8.0-windows/` for Windows-specific projects).

## Run

```bash
# WPF app (main UI)
dotnet run --project src/GameVoice.App

# Console host (headless, CLI)
dotnet run --project src/GameVoice.Host

# Console host with Piper engine
dotnet run --project src/GameVoice.Host -- --piper
```

## Tests

```bash
# Run all tests
dotnet test

# Run with verbose output
dotnet test -v normal

# Run specific test project
dotnet test tests/GameVoice.Core.Tests
dotnet test tests/GameVoice.Games.NWN1.Tests

# Run a single test by name
dotnet test --filter "FullyQualifiedName~SplitSegments_MixedQuotedAndNarration"
```

**Test counts:** 171 total (83 Core + 88 NWN1)

## Publish

```bash
# Single-file self-contained executable
dotnet publish src/GameVoice.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true

# Framework-dependent (smaller, requires .NET 8 runtime on target machine)
dotnet publish src/GameVoice.App -c Release -r win-x64

# Console host
dotnet publish src/GameVoice.Host -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

Published output: `src/GameVoice.App/bin/Release/net8.0-windows/win-x64/publish/`

---

## Solution Structure

```
GameVoice.sln
|
|-- src/
|   |-- GameVoice.Core              net8.0            Core library (interfaces, pipeline, config)
|   |-- GameVoice.TTS.Sapi          net8.0-windows    Windows SAPI TTS provider
|   |-- GameVoice.TTS.Piper         net8.0            Piper neural TTS provider
|   |-- GameVoice.TTS.Kokoro        net8.0            Kokoro neural TTS provider
|   |-- GameVoice.Games.NWN1        net8.0            Neverwinter Nights 1 EE adapter
|   |-- GameVoice.Host              net8.0-windows    Console host app
|   |-- GameVoice.App               net8.0-windows    WPF settings UI app
|
|-- tests/
|   |-- GameVoice.Core.Tests        net8.0            83 tests (pipeline, TtsManager, config, PiperEngine)
|   |-- GameVoice.Games.NWN1.Tests  net8.0            88 tests (parser, watcher, combat filter, segments, adapter)
|
|-- dictionaries/
    |-- phonetic-common.json        Shared pronunciation fixes
    |-- phonetic-nwn1.json          28 Faerun name pronunciations
    |-- voices-nwn1.json            40 character-to-gender mappings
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
| WPF (WindowsDesktopApp SDK) | UI framework for GameVoice.App |

## Target Frameworks

| Project | TFM | Why |
|---------|-----|-----|
| GameVoice.Core | `net8.0` | Pure library, no platform deps |
| GameVoice.TTS.Sapi | `net8.0-windows` | System.Speech requires Windows |
| GameVoice.TTS.Piper | `net8.0` | Cross-platform (runs piper.exe) |
| GameVoice.TTS.Kokoro | `net8.0` | Cross-platform (ONNX Runtime) |
| GameVoice.Games.NWN1 | `net8.0` | Pure library, file I/O only |
| GameVoice.Host | `net8.0-windows` | References SAPI (Windows) |
| GameVoice.App | `net8.0-windows` | WPF requires Windows |

---

## Key Technical Details

### Piper Engine

Piper runs as an external process (`piper.exe`). GameVoice invokes it directly (bypassing PiperSharp's `InferAsync`) to control stdin encoding:

```
piper.exe --model "model.onnx" --config "model.onnx.json" --output-raw --length_scale 1.0
```

- **Input:** text via stdin (UTF-8 encoded)
- **Output:** raw PCM on stdout (16-bit, mono, 22050 Hz)
- GameVoice wraps the raw PCM into a WAV header before playback via NAudio
- Speed control: `--length_scale` (0.5 = 2x fast, 2.0 = 2x slow)

### SAPI Engine

Uses `System.Speech.Synthesis.SpeechSynthesizer` with SSML markup for rate/volume. Voice names come from Windows registry (installed TTS voices). COM-based voice enumeration is expensive, so results are cached.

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
- Location: `%AppData%/GameVoice/config.json`
- Piper models: `%AppData%/GameVoice/models/`
- Piper executable: `%AppData%/GameVoice/piper/piper.exe`

### WPF App Architecture

- MVVM pattern with manual `INotifyPropertyChanged` (no MVVM toolkit)
- `AsyncRelayCommand` with `CommandManager.InvalidateRequerySuggested()` for auto button state
- Heavy operations run on `Task.Run` to keep UI responsive
- UI updates from background threads via `Dispatcher.BeginInvoke` (non-blocking)

---

## Troubleshooting

| Problem | Cause | Fix |
|---------|-------|-----|
| Build fails with locked DLL | GameVoice.App is still running | Close the app, then rebuild |
| Encoding 1251 not available | Missing CodePages provider | Call `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` |
| Piper sounds wrong for Russian | stdin encoding mismatch | Already fixed: uses `StandardInputEncoding = Encoding.UTF8` |
| SAPI voices missing | Language pack not installed | Windows Settings > Time & Language > Speech > Add voices |
| App crashes silently on start | `Console.InputEncoding` in WPF | Don't set `Console.InputEncoding` in WPF apps (no console attached) |
| Lag/stutter with Piper | Orphaned piper.exe processes | Fixed: `Stop()` now kills piper.exe processes via `Process.Kill()` |
| Test using CodePages fails | Provider not registered in test | Add `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` in test constructor |
