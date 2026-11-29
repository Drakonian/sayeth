# Build & Technical Reference

## Prerequisites

- **OS:** Windows 10 / Windows 11
- **.NET SDK:** 8.0 or later ([download](https://dotnet.microsoft.com/download/dotnet/8.0))
- **IDE (optional):** Visual Studio 2022, JetBrains Rider, or VS Code with C# DevKit

## Build

```bash
# Clone and build
git clone <repo-url>
cd Sayeth
dotnet restore
dotnet build
```

Build output goes to `bin/Debug/net8.0/` (or `net8.0-windows/` for Windows-specific projects).

## Run

```bash
# WPF app (main UI)
dotnet run --project src/Sayeth.App

# Console host (headless, CLI)
dotnet run --project src/Sayeth.Host

# Console host with engine/game overrides
dotnet run --project src/Sayeth.Host -- --piper
dotnet run --project src/Sayeth.Host -- --supertonic --game Morrowind
```

## Tests

```bash
# Run all tests
dotnet test

# Run with verbose output
dotnet test -v normal

# Run specific test project
dotnet test tests/Sayeth.Core.Tests
dotnet test tests/Sayeth.Games.NWN1.Tests

# Run a single test by name
dotnet test --filter "FullyQualifiedName~SplitSegments_MixedQuotedAndNarration"
```

**Test counts:** 312 total (127 Core + 91 NWN1 + 40 BGEE + 18 Morrowind + 19 Fallout1 + 17 Runtime)

## Publish

```bash
# Single-file self-contained executable
dotnet publish src/Sayeth.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true

# Framework-dependent (smaller, requires .NET 8 runtime on target machine)
dotnet publish src/Sayeth.App -c Release -r win-x64

# Console host
dotnet publish src/Sayeth.Host -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

Published output: `src/Sayeth.App/bin/Release/net8.0-windows/win-x64/publish/`

---

## Solution Structure

```
Sayeth.sln
|
|-- src/
|   |-- Sayeth.Core              net8.0            Core library (interfaces, pipeline, config, watchers)
|   |-- Sayeth.TTS.Audio         net8.0            Shared NAudio playback host (Piper + Supertonic)
|   |-- Sayeth.TTS.Sapi          net8.0-windows    Windows SAPI TTS provider
|   |-- Sayeth.TTS.Piper         net8.0            Piper neural TTS provider
|   |-- Sayeth.TTS.Kokoro        net8.0            Kokoro neural TTS provider
|   |-- Sayeth.TTS.Supertonic    net8.0            Supertonic neural TTS provider
|   |-- Sayeth.Games.NWN1        net8.0            Neverwinter Nights 1 EE adapter
|   |-- Sayeth.Games.BGEE        net8.0            Infinity Engine EE adapter — BG:EE + BG2:EE (experimental)
|   |-- Sayeth.Games.Morrowind   net8.0            Morrowind adapter (process-memory dialogue reader, experimental)
|   |-- Sayeth.Games.Fallout1     net8.0            Fallout 1 adapter (fixed-address process-memory reader, experimental)
|   |-- Sayeth.Runtime           net8.0-windows    Composition layer: engine/adapter factories shared by App and Host
|   |-- Sayeth.Host              net8.0-windows    Console host app
|   |-- Sayeth.App               net8.0-windows    WPF settings UI app
|
|-- tests/
|   |-- Sayeth.Core.Tests        net8.0            127 tests (pipeline, TtsManager, playback host, config, engines)
|   |-- Sayeth.Games.NWN1.Tests  net8.0            91 tests (parser, watcher, combat filter, segments, adapter)
|   |-- Sayeth.Games.BGEE.Tests  net8.0            40 tests (config, line tracker, adapter orchestration, mechanical filter)
|   |-- Sayeth.Games.Morrowind.Tests  net8.0       18 tests (config, dialogue signature, orchestration, fragment rejection)
|   |-- Sayeth.Games.Fallout1.Tests   net8.0       19 tests (config, dialogue tracker change-detection, orchestration)
|   |-- Sayeth.Runtime.Tests     net8.0-windows    17 tests (factories, voice heuristics, Piper catalog)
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
| WPF (WindowsDesktopApp SDK) | UI framework for Sayeth.App |

## Target Frameworks

| Project | TFM | Why |
|---------|-----|-----|
| Sayeth.Core | `net8.0` | Pure library (memory watchers are Windows-only at runtime) |
| Sayeth.TTS.Audio | `net8.0` | NAudio playback host |
| Sayeth.TTS.Sapi | `net8.0-windows` | System.Speech requires Windows |
| Sayeth.TTS.Piper | `net8.0` | Cross-platform (runs piper.exe) |
| Sayeth.TTS.Kokoro | `net8.0` | Cross-platform (ONNX Runtime) |
| Sayeth.TTS.Supertonic | `net8.0` | Cross-platform (ONNX Runtime) |
| Sayeth.Games.NWN1 | `net8.0` | Pure library, file I/O only |
| Sayeth.Runtime | `net8.0-windows` | References SAPI (Windows) |
| Sayeth.Host | `net8.0-windows` | References Runtime |
| Sayeth.App | `net8.0-windows` | WPF requires Windows |

---

## Key Technical Details

### Piper Engine

Piper runs as an external process (`piper.exe`). Sayeth invokes it directly (bypassing PiperSharp's `InferAsync`) to control stdin encoding:

```
piper.exe --model "model.onnx" --config "model.onnx.json" --output-raw --length_scale 1.0
```

- **Input:** text via stdin (UTF-8 encoded)
- **Output:** raw PCM on stdout (16-bit, mono, at the model's declared `sample_rate` — read from the model config JSON)
- Sayeth wraps the raw PCM into a WAV header before playback via the shared `WaveOutPlaybackHost`
- Speed control: `--length_scale` (0.5 = 2x fast, 2.0 = 2x slow), mapped from the rate slider via `RateScale`

### SAPI Engine

Uses `System.Speech.Synthesis.SpeechSynthesizer` with per-utterance rate/volume applied directly on the synthesizer. Voice names come from Windows registry (installed TTS voices). COM-based voice enumeration is expensive, so results are cached. A pending-utterance counter backs `IsSpeaking` because `SpeakAsync` reports the Speaking state asynchronously.

### Text Processing

The pipeline uses .NET 8 `GeneratedRegex` (source-generated, zero-allocation regex) for HTML stripping and phonetic replacement. Combat log filtering uses runtime `Regex` (not `GeneratedRegex`) because patterns change based on the selected language at runtime.

### Log File Monitoring (NWN1)

Dual strategy:
1. `FileSystemWatcher` for instant change notifications
2. 500ms `System.Threading.Timer` as fallback (NWN1 buffers writes, FSW misses some)

File opened with `FileShare.ReadWrite` so NWN1 can keep writing. Seeks to end on start (only reads new lines). Detects file truncation (new game session) and resets.

### Memory Reading (Morrowind)

Morrowind writes no conversation log (only the quest journal), so dialogue is read from the live `Morrowind.exe` process (`ReadProcessMemory` over committed regions, same P/Invoke approach as the Infinity Engine adapter). Every loaded ESM dialogue string is resident, so prose alone can't tell what's on screen. The discriminator: the engine wraps recognized topic keywords in `@topic#` hyperlink markup **only** while rendering a response for display — the plain ESM copies never carry it. `MorrowindTextParser.TryNormalizeDialog` accepts a string only if it has that markup (and no `<` HTML, which marks journal/book text), then strips the markup and collapses whitespace; the normalized form is the de-dup key that collapses the engine's several processing-stage copies of one response into one. A near-pure-ASCII / word-spacing check rejects binary blobs (texture/color data) that happen to contain a stray `@…#` byte pattern. English text is assumed (the ASCII filter); a localized build would need its encoding handled.

The watcher baselines whatever is on screen at attach (recorded, not spoken) and then speaks each distinct response that appears afterward, de-duplicated by its normalized text (so a response — including one shared by many NPCs — is spoken once per session). It re-scans only the few regions that recently held dialogue each ~100ms poll for low latency, falling back to a full scan of private regions when those are quiet. Responses surfacing in one poll are reported as a batch and spoken as a single sequential utterance, so simultaneous lines (e.g. an NPC reply plus a journal/thought update) are read in order rather than interrupting each other.

While rendering, the engine leaves null-split copies of a response in memory (e.g. `…Daedra? \0You know…`), which scan as shorter suffix/prefix runs of the real line. Each poll's candidates are therefore filtered with `MorrowindTextParser.IsFragment` (longest-first) against the session history and each other, so only the complete line is spoken — without it those fragments were heard as extra, mid-sentence-truncated phrases.

### Memory Reading (Fallout 1)

Fallout 1 writes no dialogue log (its `.MSG` text is packed in `MASTER.DAT`), so the
on-screen line is read from the live process. Unlike Morrowind, the engine hands us a
**fixed address**: it copies the current NPC reply, null-terminated, into a static
buffer in the executable image at a constant module RVA (`0x18DAF8` for the Steam +
Hi-Res Patch 4.1.8 build, `falloutwHR.exe`, image base `0x400000` → absolute
`0x58DAF8`). `FalloutMemoryReader` reads `base + RVA` each ~120ms poll (one
`ReadProcessMemory`, no scanning); `FalloutDialogTracker` speaks a line only when the
buffer changes, so a re-read of the same line — or a transient garbage read — is
ignored. The value resident at attach is the baseline (already on screen) and primes
the tracker without being spoken; a game restart re-baselines via the reader's attach
counter.

The Hi-Res Patch injects through `DDRAW.dll` but does not rebase the EXE, so the RVA is
stable for this build; the reader resolves the module base at runtime regardless.
Vanilla `FALLOUTW.EXE`, FIXT, or Fallout et tu place the buffer elsewhere — override
`Fallout1Config.ReplyBufferRva` (and `ProcessNames`) for those. The reply buffer has no
speaker name attached, so every line uses one configured voice until per-NPC gender
detection lands.

### Mixed Dialog/Narration

Dialog lines with quoted speech are split into segments:
- `"I know" she smiles "so what?"` becomes 3 segments
- Quoted text uses the character voice (Male/Female)
- Unquoted text uses the Narrator voice
- Segments play sequentially as one logical utterance via `TtsManager.SpeakSequence()`

### Configuration

- Format: JSON via `System.Text.Json`
- Location: `%AppData%/Sayeth/config.json`
- Piper models: `%AppData%/Sayeth/models/`
- Piper executable: `%AppData%/Sayeth/piper/piper.exe`

### WPF App Architecture

- MVVM pattern with manual `INotifyPropertyChanged` (no MVVM toolkit)
- `AsyncRelayCommand` with `CommandManager.InvalidateRequerySuggested()` for auto button state
- Heavy operations run on `Task.Run` to keep UI responsive
- UI updates from background threads via `Dispatcher.BeginInvoke` (non-blocking)

---

## Troubleshooting

| Problem | Cause | Fix |
|---------|-------|-----|
| Build fails with locked DLL | Sayeth.App is still running | Close the app, then rebuild |
| Encoding 1251 not available | Missing CodePages provider | Call `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` |
| Piper sounds wrong for Ukranian | stdin encoding mismatch | Already fixed: uses BOM-less UTF-8 `StandardInputEncoding` |
| SAPI voices missing | Language pack not installed | Windows Settings > Time & Language > Speech > Add voices |
| App crashes silently on start | `Console.InputEncoding` in WPF | Don't set `Console.InputEncoding` in WPF apps (no console attached) |
| Lag/stutter with Piper | Orphaned piper.exe processes | Fixed: `Stop()` now kills piper.exe processes via `Process.Kill()` |
| Test using CodePages fails | Provider not registered in test | Add `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` in test constructor |
