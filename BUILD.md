# Build & Technical Reference

## Prerequisites

- **OS:** Windows 10 / Windows 11
- **.NET SDK:** 10.0 ([download](https://dotnet.microsoft.com/download/dotnet/10.0)); `global.json` keeps newer major versions from being used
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

**Test counts:** 556 total (207 Core + 97 NWN1 + 74 BGEE + 30 Morrowind + 36 Fallout + 64 Shadowrun + 23 Runtime + 25 App)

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

The output includes `LICENSE.txt`, `NOTICE.txt` and `LICENSES/` (see `src/Directory.Build.targets`). Distribute the whole folder, not just the executable: the third-party licenses require their notices to go with it.

## CI and Releases

**Tests.** `.github/workflows/ci.yml` builds the solution and runs all tests on every push to `master` and every pull request. Each run has a report, `test-report.html`, under *Artifacts* at the bottom of its page; it opens in the browser and is kept for 30 days. `.github/test-report.ps1` makes it, also on your own PC. GitHub's runner has two slow cores and other test projects run at the same time, so a test should wait for its result with a generous limit, not sleep for a fixed time.

**Releases** are started by hand: on GitHub, *Actions > Release > Run workflow*, and choose which part of the version to raise. The workflow

1. raises the version of the last release (`v0.1.0` + patch = `0.1.1`); the first release takes `<Version>` from `Sayeth.App.csproj`;
2. runs the tests and `build-release.ps1`;
3. creates a **draft** release with the installer. Try the installer, edit the notes and press *Publish*, which also creates the tag. Delete the draft to discard it.

The version lives in the release tags, so no file has to be changed for a new one. The same build on your own PC, with the version given by hand:

```powershell
./build-release.ps1 -Version 0.2.0
```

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
|   |-- Sayeth.Games.BGEE        net10.0            Infinity Engine EE adapter — BG:EE, BG2:EE, IWD:EE, PST:EE (experimental)
|   |-- Sayeth.Games.Morrowind   net10.0            Morrowind adapter (process-memory dialogue reader, experimental)
|   |-- Sayeth.Games.Fallout      net10.0            Fallout 1 and 2 adapter (fixed-address process-memory reader, experimental)
|   |-- Sayeth.Games.Shadowrun   net10.0            Shadowrun: Dragonfall adapter (reads the game's .NET objects by name, experimental)
|   |-- Sayeth.Runtime           net10.0-windows    Composition layer: engine/adapter factories shared by App and Host
|   |-- Sayeth.Host              net10.0-windows    Console host app
|   |-- Sayeth.App               net10.0-windows    WPF settings UI app
|
|-- tests/
|   |-- Sayeth.Core.Tests        net10.0            207 tests (pipeline, speaker voices, TtsManager, playback host, streaming, config, engines, Qwen3 native layout)
|   |-- Sayeth.Games.NWN1.Tests  net10.0            97 tests (game-file genders, parser, watcher, combat filter, segments, adapter)
|   |-- Sayeth.Games.BGEE.Tests  net10.0            74 tests (game files, message log, line kinds, speaker gender, speech and description, adapter orchestration)
|   |-- Sayeth.Games.Morrowind.Tests  net10.0       30 tests (config, dialogue window, repeated replies, placeholders, speaker gender, orchestration, fragment rejection)
|   |-- Sayeth.Games.Fallout.Tests    net10.0       36 tests (config, build check, character genders, repeated replies, orchestration)
|   |-- Sayeth.Games.Shadowrun.Tests  net10.0       64 tests (.NET memory reader, conversations, story texts, speech bubbles, speech and description, orchestration)
|   |-- Sayeth.Runtime.Tests     net10.0-windows    23 tests (factories, voice heuristics, Piper catalog, Kokoro model lookup)
|   |-- Sayeth.App.Tests         net10.0-windows    25 tests (MainViewModel, keyboard listener)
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
| GitHubActionsTestLogger | 3.0.6 | Test results on GitHub (`tests/Directory.Build.props`) |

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

On an RTX 4090 Vulkan and CUDA measured the same (0.6B: ~11-12× real time; 1.7B: ~9×), so `build-release.ps1` ships CPU + Vulkan, and CUDA for architectures 75–120 only with `-QwenCuda`. It calls the script with `-SkipIfCurrent`, which keeps an existing build only if its stamp (`qwentts-version.txt`: commit, backend options and compiler) matches, so a developer's local build — e.g. CUDA for just their own GPU — is rebuilt rather than shipped. It also compiles with MSVC 14.29 (the "MSVC v142" component of Visual Studio), whatever newer version is installed: a newer compiler can need a newer VC++ runtime than `VisualCppRuntime` and the installer ask for.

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

### Memory Reading (BG:EE, BG2:EE, IWD:EE, PST:EE)

The Enhanced Editions run their interface on Lua 5.2, and every line the game displays is appended to a Lua list, `combatLog`. `LuaReader` walks from the Lua state to that global, which takes a few dozen small reads per 100ms poll.

- **Finding it.** Only the code that assigns the global `worldMessageBoxText` loads the Lua state's pointer right before that name, so `InfinityEngine` finds the pointer in any 64-bit build without knowing addresses.
- **New lines.** `InfinityLogTracker` goes by a line's place in the list, so repeats are spoken. A full log (256 lines plus ten) drops its eleventh line for each new one.
- **What a line is.** The engine colours text by meaning, whatever the language: `d7c8a0` replies and remarks, `ffb4b4` scripted lines, `96c8ff` journal, `bed7d7` dialogue as well as combat messages. Those last two are told apart by `worldNPCDialogText`, the dialogue window's text, which starts with the character's line and gets messages appended. A `d7c8a0` line is the player's reply while that window is open; the last reply can be logged a moment after the window closes, so one more look counts, for one reply.
- **Recorded remarks.** `dialog.tlk` names a sound for each text that has one, and so does `dialogf.tlk`, which some languages have for a female main character. Remarks with a sound are played by the game and not spoken again. Notes for the voice actors, such as `[MALE GREETING 6]`, are left out of the comparison.
- **Speaker gender.** The world screen's current dialogue holds the talking character's id, which leads to the creature and its gender. Offsets come from the EEex project's documentation; the creature must carry the same id and name, or the game files decide by name.

An earlier version scanned all memory for copies of the message window. The many copies it had to reconcile were strings Lua had discarded.

**Planescape: Torment** keeps its conversation in another list, `dialogTable`, with a table per line, so `TormentDialogReader` recognises a new line by its table's address. Replies on offer are in the list too; only they have a `marker`. The colours are `7da58c` for the character and `d7c8a0` for the player. Lines mix speech with description, and `TormentText` gives the latter to the Narrator:

- Speech is in `"..."`, `«...»` (Russian) or `“...”` (Chinese). The Ukrainian translation is the other way round: descriptions are in `(...)` and speech is plain.
- Three kinds of characters speak without quotes: Vhailor in `*...*`, the dabus in `(...)`, and the Transcendent One and Coaxmetal in capitals. Any other line without quotes is description.

Other messages go to `combatLog` without colours, so remarks can't be told from combat messages there and are not read.

### Memory Reading (Morrowind)

Morrowind writes no conversation log (only the quest journal), so dialogue is read from the open dialogue window in the live `Morrowind.exe`. `MorrowindDialogReader` walks the UI tree from the main menu root to the `MenuDialog` window and collects the text of its `MenuDialog_hyper` elements, one per reply. Addresses and layouts come from the MWSE project's documentation of the final `Morrowind.exe` (Steam's executable is encrypted on disk, so they can only be checked in a running game).

- **New replies.** The window keeps the whole conversation and appends an element per reply, so `MorrowindDialogTracker` recognises a new reply by its element, not its text: asking about a topic twice speaks it twice. Replies on screen when Sayeth attaches are not spoken.
- **Text.** The stored text still has `@topic#` links and placeholders such as `%PCName`; `MorrowindDialogText` strips the former and fills in the latter from the player's and speaker's records. A placeholder without a known value is left out.
- **Speaker gender.** A pointer property of the window leads to the speaker (mobile actor → reference → NPC), whose flag `0x1` means female. A property's type is a single byte; the bytes after it are garbage.
- **Safety.** Each object's type tag is verified, so an unknown build yields nothing rather than nonsense.

An earlier version searched all memory for `@topic#` markup instead. It spoke binary data and loading-screen tips that happened to match, skipped replies without a link, and could not tell a repeated reply from a leftover copy.

### Memory Reading (Fallout 1 and 2)

The games write no dialogue log (its `.MSG` text is packed in `MASTER.DAT`), so the
on-screen line is read from the live process. Unlike Morrowind, the engine hands us a
**fixed address**: it copies the current NPC reply, null-terminated, into a static
buffer in the executable image at a constant module RVA (`0x18DAF8` for the Steam +
Hi-Res Patch 4.1.8 build, `falloutwHR.exe`, image base `0x400000` → absolute
`0x58DAF8`). `FalloutMemoryReader` reads it each ~120ms poll, in the code page of the
selected language.

**New replies.** Two more fixed values tell when a line is new, even if its text repeats:

- `curReviewSlot` counts the replies of the conversation (up to 80; after that only changed
  text is noticed).
- `gReplyWin`, the reply window's handle, is -1 outside conversations. It matters because the
  counter restarts per conversation, so greeting the same person twice can show the same
  count and text. It stays open while bartering.

"Tell me about" answers overwrite the text without being counted, so changed text counts as
new too; asking about the same thing twice in a row is therefore spoken once. The line on
screen when Sayeth attaches is not spoken.

The Hi-Res Patch injects through `DDRAW.dll` but does not rebase the EXE, so the RVA is
stable for this build; the reader resolves the module base at runtime regardless.

Addresses differ between builds, so `FalloutBuild` lists them per build, keyed by the PE
header's TimeDateStamp; the reader refuses any other build, whose memory there holds
unrelated data. Known: the Hi-Res Patch 4.1.8 build and the `FALLOUTW.EXE` Steam ships, and
Fallout 2 US 1.02d.

**Fallout 2** keeps the same values under the same names, documented by fallout2-re for the
very executable Steam ships. Its Hi-Res Patch changes 38 bytes of that file and moves
nothing, so `fallout2.exe` and `fallout2HR.exe` are one build here. The prototype files are
the same too; only the archive format differs. There is no "Tell me about", and the reply
window also stays open on the party control screens.

**Speaker gender.** The engine's `dialog_target` pointer (named in fallout1-re, which was
made from Steam's `FALLOUTW.EXE`) holds the object being talked to; its prototype id is at
`+0x64`. `FalloutCharacters` maps ids to the gender stat (offset `0xB8` of each `.PRO`) read
from `master.dat`. To add a build, find `dialog_target` as the fifth of six consecutive
dwords initialised to `0, -1, 0, 0, 0, -1`, with ~20 code references; the reply buffer has 11.
`curReviewSlot` and `gReplyWin` follow it at `+0x180` and `+0x188`, with 16 references each.

### Memory Reading (Shadowrun: Dragonfall)

The game is a 32-bit Unity 4.3 program, so its code runs on Mono, which keeps the names of all
classes and fields in memory. `MonoReader` goes from the loaded assemblies to the class table of
`Assembly-CSharp`, and from there reads any object by field name. The offsets of Mono's own
structures were taken from the functions `mono.dll` exports. That file has no address
randomization and loads at `0x10000000`; the reader checks its PE timestamp and refuses other
builds. Names it can't find read as empty, so a changed game gives silence.

A poll takes about 0.2 ms, with one longer look (some 20 ms) when new classes have been loaded.

- **New lines.** `ConversationManager.currentNode` is the current line. A line that leads back to
  itself keeps its node, but the game creates new answer objects, so a change of the first answer
  counts too.
- **Half-finished changes.** The game sets the node before the text. Between two lines the window
  has no answers and doesn't wait for the Continue button, and text must read the same in two
  looks, 50 ms apart, before it is reported. A line clicked away sooner than that is not spoken.
- **Speaker.** A line can name its speaker by id or tag; otherwise it is the window's owner.
  `Player.thisGender` comes from the character's model. Where it has none, the portrait's name
  tells: `npc_humanfemale_alicesim`.
- **Description.** The game colours what its narrator says and `ShadowrunText` splits by those
  marks: `{{EDD085}}[Monika raises her arm.]{{-}}`. A few lines have a second opening mark in place
  of the closing one. An answer's requirement, `(Etiquette: Academic)`, has its own colours and is
  left out.
- **Picked answers.** They stay on screen for half a second. The reply is held back and
  spoken together with the line that follows, which would otherwise interrupt it.
- **Other texts.** Loading screens, titles over the scene and the ending go to the Narrator.
  Speech bubbles are reused objects, so a new one shows by its remaining time going up. They are
  skipped while a conversation or a title is on the screen.
- **Old objects.** Unity objects outlive their scene on the .NET side; their native pointer
  is then zero.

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
- The skip key comes from raw input (`WM_INPUT` with `RIDEV_INPUTSINK`), not `RegisterHotKey`: a game that
  sets `RIDEV_NOHOTKEYS` switches registered hotkeys off, and a hotkey no longer reaches other programs.
  Keys are compared by scan code, because letters and virtual-key codes move with the keyboard language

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
