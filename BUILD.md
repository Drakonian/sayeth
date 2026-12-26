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

Build output goes to `bin/Debug/net10.0/` (or `net10.0-windows/` for Windows-specific projects).

The Qwen3 engine also needs its native runtime, built once (see [Qwen3-TTS Engine](#qwen3-tts-engine)); without it every other engine still works:

```powershell
./native/build-qwentts.ps1 -Vulkan    # needs the Vulkan SDK; without -Vulkan the build is CPU only
```

## Run

```bash
# WPF app (main UI)
dotnet run --project src/Sayeth.App

# Console host (headless, CLI)
dotnet run --project src/Sayeth.Host

# Console host with engine/game overrides
dotnet run --project src/Sayeth.Host -- --piper
dotnet run --project src/Sayeth.Host -- --supertonic --game Morrowind
dotnet run --project src/Sayeth.Host -- --qwen3        # needs native/build-qwentts.ps1 first; downloads the model on first run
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

**Test counts:** 435 total (203 Core + 97 NWN1 + 43 BGEE + 30 Morrowind + 34 Fallout1 + 22 Runtime + 6 App)

## Publish

```bash
# Single-file self-contained executable
dotnet publish src/Sayeth.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true

# Framework-dependent (smaller, requires .NET 10 runtime on target machine)
dotnet publish src/Sayeth.App -c Release -r win-x64

# Console host
dotnet publish src/Sayeth.Host -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

Published output: `src/Sayeth.App/bin/Release/net10.0-windows/win-x64/publish/`

---

## Solution Structure

```
Sayeth.sln
|
|-- src/
|   |-- Sayeth.Core              net10.0            Core library (interfaces, pipeline, config, watchers)
|   |-- Sayeth.TTS.Audio         net10.0            Shared NAudio playback host (Piper, Supertonic, Qwen3)
|   |-- Sayeth.TTS.Sapi          net10.0-windows    Windows SAPI TTS provider
|   |-- Sayeth.TTS.Piper         net10.0            Piper neural TTS provider
|   |-- Sayeth.TTS.Kokoro        net10.0            Kokoro neural TTS provider
|   |-- Sayeth.TTS.Supertonic    net10.0            Supertonic neural TTS provider
|   |-- Sayeth.TTS.Qwen3         net10.0            Qwen3-TTS provider (qwentts.cpp via P/Invoke)
|   |-- Sayeth.Games.NWN1        net10.0            Neverwinter Nights 1 EE adapter
|   |-- Sayeth.Games.BGEE        net10.0            Infinity Engine EE adapter — BG:EE + BG2:EE (experimental)
|   |-- Sayeth.Games.Morrowind   net10.0            Morrowind adapter (process-memory dialogue reader, experimental)
|   |-- Sayeth.Games.Fallout1     net10.0            Fallout 1 adapter (fixed-address process-memory reader, experimental)
|   |-- Sayeth.Runtime           net10.0-windows    Composition layer: engine/adapter factories shared by App and Host
|   |-- Sayeth.Host              net10.0-windows    Console host app
|   |-- Sayeth.App               net10.0-windows    WPF settings UI app
|
|-- tests/
|   |-- Sayeth.Core.Tests        net10.0            203 tests (pipeline, speaker voices, TtsManager, playback host, streaming, config, engines, Qwen3 native layout)
|   |-- Sayeth.Games.NWN1.Tests  net10.0            97 tests (game-file genders, parser, watcher, combat filter, segments, adapter)
|   |-- Sayeth.Games.BGEE.Tests  net10.0            43 tests (game-file genders, config, line tracker, adapter orchestration, mechanical filter)
|   |-- Sayeth.Games.Morrowind.Tests  net10.0       30 tests (config, dialogue window, repeated replies, placeholders, speaker gender, orchestration, fragment rejection)
|   |-- Sayeth.Games.Fallout1.Tests   net10.0       34 tests (config, build check, character genders, dialogue tracker change-detection, orchestration)
|   |-- Sayeth.Runtime.Tests     net10.0-windows    22 tests (factories, voice heuristics, Piper catalog, Kokoro model lookup)
|   |-- Sayeth.App.Tests         net10.0-windows    6 tests (MainViewModel)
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
| PiperSharp | 1.0.7 | TTS.Piper | Piper neural TTS .NET wrapper |
| KokoroSharp.CPU | 0.6.6 | TTS.Kokoro | Kokoro neural TTS (ONNX inference + playback) |

### Test

| Package | Version | Purpose |
|---------|---------|---------|
| xUnit | 2.5.3 | Test framework |
| xunit.runner.visualstudio | 2.5.3 | VS/CLI test runner |
| Microsoft.NET.Test.Sdk | 17.8.0 | Test platform |
| coverlet.collector | 6.0.0 | Code coverage |

### Implicit (via .NET 10)

| Library | Purpose |
|---------|---------|
| System.Text.Json | Config serialization (no Newtonsoft) |
| System.Text.RegularExpressions | GeneratedRegex for compiled patterns |
| WPF (WindowsDesktopApp SDK) | UI framework for Sayeth.App |

## Target Frameworks

| Project | TFM | Why |
|---------|-----|-----|
| Sayeth.Core | `net10.0` | Pure library (memory watchers are Windows-only at runtime) |
| Sayeth.TTS.Audio | `net10.0` | NAudio playback host |
| Sayeth.TTS.Sapi | `net10.0-windows` | System.Speech requires Windows |
| Sayeth.TTS.Piper | `net10.0` | Cross-platform (runs piper.exe) |
| Sayeth.TTS.Kokoro | `net10.0` | Cross-platform (ONNX Runtime) |
| Sayeth.TTS.Supertonic | `net10.0` | Cross-platform (ONNX Runtime) |
| Sayeth.TTS.Qwen3 | `net10.0` | P/Invoke into qwentts.cpp; native libraries are built for win-x64 only |
| Sayeth.Games.NWN1 | `net10.0` | Pure library, file I/O only |
| Sayeth.Runtime | `net10.0-windows` | References SAPI (Windows) |
| Sayeth.Host | `net10.0-windows` | References Runtime |
| Sayeth.App | `net10.0-windows` | WPF requires Windows |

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

### Qwen3-TTS Engine

Qwen3-TTS runs in-process through [qwentts.cpp](https://github.com/ServeurpersoCom/qwentts.cpp), a C++/GGML port with a plain C ABI (`qwen.h`). The official release is PyTorch-only, and that route was measured at 1.5× *slower* than real time on an RTX 4090; qwentts.cpp runs 9–11× faster than real time on the same GPU.

**Native libraries.** qwentts.cpp publishes no binaries, so `native/build-qwentts.ps1` builds them from a pinned commit into `native/qwentts/win-x64/` (gitignored). `Sayeth.TTS.Qwen3.csproj` copies them next to the executable, which is where ggml looks for its backend DLLs:

| DLL | Role | Runtime requirement |
|-----|------|---------------------|
| `qwen.dll`, `ggml.dll`, `ggml-base.dll` | qwentts.cpp + ggml core | VC++ 2015-2022 runtime (already needed by ONNX Runtime) |
| `ggml-cpu-*.dll` | CPU backend, one per instruction-set level; ggml picks the best at runtime | — |
| `ggml-cuda.dll` (`-Cuda`) | NVIDIA backend | cuBLAS (`cublas64_*`, `cublasLt64_*`, ~500MB): CUDA toolkit on PATH, or bundled with `-BundleCudaRuntime` |
| `ggml-vulkan.dll` (`-Vulkan`) | Any-vendor GPU backend | GPU driver only |

A GPU backend that cannot load (e.g. no cuBLAS) is skipped silently; with both present ggml prefers CUDA, then Vulkan, then the CPU. Building needs Visual Studio C++ build tools, CMake 3.24+ and Ninja; `-Cuda` needs the CUDA toolkit and `-Vulkan` the Vulkan SDK.

On an RTX 4090 Vulkan and CUDA measured the same (0.6B: ~11-12× real time; 1.7B: ~9×), so `build-release.ps1` ships CPU + Vulkan, and CUDA for architectures 75–120 only with `-QwenCuda`. It calls the script with `-SkipIfCurrent`, which keeps an existing build only if its stamp (`qwentts-version.txt`: commit + backend options) matches, so a developer's local build — e.g. CUDA for just their own GPU — is rebuilt rather than shipped.

**First-run shader compilation.** On Vulkan the driver compiles every shader pipeline the first time an executable uses them (~10s, cached per executable afterwards; a driver update typically invalidates the cache). `Qwen3Engine` therefore warms up during loading with a short line and a 48-frame typical-length line — prompt processing picks kernels by prompt length, and the streamed codec decode steps through 1/2/4/8-frame chunks — so no compilation lands on a dialog line. On the CPU only the short line runs.

**Models.** GGUF conversions from `Serveurperso/Qwen3-TTS-GGUF` at a pinned revision, downloaded on first use into `%AppData%/Sayeth/qwen3/<revision>/` with resumable `.part` files: a talker GGUF per checkpoint (0.6B ~970MB, 1.7B ~2GB, Q8_0) plus the shared 12 Hz codec GGUF (~290MB).

**Interop** (`Qwen3Native`, `Qwen3Synthesizer`):

- Structs are blittable mirrors of `qwen.h` (UTF-8 `byte*` strings, C `bool` as `byte`); `Qwen3NativeLayoutTests` pins every size and offset to the values MSVC reports, so bump `Qwen3Native.AbiVersion` and those numbers together with the pinned commit
- **Streaming:** the `on_chunk` callback (an `[UnmanagedCallersOnly]` function pointer, state passed as a `GCHandle`) hands audio to `WaveOutPlaybackHost.OpenStream`; playback starts after ~0.3s of buffered audio when synthesis is faster than real time, otherwise when the line is complete, so slow CPUs never stutter
- **Cancellation:** the `cancel` callback reads the utterance's `CancellationToken`; the library polls it once per audio frame (~80ms)
- **Errors:** `qt_last_error` is thread-local and synthesis runs on the library's worker thread, so failures are also captured from the error-level log callback
- **Speed control:** there is no numeric speed parameter; on the 1.7B model the rate slider maps to an instruction ("Speak slowly."), which the 0.6B model ignores

### SAPI Engine

Uses `System.Speech.Synthesis.SpeechSynthesizer` with per-utterance rate/volume applied directly on the synthesizer. Voice names come from Windows registry (installed TTS voices). COM-based voice enumeration is expensive, so results are cached. A pending-utterance counter backs `IsSpeaking` because `SpeakAsync` reports the Speaking state asynchronously.

### Text Processing

The pipeline uses `GeneratedRegex` (source-generated, zero-allocation regex) for HTML stripping and phonetic replacement. Combat log filtering uses runtime `Regex` (not `GeneratedRegex`) because patterns change based on the selected language at runtime.

### Log File Monitoring (NWN1)

Dual strategy:
1. `FileSystemWatcher` for instant change notifications
2. 500ms `System.Threading.Timer` as fallback (NWN1 buffers writes, FSW misses some)

File opened with `FileShare.ReadWrite` so NWN1 can keep writing. Seeks to end on start (only reads new lines). Detects file truncation (new game session) and resets. A change notification waits 100ms before reading, so a burst of writes arrives as one batch and is spoken as one sequence.

### Memory Reading (Morrowind)

Morrowind writes no conversation log (only the quest journal), so dialogue is read from the open dialogue window in the live `Morrowind.exe`. `MorrowindDialogReader` walks the UI tree from the main menu root to the `MenuDialog` window and collects the text of its `MenuDialog_hyper` elements, one per reply. Addresses and layouts come from the MWSE project's documentation of the final `Morrowind.exe` (Steam's executable is encrypted on disk, so they can only be checked in a running game).

- **New replies.** The window keeps the whole conversation and appends an element per reply, so `MorrowindDialogTracker` recognises a new reply by its element, not its text: asking about a topic twice speaks it twice. Replies on screen when Sayeth attaches are not spoken.
- **Text.** The stored text still has `@topic#` links and placeholders such as `%PCName`; `MorrowindDialogText` strips the former and fills in the latter from the player's and speaker's records. A placeholder without a known value is left out.
- **Speaker gender.** A pointer property of the window leads to the speaker (mobile actor → reference → NPC), whose flag `0x1` means female. A property's type is a single byte; the bytes after it are garbage.
- **Safety.** Each object's type tag is verified, so an unknown build yields nothing rather than nonsense.

An earlier version searched all memory for `@topic#` markup instead. It spoke binary data and loading-screen tips that happened to match, skipped replies without a link, and could not tell a repeated reply from a leftover copy.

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

Addresses differ between builds, so `FalloutBuild` lists them per build, keyed by the PE
header's TimeDateStamp; the reader refuses any other build, whose memory there holds
unrelated data. Known: the Hi-Res Patch 4.1.8 build and the `FALLOUTW.EXE` Steam ships.

**Speaker gender.** The engine's `dialog_target` pointer (named in fallout1-re, which was
made from Steam's `FALLOUTW.EXE`) holds the object being talked to; its prototype id is at
`+0x64`. `FalloutCharacters` maps ids to the gender stat (offset `0xB8` of each `.PRO`) read
from `master.dat`. To add a build, find `dialog_target` as the fifth of six consecutive
dwords initialised to `0, -1, 0, 0, 0, -1`, with ~20 code references; the reply buffer has 11.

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
