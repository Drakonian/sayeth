# Sayeth

A local-first, game-agnostic Text-to-Speech engine for video games. Everything runs on your machine — no cloud APIs, no subscriptions, no internet required at runtime.

Sayeth reads in-game dialog in real time and speaks it aloud using Windows built-in voices (SAPI), neural voices (Piper), or premium-quality neural voices (Kokoro, Supertonic, Qwen3-TTS). It supports multiple languages, automatic voice gender assignment, combat log filtering, and phonetic pronunciation dictionaries for fantasy names.

Currently supports **Neverwinter Nights: Enhanced Edition**, with experimental support for **Baldur's Gate: Enhanced Edition**, **Baldur's Gate II: Enhanced Edition**, **Icewind Dale: Enhanced Edition** and **Planescape: Torment: Enhanced Edition** (dialog read from the interface's own data in game memory — same Infinity Engine, one shared adapter), **The Elder Scrolls III: Morrowind** (dialog read from its dialogue window in game memory), **Fallout** and **Fallout 2** (dialog read from a fixed engine buffer in game memory), and **Shadowrun: Dragonfall - Director's Cut** (dialog read from its conversation window in game memory), and a plugin architecture designed for adding more games.

---

## Table of Contents

- [Features](#features)
- [How It Works](#how-it-works)
- [Project Structure](#project-structure)
- [Requirements](#requirements)
- [Building from Source](#building-from-source)
- [Quick Start](#quick-start)
- [Setting Up NWN1 EE](#setting-up-nwn1-ee)
- [TTS Engines](#tts-engines)
- [Language Support](#language-support)
- [Voice Assignment](#voice-assignment)
- [Text Pipeline](#text-pipeline)
- [Phonetic Dictionaries](#phonetic-dictionaries)
- [Combat Log Filtering](#combat-log-filtering)
- [Configuration](#configuration)
- [Console Host](#console-host)
- [Architecture Deep Dive](#architecture-deep-dive)
- [Adding a New Game](#adding-a-new-game)
- [Adding a New TTS Engine](#adding-a-new-tts-engine)
- [Testing](#testing)
- [Tech Stack](#tech-stack)
- [Known Limitations](#known-limitations)
- [Contributing](#contributing)
- [License](#license)

---

## Features

- **Five TTS engines:**
  - **Windows SAPI** — uses system-installed voices, zero setup, works out of the box
  - **Piper Neural TTS** — natural-sounding neural voices, downloadable from HuggingFace, 30+ languages
  - **Kokoro Neural TTS** — premium quality (#1 on HuggingFace TTS Arena), 54 built-in voices, 9 languages, auto-downloads on first use
  - **Supertonic Neural TTS** — fast on-device neural TTS (Supertonic 3, 99M), 10 built-in voices, 31 languages including Ukrainian, auto-downloads on first use
  - **Qwen3-TTS** — expressive LLM-based neural TTS (Alibaba Qwen, 0.6B / 1.7B) running natively via qwentts.cpp, 9 preset voices, 10 languages, streams speech within milliseconds on a GPU, auto-downloads on first use
- **Real-time dialog reading** — monitors the game's log file and speaks new dialog lines as they appear
- **Voice gender assignment** — separate voices for male NPCs, female NPCs, narrator, and the player character, with a character-to-gender mapping dictionary
- **Combat log filtering** — automatically skips attack rolls, damage numbers, saving throws, skill checks, and other mechanical messages (English, Ukrainian)
- **Multi-language support** — 24 languages with automatic encoding detection (UTF-8, Windows-1251 for Cyrillic)
- **Text processing pipeline** — strips HTML tags, normalizes whitespace, and applies phonetic pronunciation corrections for fantasy names
- **Piper model browser** — browse, filter by language, and download neural TTS models directly from the app
- **Speed and volume control** — adjustable speech speed (-10 to +10) and volume (0-100), works for both SAPI and Piper
- **Interrupt mode** — new dialog immediately interrupts the current speech, so you never wait for stale lines to finish
- **Skip key** — ends the current line without leaving the game; Scroll Lock by default, any key or combination can be chosen, and it works in every keyboard language
- **WPF app** — dark theme with the logo's amber as its accent; the status dot takes the colour of the voice role currently speaking, and errors show in red; the Dialog Log shows each line with the role it was routed to, and any line can be replayed (double-click, Enter, or its play button); tabbed settings for engine, voices, game, language, encoding
- **Console host** — headless alternative for command-line usage
- **Persistent configuration** — all settings saved to JSON, survives restarts
- **Plugin architecture** — adding new games only requires implementing a single `IGameAdapter` interface

---

## How It Works

```
Game (e.g. NWN1 log file)
  |
  v
IGameAdapter          Watches the game for new text (log file, memory, hooks)
  |
  v
ITextEvent            Structured event: text, type (Dialog/Narration/Bark), suggested voice
  |
  v
TextPipeline          Chain of processors:
  |                     1. HtmlStripper — removes <tags>
  |                     2. PhoneticReplacer — fixes pronunciation ("Aribeth" -> "Ah-ri-beth")
  |                     3. WhitespaceNormalizer — collapses whitespace, trims
  v
TtsManager            Routes to the correct voice profile, handles interrupt/queue logic
  |
  v
ITtsEngine            Speaks via SAPI or Piper
  |
  v
Audio Output          Your speakers/headphones
```

When a game produces dialog, the adapter parses it into a structured `ITextEvent` containing the text, the event type (dialog, narration, bark, system message), and a suggested voice type (male, female, narrator, protagonist). The text passes through the processing pipeline for cleanup and pronunciation fixes, then the TTS manager selects the appropriate voice profile and speaks it.

---

## Project Structure

```
Sayeth.sln
|
|-- src/
|   |-- Sayeth.Core/              Core library (net10.0)
|   |   |-- TTS/
|   |   |   |-- ITtsEngine.cs        TTS provider interface
|   |   |   |-- TtsManager.cs        Orchestrator: interrupt/queue, voice routing
|   |   |   |-- VoiceProfile.cs      Voice settings: name, rate, volume, pitch
|   |   |   |-- VoiceType.cs         Enum: Narrator, Female, Male, Protagonist
|   |   |-- TextPipeline/
|   |   |   |-- ITextProcessor.cs    Pipeline step interface
|   |   |   |-- TextPipeline.cs      Chain of processors
|   |   |   |-- HtmlStripper.cs      Compiled regex tag removal
|   |   |   |-- PhoneticReplacer.cs  Regex-based pronunciation fixes (from JSON)
|   |   |   |-- WhitespaceNormalizer.cs
|   |   |-- GameAdapter/
|   |   |   |-- IGameAdapter.cs      Game plugin interface
|   |   |   |-- ITextEvent.cs        Text event interface
|   |   |   |-- TextEvent.cs         Concrete implementation
|   |   |   |-- TextEventType.cs     Enum: Dialog, Narration, Bark, Journal, System, UI
|   |   |   |-- SpeakerVoices.cs     Speaker name -> voice: dictionary, game data, partial names
|   |   |   |-- LogFileWatcher.cs    FileSystemWatcher + 500ms polling timer, delivers lines in batches
|   |   |-- GameData/
|   |   |   |-- GameFolder.cs        Finds the installed game (process, Steam)
|   |   |   |-- GameVoiceLoader.cs   Background load of character genders
|   |   |   |-- CharacterGenders.cs  Majority vote per name
|   |   |   |-- KeyArchive.cs        BioWare KEY/BIF archives
|   |   |-- Downloads/
|   |   |   |-- ResumableDownload.cs Resumable model download, used by Kokoro and Qwen3
|   |   |-- Config/
|   |       |-- SayethConfig.cs   Root config model
|   |       |-- KeyCombo.cs       A key by its place on the keyboard, with modifiers
|   |       |-- ConfigManager.cs     JSON load/save
|   |
|   |-- Sayeth.TTS.Audio/         Shared playback host (net10.0)
|   |   |-- WaveOutPlaybackHost.cs   NAudio playback + utterance cancellation,
|   |   |                            used by Piper, Supertonic and Qwen3
|   |   |-- PcmStreamWriter.cs       Streamed playback for engines that synthesize in chunks
|   |
|   |-- Sayeth.TTS.Sapi/          Windows SAPI provider (net10.0-windows)
|   |   |-- SapiEngine.cs            System.Speech.Synthesis wrapper with SSML
|   |
|   |-- Sayeth.TTS.Piper/         Piper neural TTS provider (net10.0)
|   |   |-- PiperEngine.cs           piper.exe inference + WaveOutPlaybackHost
|   |   |-- PiperModelManager.cs     Download/install Piper + voice models
|   |
|   |-- Sayeth.TTS.Kokoro/        Kokoro neural TTS provider (net10.0)
|   |   |-- KokoroEngine.cs          KokoroSharp wrapper with built-in playback
|   |
|   |-- Sayeth.TTS.Supertonic/    Supertonic 3 neural TTS provider (net10.0)
|   |   |-- SupertonicEngine.cs      ITtsEngine with NAudio playback
|   |   |-- SupertonicSynthesizer.cs ONNX inference pipeline (4 models)
|   |   |-- SupertonicModelManager.cs Auto-download assets from HuggingFace
|   |   |-- SupertonicTextProcessor.cs Text preprocessing + sentence chunking
|   |   |-- SupertonicLanguages.cs   Language code mapping (31 languages)
|   |
|   |-- Sayeth.TTS.Qwen3/         Qwen3-TTS provider via qwentts.cpp (net10.0)
|   |   |-- Qwen3Engine.cs           ITtsEngine with streaming playback
|   |   |-- Qwen3Synthesizer.cs      Native context: load, streamed synthesis, cancellation
|   |   |-- Qwen3Native.cs           P/Invoke bindings for qwen.h (C ABI)
|   |   |-- Qwen3ModelManager.cs     GGUF download from HuggingFace (resumable)
|   |   |-- Qwen3Model.cs            0.6B / 1.7B CustomVoice checkpoints
|   |   |-- Qwen3Voices.cs           Preset speakers, language mapping, speed instructions
|   |
|   |-- Sayeth.Games.NWN1/        NWN1 EE adapter (net10.0)
|   |   |-- Nwn1Adapter.cs           IGameAdapter implementation
|   |   |-- Nwn1TextParser.cs        Log line parser with combat filtering
|   |   |-- Nwn1Config.cs            NWN-specific settings
|   |   |-- Nwn1ChatLog.cs           Checks and turns on the game's chat log setting
|   |
|   |-- Sayeth.Games.BGEE/        Infinity Engine EE adapter — BG:EE, BG2:EE, IWD:EE, PST:EE (net10.0, experimental)
|   |   |-- BgeeAdapter.cs           IGameAdapter implementation (GameName from config)
|   |   |-- InfinityDialogWatcher.cs Poll loop
|   |   |-- InfinityDialogReader.cs  New lines of the message log, and who says them
|   |   |-- TormentDialogReader.cs   The same for Planescape's conversation list
|   |   |-- TormentText.cs           Speech and description in Planescape's text
|   |   |-- InfinityLine.cs          What kind of line it is: dialogue, reply, remark, message
|   |   |-- InfinityLogTracker.cs    Which lines are new
|   |   |-- InfinitySpeaker.cs       Gender of the character talking
|   |   |-- LuaReader.cs             Reads the game's interface variables
|   |   |-- InfinityEngine.cs        Finds those variables in any build
|   |   |-- InfinityCharacters.cs    Character genders and recorded texts from the game files
|   |   |-- BgeeConfig.cs            Per-game settings (name, process, read toggles)
|   |
|   |-- Sayeth.Games.Morrowind/   Morrowind adapter (net10.0, experimental)
|   |   |-- MorrowindAdapter.cs      IGameAdapter implementation
|   |   |-- MorrowindDialogWatcher.cs Poll loop + baseline
|   |   |-- MorrowindDialogReader.cs Replies and speaker from the open dialogue window
|   |   |-- MorrowindDialogTracker.cs Which replies are new
|   |   |-- MorrowindDialogText.cs   Link markup and %PCName placeholders
|   |   |-- MorrowindMemory.cs       Typed reads, addresses and layouts
|   |   |-- MorrowindConfig.cs       Per-game settings (name, dialogue voice)
|   |
|   |-- Sayeth.Games.Fallout/     Fallout adapter — Fallout 1 and 2 (net10.0, experimental)
|   |   |-- FalloutAdapter.cs        IGameAdapter implementation
|   |   |-- FalloutMemoryReader.cs   Reads the fixed reply buffer (base + RVA)
|   |   |-- FalloutDialogWatcher.cs  Poll loop + baseline priming
|   |   |-- FalloutDialogTracker.cs  Which replies are new
|   |   |-- FalloutConfig.cs         Per-game settings (process names, builds, voice)
|   |   |-- FalloutBuild.cs         Memory layout of each supported build
|   |   |-- FalloutCharacters.cs    Character genders from master.dat
|   |   |-- DatArchive.cs           DAT archive reader (LZSS)
|   |
|   |-- Sayeth.Games.Shadowrun/   Shadowrun: Dragonfall adapter (net10.0, experimental)
|   |   |-- ShadowrunAdapter.cs      IGameAdapter implementation
|   |   |-- ShadowrunDialogWatcher.cs Poll loop
|   |   |-- ShadowrunDialogReader.cs New lines from the three readers below
|   |   |-- ConversationReader.cs    The conversation window and the answer the player picks
|   |   |-- StoryTextReader.cs       Loading screens, titles over the scene, the ending
|   |   |-- FloatingTextReader.cs    Speech bubbles, descriptions over things
|   |   |-- CharacterReader.cs       Who is speaking, and their gender
|   |   |-- ShadowrunText.cs         Speech and description
|   |   |-- MonoReader.cs            Reads a Unity game's .NET objects by class and field name
|   |
|   |-- Sayeth.Runtime/           Composition layer (net10.0-windows)
|   |   |-- TtsEngineFactory.cs      Engine construction by name + voice heuristics
|   |   |-- GameAdapterFactory.cs    Adapter construction by game key (pipeline, voice map)
|   |   |-- PiperCatalog.cs          Piper model browsing/downloading
|   |
|   |-- Sayeth.Host/              Console app (net10.0-windows)
|   |   |-- Program.cs               CLI entry point (built on Sayeth.Runtime)
|   |
|   |-- Sayeth.App/               WPF settings UI (net10.0-windows)
|       |-- MainWindow.xaml           Header, now-speaking panel, tabs: TTS Engine, Game Settings, Dialog Log
|       |-- Themes/
|       |   |-- Tokens.xaml           Colours, brushes, fonts, logo (contrast rules are noted in the file)
|       |   |-- Controls.xaml         Implicit/keyed styles and templates for every control used
|       |-- Assets/                   App icon + embedded Fixel fonts
|       |-- Input/
|       |   |-- KeyboardListener.cs   Key presses while any program is in front (raw input)
|       |   |-- KeyComboText.cs       Names of keys for the UI
|       |-- ViewModels/
|           |-- MainViewModel.cs      MVVM ViewModel (built on Sayeth.Runtime)
|           |-- DialogLogEntry.cs     One logged line: time, text, voice role, event type
|           |-- BaseViewModel.cs      INotifyPropertyChanged base
|           |-- RelayCommand.cs       RelayCommand + AsyncRelayCommand (+ typed variant)
|
|-- tests/
|   |-- Sayeth.Core.Tests/        TextPipeline, TtsManager, Config, PlaybackHost, engines
|   |-- Sayeth.Games.NWN1.Tests/  TextParser, LogFileWatcher, Adapter
|   |-- Sayeth.Games.BGEE.Tests/  Message log, line kinds, speaker, game files, adapter orchestration
|   |-- Sayeth.Games.Morrowind.Tests/  Dialogue window, repeated replies, text, orchestration
|   |-- Sayeth.Games.Fallout.Tests/  Repeated replies, game files, orchestration, config
|   |-- Sayeth.Games.Shadowrun.Tests/  Conversations, story texts, speech bubbles, orchestration
|   |-- Sayeth.Runtime.Tests/     Engine/adapter factories, Piper catalog
|   |-- Sayeth.App.Tests/         MainViewModel: engine loading, cancelling, voice selection, skip key
|
|-- native/
|   |-- build-qwentts.ps1         Builds the qwentts.cpp native libraries (CPU, optional CUDA/Vulkan)
|
|-- dictionaries/
    |-- phonetic-common.json          Shared pronunciation fixes (extensible)
    |-- phonetic-nwn1.json            28 Faerun name pronunciations
    |-- voices-nwn1.json              40 character-to-gender mappings (English + Other languages)
    |-- voices-bgee.json              BG:EE character-to-gender mappings
    |-- voices-bg2ee.json             BG2:EE character-to-gender mappings (SoA + ToB + EE companions)
```

---

## Requirements

- **OS:** Windows 10 or Windows 11
- **.NET:** .NET 10 Runtime (or SDK for building from source)

### Per-Engine Requirements

| Engine | Setup | Download Size | Languages | Quality |
|--------|-------|--------------|-----------|---------|
| **SAPI** | None (uses Windows voices) | 0 | Depends on installed voice packs | Basic (robotic) |
| **Piper** | Click "Install Piper" + download a model | ~20MB + 20-80MB per model | 30+ languages | Good (neural) |
| **Kokoro** | None (auto-downloads on first use) | ~320MB model (one-time) | 9 languages (EN, JP, ZH, ES, FR, IT, PT, HI) | Excellent (neural, #1 on HuggingFace) |
| **Supertonic** | None (auto-downloads on first use) | ~400MB model (one-time) | 31 languages (incl. UK, RU, PL, CS) | Excellent (neural, 44.1kHz) |
| **Qwen3** | None for players (auto-downloads on first use); developers build the native runtime once | ~1.3GB (0.6B) or ~2.3GB (1.7B) model (one-time) | 10 languages (EN, ZH, JA, KO, DE, FR, RU, PT, ES, IT) | Excellent (LLM-based neural, expressive) |

**SAPI:** Install additional language packs from Windows Settings > Time & Language > Speech.

**Piper:** Requires the Piper executable and at least one voice model. Both are downloaded through the app UI. Models stored at `%AppData%/Sayeth/models/`. Piper runs as a separate process (`piper.exe`) — CPU only.

**Kokoro:** The 320MB ONNX model downloads automatically on first use. Includes 54 built-in voices (no separate model downloads). Uses [KokoroSharp](https://github.com/Lyrcaxis/KokoroSharp) for inference. Runs on CPU.

**Supertonic:** The ~400MB ONNX assets (4 models + 10 voice styles) download automatically from HuggingFace on first use. Inference is ported from the official [Supertonic C# example](https://github.com/supertone-inc/supertonic) and runs on CPU via ONNX Runtime. Models stored at `%AppData%/Sayeth/supertonic/`.

**Qwen3:** Runs in-process through [qwentts.cpp](https://github.com/ServeurpersoCom/qwentts.cpp), a C++/GGML port of Qwen3-TTS; no Python involved. The GGUF model downloads automatically on first use to `%AppData%/Sayeth/qwen3/`. It runs on the GPU through Vulkan (any vendor, needs only the graphics driver), otherwise on the CPU. The native libraries ship next to `Sayeth.exe`; when building from source, create them once with `native/build-qwentts.ps1` (see [BUILD.md](BUILD.md#qwen3-tts-engine)).

---

## Building from Source

```bash
git clone <repo-url>
cd Sayeth
dotnet build
```

The Qwen3 engine additionally needs its native runtime, built once with Visual Studio C++ build tools, CMake and Ninja (`-Vulkan` needs the [Vulkan SDK](https://vulkan.lunarg.com/); without it the build is CPU only). Every other engine works without it:

```powershell
./native/build-qwentts.ps1 -Vulkan
```

To run the WPF app:

```bash
dotnet run --project src/Sayeth.App
```

To run the console host:

```bash
dotnet run --project src/Sayeth.Host
```

To run tests:

```bash
dotnet test
```

To publish as a single-file executable:

```bash
dotnet publish src/Sayeth.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

---

## Quick Start

1. Build and launch the WPF app (`dotnet run --project src/Sayeth.App`)
2. Go to the **Game Settings** tab
3. Select your **Language** (this auto-configures encoding and filters combat log patterns)
4. Verify the **Log Folder** points to your NWN1 logs directory
5. Go to the **TTS Engine** tab
6. Choose **SAPI** (instant, uses system voices), **Piper** (good quality, 30+ languages), **Kokoro** (best quality, auto-downloads), **Supertonic** (fast neural, 31 languages incl. Ukrainian, auto-downloads), or **Qwen3** (expressive LLM-based voices, best with a GPU, auto-downloads)
7. Select voices for Male, Female, and Narrator roles
8. Adjust Speed and Volume sliders
9. Click the **▶** button next to a voice to verify it works
10. Click **Start** — Sayeth will begin reading dialog from NWN1 in real time
11. Press **Scroll Lock** in the game to skip the rest of a line
12. Click **Save Config** to persist your settings

### Skip Key

To use another key, click the button next to **Skip line key** under **TTS Engine → Speech Settings** and press the key you want, alone or with Ctrl, Alt or Shift. Many laptops have no Scroll Lock key, so you will want to do this there.

- The key is remembered by its place on the keyboard, so it stays the same when you switch the keyboard language.
- The game receives the key as well. Choose one it doesn't use.
- If the game runs as administrator, run Sayeth as administrator too; otherwise Windows may not pass the key on to it.

---

## Setting Up NWN1 EE

Neverwinter Nights: Enhanced Edition must be configured to write chat/dialog to a log file. It doesn't do so by default.

### Step 1: Enable Chat Logging

Press **Start** in Sayeth. If the game isn't writing its chat log, Sayeth says so and shows a **Turn on chat log** button. Close the game and press it once. The old settings are kept beside the file as `settings.tml.sayeth-backup`.

To do it by hand, close the game first, because it saves its settings when it exits and would undo the change. Then edit `Documents/Neverwinter Nights/settings.tml`:

```toml
[game.log.chat.all]
enabled = true
```

The game writes this section itself, with `enabled = false`, so change it there instead of adding a second one.

This tells NWN1 EE to write all dialog, chat, and system messages to `nwclientLog1.txt`.

### Step 2: Log File Location

By default, Sayeth looks for logs in:

```
Documents/Neverwinter Nights/logs/nwclientLog1.txt
```

If your installation is in a non-standard location, use the **Browse** button in Game Settings to point to the correct logs directory.

### Step 3: How Log Monitoring Works

Sayeth uses a dual monitoring strategy:

1. **FileSystemWatcher** — provides instant notification when the log file changes
2. **500ms polling timer** — reliable fallback because NWN1 buffers log writes and FileSystemWatcher doesn't always detect them immediately

The watcher opens the log file with `FileShare.ReadWrite` so it doesn't interfere with NWN1 writing to it. On startup, it seeks to the end of the file so only new dialog is read (not the entire log history).

When NWN1 starts a new game session, the log file may be truncated. The watcher detects this (file length < last read position) and resets automatically.

### NWN1 Log Format

The log file contains lines like:

```
[CHAT WINDOW TEXT] [Sat Mar  7 00:45:12] Aribeth: Welcome to Neverwinter, adventurer.
[CHAT WINDOW TEXT] [Sat Mar  7 00:45:20] You chose: I'm here to help.
[CHAT WINDOW TEXT] [Sat Mar  7 00:47:54] Eayle Smithdaughter attacks Aarin Gend : *hit* : (14 + 15 = 29)
```

The parser extracts the speaker name and dialog text, identifies the event type (dialog, player choice, DM narration, emote), and filters out combat/mechanical lines.

---

## TTS Engines

### SAPI (Windows Speech API)

The default engine. Uses voices installed on your Windows system.

- **Pros:** Zero setup, low latency, reliable
- **Cons:** Robotic-sounding, limited language support without installing language packs
- **Common voices:** Microsoft David (male), Microsoft Zira (female), Microsoft Mark
- **Adding languages:** Go to Windows Settings > Time & Language > Speech > Add voices

Voice selection, rate (-10 to +10), and volume (0-100) are applied per-utterance directly on the synthesizer, preserving the full granularity of the sliders.

### Piper (Neural TTS)

High-quality neural text-to-speech using [Piper](https://github.com/OHF-Voice/piper1-gpl/).

- **Pros:** Natural-sounding, many languages and voices, free and open source
- **Cons:** Requires download (~20MB for Piper + ~20-80MB per voice model), slightly higher latency

#### Setting Up Piper

1. In the **TTS Engine** tab, select "Piper" as the engine
2. Click **Install Piper** — downloads and extracts the Piper executable (~20MB)
3. Click **Browse** next to the Model field — fetches the full model list from HuggingFace, filtered by your selected language
4. Select a model from the dropdown (e.g., `en_US-lessac-medium`)
5. Click **Download Model** — downloads the voice model files

Models are stored in `%AppData%/Sayeth/models/`. Installed models appear with a checkmark in the browser.

#### Model Naming Convention

Piper models follow the pattern: `{language}_{region}-{name}-{quality}`

- `en_US-lessac-medium` — English (US), Lessac voice, medium quality
- `en_GB-alba-medium` — English (UK), Alba voice
- `uk_UA-ukrainian_tts-medium` — Ukrainian

Quality levels: `low` (fastest), `medium` (balanced), `high` (best quality, slowest)

#### Speed Control for Piper

The speed slider maps to Piper's `--length_scale` parameter:

| Speed slider | length_scale | Effect |
|-------------|-------------|--------|
| -10 | 1.5 | Very slow |
| -5 | 1.25 | Slow |
| 0 | 1.0 | Normal |
| +5 | 0.75 | Fast |
| +10 | 0.5 | Very fast |

Volume is controlled via NAudio's `WaveOutEvent.Volume` (0.0 to 1.0).

### Kokoro (Premium Neural TTS)

The highest quality engine, using [Kokoro 82M](https://github.com/hexgrad/kokoro) via [KokoroSharp](https://github.com/Lyrcaxis/KokoroSharp).

- **Pros:** Best voice quality (ranked #1 on HuggingFace TTS Arena), 54 built-in voices, no separate model downloads, fast inference
- **Cons:** Fewer languages than Piper (9 vs 30+), no Ukrainian/Others yet, 320MB model download on first use

#### Setting Up Kokoro

1. In the **TTS Engine** tab, select "Kokoro" as the engine
2. Select voices for Male, Female, and Narrator from the dropdown
3. Click a play button to test — the model downloads automatically on first use (~320MB)

#### Kokoro Voice Naming

Voices follow the pattern: `{lang}{gender}_{name}`

| Prefix | Meaning |
|--------|---------|
| `af_` | American English, Female |
| `am_` | American English, Male |
| `bf_` | British English, Female |
| `bm_` | British English, Male |
| `jf_`, `jm_` | Japanese |
| `zf_`, `zm_` | Mandarin Chinese |
| `ef_`, `em_` | Spanish |
| `ff_` | French |
| `hf_`, `hm_` | Hindi |
| `if_`, `im_` | Italian |
| `pf_`, `pm_` | Brazilian Portuguese |

Popular voices: `af_heart`, `af_bella`, `am_adam`, `am_michael`, `bf_emma`, `bm_george`.

### Supertonic (Fast Multilingual Neural TTS)

Fast on-device neural TTS using [Supertonic 3](https://github.com/supertone-inc/supertonic) (99M parameters, 44.1kHz output).

- **Pros:** 31 languages including Ukrainian/Russian/Polish/Czech (the Slavic coverage Kokoro lacks), fast CPU inference, studio-grade 44.1kHz audio, single ~400MB auto-download
- **Cons:** 10 voice presets (fewer than Kokoro's 54), all voices speak every language with a slight English-trained accent

#### Setting Up Supertonic

1. In the **TTS Engine** tab, select "Supertonic" as the engine
2. Select voices for Male, Female, and Narrator — `M1`–`M5` are male, `F1`–`F5` are female
3. Click a play button to test — the model downloads automatically on first use (~400MB)

Synthesis uses the **Language** selected in Game Settings. Languages outside Supertonic's list (e.g. Chinese, Norwegian) fall back to its language-agnostic mode (`na`), which guesses pronunciation from the text itself.

#### Speed Control for Supertonic

The speed slider maps to Supertonic's speed parameter (0.7–2.0, natural default 1.05): slider 0 = 1.05, +10 = 2.0, -10 = 0.7.

### Qwen3-TTS (Expressive LLM-based Neural TTS)

[Qwen3-TTS](https://github.com/QwenLM/Qwen3-TTS) CustomVoice models (Alibaba Qwen), run in-process through [qwentts.cpp](https://github.com/ServeurpersoCom/qwentts.cpp) — a C++/GGML port — rather than the official PyTorch package, which is slower than real time even on a high-end GPU.

- **Pros:** Very natural, expressive delivery; streams audio, so speech starts almost immediately; runs on any GPU through Vulkan, or the CPU
- **Cons:** Larger download than Kokoro/Supertonic; 9 voices; 10 languages (no Ukrainian/Polish/Czech — those fall back to auto-detection with a foreign accent); speed control only on the 1.7B model

Measured on an RTX 4090 and a 12-thread Intel CPU. Vulkan and CUDA perform the same on the 4090, so releases ship Vulkan, which works on NVIDIA, AMD and Intel GPUs alike:

| Model | Download | GPU (Vulkan or CUDA) | CPU only |
|-------|----------|----------------------|----------|
| 0.6B | ~1.3GB | ~11× faster than real time, first audio in ~15-30ms | ~1.7× faster than real time, first audio in ~80ms |
| 1.7B | ~2.3GB | ~9.5× faster than real time, first audio in ~15-30ms | ~1.3× faster than real time, first audio in ~150ms |

The very first launch on a machine (and typically again after a graphics-driver update) takes ~10 seconds longer while the driver compiles Qwen3's GPU shaders; this happens during "Preparing Qwen3-TTS…", before any dialog plays, and later launches are instant.

#### Setting Up Qwen3-TTS

1. In the **TTS Engine** tab, select "Qwen3" as the engine and pick the **Model**: 0.6B (faster, smaller) or 1.7B (higher quality, follows the Speed slider)
2. Select voices for Male, Female, and Narrator
3. Click a play button to test — the model downloads automatically on first use; the status bar then shows the device it runs on

#### Qwen3 Voices

| Voice | Gender | Native language |
|-------|--------|-----------------|
| `Ryan`, `Aiden` | Male | English |
| `Uncle_Fu` | Male | Chinese |
| `Dylan`, `Eric` | Male | Chinese (Beijing / Sichuan dialect) |
| `Serena`, `Vivian` | Female | Chinese |
| `Ono_Anna` | Female | Japanese |
| `Sohee` | Female | Korean |

Every voice speaks every supported language, but sounds most natural in its native one. Synthesis uses the **Language** selected in Game Settings.

#### Which Device Qwen3 Uses

Nothing needs configuring: Sayeth picks the GPU automatically if its driver supports Vulkan 1.2, and otherwise the CPU. The Qwen3 panel in the **TTS Engine** tab shows what it chose, e.g. "0.6B model running on NVIDIA GeForce RTX 4090 (Vulkan0)". Messages you may see there:

| Message | Meaning |
|---------|---------|
| *running on the CPU (no supported GPU found)* | No GPU with a Vulkan 1.2 driver; Qwen3 works, just slower. Updating the graphics driver can help |
| *can't use the GPU (… doesn't have enough free video memory); switching to the CPU* | The GPU was found but couldn't hold the model, so Sayeth fell back to the CPU automatically. Close other GPU-heavy programs, or pick the 0.6B model |
| *… is slower than real time on this PC …* | This PC can't generate speech as fast as it plays, so each line waits until it's complete. Kokoro or Supertonic will feel faster here |
| *engine files are missing from the Sayeth folder* | Reinstall Sayeth; if it happens again, check your antivirus quarantine |
| *the Microsoft Visual C++ Redistributable (x64) is missing* | Install it from the link in the message, then restart Sayeth |

#### Speed Control for Qwen3

Qwen3-TTS has no numeric speed parameter; speaking rate follows a natural-language instruction, which only the 1.7B model accepts. The slider maps to "Speak slowly." (-2 to -5), "Speak very slowly." (-6 and below), and the matching "quickly" instructions on the positive side; -1 to +1 leaves the delivery untouched. On the 0.6B model the slider has no effect.

---

## Language Support

Sayeth supports 24 languages:

English, Ukrainian, German, French, Spanish, Russian, Portuguese, Italian, Polish, Czech, Dutch, Swedish, Danish, Norwegian, Finnish, Hungarian, Romanian, Greek, Turkish, Arabic, Chinese, Japanese, Korean, Vietnamese

The language setting (in Game Settings) affects three systems:

### 1. Log File Encoding

Different game localizations use different text encodings:

With `auto` (the default, and what changing the language selects) each log line is read as UTF-8 if it is valid UTF-8, and otherwise in the Windows code page of the selected language:

| Language | Code page |
|----------|-----------|
| Ukrainian, Russian | Windows-1251 |
| Polish, Czech, Hungarian, Romanian | Windows-1250 |
| Greek / Turkish / Arabic / Vietnamese | Windows-1253 / 1254 / 1256 / 1258 |
| Japanese / Chinese / Korean | 932 / 936 / 949 |
| All others | Windows-1252 |

The encoding can be overridden manually.

Morrowind and Fallout text is always read in the code page of the selected language, so select the language the game itself is in. The same goes for Planescape: Torment, whose Ukrainian translation marks speech differently from the others. Shadowrun: Dragonfall stores Unicode text, so any language works, including fan translations.

### 2. Piper Model Filtering

When you click **Browse** to fetch available Piper models, the list is filtered by your selected language. For example, selecting "Ukranian" shows only `uk_*` models instead of scrolling through hundreds.

### 3. Combat Log Filtering

Combat patterns are language-specific. English patterns (`attacks`, `damages`, `Saving Throw`) are always active. Selecting Russian or Ukrainian adds localized patterns (`атакует`, `наносит урон`, `Спасбросок` / `атакує`, `завдає шкод`, `Рятівний кидок`).

---

## Voice Assignment

Sayeth routes dialog to different voices based on who is speaking:

| Voice Type | Used For |
|-----------|---------|
| **Male** | Male NPCs (default for unknown speakers) |
| **Female** | Female NPCs |
| **Narrator** | DM narration, descriptions, emotes, system messages |
| **Protagonist** | Player character choices |

### Character-to-Gender Mapping

For Neverwinter Nights, BG:EE, BG2:EE, IWD:EE, PST:EE and Fallout 1 and 2, Sayeth reads every character's gender from the installed game when you press **Start** (well under a second, in the background):

| Game | Read from |
|------|-----------|
| BG:EE, BG2:EE, IWD:EE, PST:EE | Creature files in the game archives, `override/` (mods) and expansions such as Siege of Dragonspear; names in every installed language |
| Neverwinter Nights | Creatures in the campaigns, bundled modules and your own `modules/*.mod`; names in every installed language, including fan translations |
| Fallout 1 and 2 | Character prototypes in `master.dat` and Fallout 2's `patch*.dat`, or loose ones in `data/proto/critters` |

The game is found through Steam, or from its process once it runs, so copies from other stores work after you start the game.

The Fallout games show no speaker names; Sayeth reads from the game's memory which character is being talked to, so every character has the right voice and no dictionary is needed. Talking computers are scenery without a gender and use the Male voice.

Morrowind works the same way: the open dialogue window points at the speaker, whose record says whether they are female. This includes characters added by mods. Creatures that talk have no gender and use the Male voice.

Shadowrun: Dragonfall also points at the speaker. People heard over a commlink have no body in the game, so their gender comes from the name of their portrait. Spirits and drones use the Male voice; terminals and other things without a portrait use the Narrator. To correct a character, add `dictionaries/voices-dragonfall.json` with the character's English name.

In the other games, the voice for a speaker is the first match of:

1. An exact name in the dictionary file (`dictionaries/voices-nwn1.json`, `voices-bgee.json`, `voices-bg2ee.json`; `voices-iwdee.json` and `voices-pstee.json` can be added)
2. BG:EE, BG2:EE, IWD:EE and PST:EE dialogues: the gender of the very character you are talking to, read from the game's memory
3. An exact name in the game files
4. A partial, whole-word name: "Lady Aribeth" matches "Aribeth", "Nasher" matches "Lord Nasher"
5. The Male voice

Where only the name is known, names shared by characters of both genders ("Guard") use the more common one. To correct a character, add it to the dictionary file, which always wins:

```json
{
  "Aribeth": "Female",
  "Лорд Нашер": "Male"
}
```

### Voice Profile Settings

Each voice type has its own profile with:

- **VoiceName** — the SAPI voice name or Piper model key
- **Rate** — speech speed (-10 to +10)
- **Volume** — speech volume (0 to 100)

In the current UI, rate and volume are shared across all voice profiles. Voice name is set independently per role.

---

## Text Pipeline

Every text event passes through a chain of processors before reaching the TTS engine:

### 1. HtmlStripper

Removes HTML/rich text tags that some games embed in dialog text. Uses compiled regex for performance.

- Input: `<b>Welcome</b> to <color=red>Neverwinter</color>`
- Output: `Welcome to Neverwinter`

### 2. PhoneticReplacer

Applies regex-based pronunciation corrections from JSON dictionary files. Uses `GeneratedRegex` for compiled, high-performance pattern matching.

- Input: `Aribeth de Tylmarande stands before you`
- Output: `Ah-ri-beth de Tylmarande stands before you`

### 3. WhitespaceNormalizer

Collapses multiple spaces, normalizes line breaks, and trims the result.

- Input: `"  Welcome   to   Neverwinter.  \n\n  "`
- Output: `Welcome to Neverwinter.`

Processors run in order. You can add custom processors by implementing the `ITextProcessor` interface.

---

## Phonetic Dictionaries

Phonetic dictionaries are JSON files mapping regex patterns to pronunciation-friendly replacements.

### `dictionaries/phonetic-nwn1.json`

28 Faerun-specific name pronunciations:

```json
{
  "\\bAribeth\\b": "Ah-ri-beth",
  "\\bNasher\\b": "Nash-er",
  "\\bTyr\\b": "Teer",
  "\\bMystra\\b": "Mis-trah",
  "\\bMaugrim\\b": "Maw-grim",
  "\\bFaerun\\b": "Fay-roon",
  "\\bFaerûn\\b": "Fay-roon",
  "\\bValsharess\\b": "Val-sha-ress",
  "\\bKlauth\\b": "Klowth"
}
```

Patterns use `\b` word boundaries so "Aribeth" is replaced but "Aribethian" is not.

### `dictionaries/phonetic-common.json`

Shared pronunciation fixes for terms common across multiple games. Currently empty — ready for your custom entries.

### Adding Custom Pronunciations

Edit the JSON files directly. Format: `"regex_pattern": "replacement_text"`. Changes take effect the next time you click Start.

---

## Combat Log Filtering

NWN1 logs combat mechanics alongside dialog. Sayeth filters these out so you only hear actual speech.

### Filtered Patterns (English)

- Attack rolls: `Eayle Smithdaughter attacks Aarin Gend : *hit* : (14 + 15 = 29)`
- Damage: `Eayle Smithdaughter damages Aarin Gend: 0 (0 Physical)`
- Initiative: `Initiative Roll : 9 : (10 - 1 = 9)`
- Saving throws, skill checks, spell casts, immunity/resistance messages
- Dice math: any line containing `: (digit + digit = digit)`
- System messages: `You cannot damage your target with your currently equipped weapon!`


### Other Filtered Content

- Lines starting with `[Server]` or `[Error]` (configurable via `IgnoredPrefixes`)
- System/UI messages (unless "Read system messages" is checked)
- Player choices (unless "Read player choices" is checked)

---

## Configuration

Settings are stored at `%AppData%/Sayeth/config.json`.

### Example Config

```json
{
  "language": "en",
  "ttsEngine": "SAPI",
  "defaultSpeakMode": "Interrupt",
  "skipKey": { "scanCode": 70, "modifiers": "None" },
  "voiceProfiles": {
    "Male": { "voiceName": "Microsoft David Desktop", "rate": 0, "volume": 100 },
    "Female": { "voiceName": "Microsoft Zira Desktop", "rate": 0, "volume": 100 },
    "Narrator": { "voiceName": "Microsoft David Desktop", "rate": 0, "volume": 100 }
  },
  "adapterSettings": {
    "piperModel": "en_US-lessac-medium"
  }
}
```

### Storage Locations

| Item | Location |
|------|----------|
| Config file | `%AppData%/Sayeth/config.json` |
| Piper executable | `%AppData%/Sayeth/piper/piper.exe` |
| Piper voice models | `%AppData%/Sayeth/models/{model-key}/` |
| Kokoro ONNX model | `%AppData%/Sayeth/kokoro/kokoro.onnx` (auto-downloaded; a copy next to the app from an earlier version is reused) |
| Kokoro voices | `{app-dir}/voices/` (bundled with NuGet) |
| Supertonic models + voices | `%AppData%/Sayeth/supertonic/` (auto-downloaded) |
| Qwen3 GGUF models | `%AppData%/Sayeth/qwen3/` (auto-downloaded) |
| Qwen3 native runtime (`qwen.dll`, `ggml*.dll`) | `{app-dir}/` |
| Phonetic dictionaries | `{app-dir}/dictionaries/` |

---

## Console Host

For headless/CLI usage, the console host provides the same functionality without a GUI:

```bash
dotnet run --project src/Sayeth.Host
```

The host uses the engine and game from your saved config; both can be overridden on the command line:

```bash
# Engine: --sapi, --piper, --kokoro, --supertonic, or --qwen3
dotnet run --project src/Sayeth.Host -- --piper

# Game: NWN1, BG:EE, BG2:EE, IWD:EE, PST:EE, Morrowind, Fallout1, Fallout2, or Dragonfall
dotnet run --project src/Sayeth.Host -- --supertonic --game Morrowind
```

### Console Controls

| Key | Action |
|-----|--------|
| `Q` | Quit |
| `S` | Stop current speech |

The console host prints each dialog event as it's detected:

```
Sayeth - NWN1 TTS Companion
TTS Engine: SAPI (3 voices)
Voices: Microsoft David Desktop, Microsoft Zira Desktop, Microsoft Mark
Male voice: Microsoft David Desktop
Female voice: Microsoft Zira Desktop
Loaded phonetic dictionary: dictionaries/phonetic-nwn1.json
Loaded voice map: 40 characters
Watching: C:\Users\...\Documents\Neverwinter Nights\logs\nwclientLog1.txt

Listening for NWN1 dialog... Press Q to quit, S to stop speech.

[Dialog] Welcome to Neverwinter, adventurer.
[Dialog] I am Aribeth de Tylmarande.
```

---

## Architecture Deep Dive

### Core Interfaces

#### ITtsEngine

```csharp
public interface ITtsEngine
{
    string Name { get; }
    bool IsAvailable { get; }
    string[] GetVoices();
    void Speak(string text, VoiceProfile profile);   // must start playback and return immediately
    void Stop();
    bool IsSpeaking { get; }
    Action<Exception>? OnError { get; set; }         // may fire on a background thread
    Action<string>? OnProgress { get; set; }         // e.g. first-use model download
}
```

Implemented by `SapiEngine`, `PiperEngine`, `KokoroEngine`, `SupertonicEngine`, and `Qwen3Engine`. Each engine handles its own audio output; Piper, Supertonic and Qwen3 share the `WaveOutPlaybackHost` from `Sayeth.TTS.Audio` (Qwen3 through its streaming `OpenStream` path). `Speak` is contractually non-blocking — `TtsManager` invokes it under its internal lock and polls `IsSpeaking` for completion. Failures are reported through `OnError`, never thrown from `Speak`.

#### IGameAdapter

```csharp
public interface IGameAdapter
{
    string GameName { get; }
    bool CanAttach();
    void Start(Action<ITextEvent> onText);
    void Stop();
}
```

Implemented by `Nwn1Adapter`. The adapter calls `onText` for each parsed dialog event. `CanAttach()` checks if the game process (`nwmain`) is running.

#### ITextEvent

```csharp
public interface ITextEvent
{
    string Text { get; }
    TextEventType Type { get; }         // Dialog, Narration, Bark, Journal, System, UI
    VoiceType? SuggestedVoice { get; }  // Male, Female, Narrator, Protagonist
    DateTime Timestamp { get; }
}
```

### TtsManager

The orchestrator sits between game events and the TTS engine. It supports two modes:

- **Interrupt** (default): New text immediately stops the current speech and starts the new one. Best for games where you click through dialog.
- **Queue**: Text is queued and played sequentially. Useful if you want to hear everything.

Voice routing: the manager looks up the voice profile for the event's `SuggestedVoice`. If no profile is set for that type, it falls back to `Narrator`, then to a default empty profile.

`SpeakingVoice` reports the role of the utterance being voiced (null when idle), including the synthesis gap before audio starts. The WPF app samples it to colour the status dot and to enable **Silence** only while something is being spoken.

`SkipLine` ends the current line with all its segments and goes on with the next one in the queue; `Stop` also clears the queue. In Interrupt mode the queue never holds another line, so the two do the same.

### NWN1 Adapter Pipeline

```
LogFileWatcher (FSW + polling timer)
  |
  | batch of raw log lines
  v
Nwn1TextParser
  |
  | 1. Strip [CHAT WINDOW TEXT] [timestamp] prefix
  | 2. Check ignored prefixes ([Server], [Error])
  | 3. Check combat regex (attacks, damages, rolls)
  | 4. Match player choice ("You chose: ...")
  | 5. Match DM narration ("[DM] ...")
  | 6. Match emote ("*action*")
  | 7. Match speaker dialog ("Speaker: text")
  | 8. Fall through to system message (if enabled)
  v
TextPipeline (HtmlStripper -> PhoneticReplacer -> WhitespaceNormalizer)
  |
  v
Callback -> TtsManager -> ITtsEngine -> Audio
```

Lines logged together become one event with a segment per line, so Interrupt mode reads all of them.

### Encoding Auto-Detection

`Nwn1LineDecoder` decides per line: valid UTF-8 is read as UTF-8, anything else in the code page of the selected language. A short line that fits both follows what earlier lines showed.

---

## Adding a New Game

To add support for a new game:

1. Create a new project: `dotnet new classlib -n Sayeth.Games.YourGame`
2. Reference `Sayeth.Core`
3. Implement `IGameAdapter`:

```csharp
public class YourGameAdapter : IGameAdapter, IDisposable
{
    public string GameName => "Your Game";

    public bool CanAttach()
    {
        // Check if the game is running (e.g., Process.GetProcessesByName)
        return true;
    }

    public void Start(Action<ITextEvent> onText)
    {
        // Start monitoring for dialog (log file, memory, hooks, etc.)
        // Call onText(new TextEvent { ... }) for each dialog line
    }

    public void Stop()
    {
        // Stop monitoring
    }

    public void Dispose() => Stop();
}
```

4. Add phonetic dictionary: `dictionaries/phonetic-yourgame.json`
5. Add voice map: `dictionaries/voices-yourgame.json`
6. Register the game in `GameAdapterFactory` (`src/Sayeth.Runtime`): add its key and display name to `Games` and a construction case to `Create`. Both the WPF app and the console host select adapters through this factory, so one registration covers both.

The adapter is responsible for producing `ITextEvent` objects. Everything downstream (text pipeline, TTS engine, voice routing) works automatically.

### Finding a game's dialogue

What the existing adapters taught us, in order of preference:

1. **Take the text from where the game shows it.** A log file or mod API is best (NWN1). Otherwise read the dialogue window, reply buffer or interface variable the game itself uses (Morrowind, Fallout, BG:EE, Dragonfall); a reverse-engineering or script-extender project for the game often documents it. Don't scan memory for text that looks like dialogue: earlier versions did, and found leftovers and binary junk, and couldn't tell a repeat from an old copy.
2. **Recognise a new line by an event, not by its text.** Characters repeat themselves. Use something the game changes per reply: a new window element (Morrowind), a reply counter (Fallout), a new log line (NWN1, BG:EE). Also find out what marks the start and end of a conversation.
3. **Identify the speaker by reference, not by name.** Follow the game's pointer or id to the character's record and read the gender there; this works in every language. If only a name is available, read the names from the game's files in every installed language (NWN1). Name dictionaries are for corrections.
4. **Decode text with the selected language.** Older games store text in a Windows code page: use `WindowsCodePage.For(language)`, never a fixed encoding. Avoid filters that depend on English words.
5. **Unity games: read the objects by name.** The .NET runtime keeps the names of all classes and fields in memory, so `MonoReader` in the Shadowrun adapter can follow them from outside the game, without a mod. A decompiler such as ILSpy shows which ones hold the dialogue. The offsets inside `mono.dll` differ per Unity version; the functions it exports, such as `mono_class_get_name`, reveal them. Games built with IL2CPP have no `Managed` folder and need another approach.
6. **Refuse what you don't recognise.** Check the game's build or the type tags of its objects, so that an unknown version gives silence rather than nonsense.
7. **Confirm in the running game**, including the same line twice, the same character twice, and a non-English version if there is one.

---

## Adding a New TTS Engine

1. Create a new project: `dotnet new classlib -n Sayeth.TTS.YourEngine`
2. Reference `Sayeth.Core`
3. Implement `ITtsEngine`:

```csharp
public class YourEngine : ITtsEngine, IDisposable
{
    public string Name => "YourEngine";
    public bool IsAvailable => true; // Check if the engine is usable
    public bool IsSpeaking => /* check playback state */;

    public string[] GetVoices()
    {
        // Return available voice names
    }

    public void Speak(string text, VoiceProfile profile)
    {
        // Play the text using profile.VoiceName, profile.Rate, profile.Volume
    }

    public void Stop()
    {
        // Cancel current playback
    }

    public void Dispose() => Stop();
}
```

The `Speak` method must be non-blocking (start playback and return) — `TtsManager` relies on it. Report failures via `OnError` instead of throwing. The `IsSpeaking` property should reflect whether synthesis or playback is in progress; if you synthesize on a background task before playing, use `WaveOutPlaybackHost` from `Sayeth.TTS.Audio`, which handles playback, interruption, and the synthesis-gap `IsSpeaking` logic for you.

Finally, register the engine in `TtsEngineFactory` (`src/Sayeth.Runtime`): add its name to `EngineNames`, a construction case to `CreateAsync`, and its voice-naming heuristics to `GetVoices`/`PickDefaultVoices`.

---

## Testing

The project has 575 tests across eight test projects:

```bash
dotnet test
```

### Sayeth.Core.Tests (207 tests)

- **TextPipelineTests** — HTML stripping, whitespace normalization, phonetic replacement, pipeline chaining, FromJsonFile, edge cases
- **TtsManagerTests** — voice profile routing, fallback logic, interrupt/queue modes, SpeakSequence, skipping a line, speaking-role tracking, concurrent access, disposal
- **WaveOutPlaybackHostTests** — utterance-token lifecycle, Stop-vs-Play race guard
- **SpeakerVoicesTests** — voice lookup order, partial names, background loading, Steam library parsing
- **RateScaleTests** — slider→length-scale/speed-multiplier mapping
- **ConfigTests** — JSON round-trip, default values, legacy config migration, corrupt JSON recovery
- **PiperEngineTests** — error callback, piper exit code and stderr reporting, stop safety, process management
- **ResumableDownloadTests** — interrupted downloads, with and without server range support
- **SupertonicEngineTests** — voice listing, error callback, stop safety, language mapping, text preprocessing, sentence chunking
- **Qwen3EngineTests** — voice listing, error callback, stop safety, model download and resume state, speaker/language mapping, speed instructions, frame budget, GPU-failure explanations, slow-PC detection
- **Qwen3NativeLayoutTests** — P/Invoke struct sizes and field offsets pinned to the C compiler's layout of `qwen.h`
- **StreamingWaveProviderTests** — silence padding while streaming, chunk ordering, end of playback on completion

### Sayeth.Games.NWN1.Tests (110 tests)

- **Nwn1TextParserTests** — speaker dialog, player choices, DM narration, emotes, combat filtering (EN/UK/RU), voice map, mixed dialog/narration segments
- **LogFileWatcherTests** — new line detection, file truncation, partial-line handling, batching, encoding handling
- **AuroraCharactersTests** — genders from blueprints, areas, player modules and fan translations; damaged files
- **Nwn1LineDecoderTests** — UTF-8 / code page detection per line and language
- **Nwn1AdapterTests** — pipeline processing of segments, encoding detection, voice map loading, config defaults
- **Nwn1ChatLogTests** — finding and turning on the chat log setting however it is written, leaving the rest of the file as it was

### Sayeth.Games.BGEE.Tests (74 tests)

- **InfinityDialogReaderTests** — conversations with repeats against a miniature of the game's memory, moved variables, the speaker's gender
- **InfinityLineTests** — dialogue, replies, remarks, journal and messages told apart in any language
- **TormentDialogReaderTests** — Planescape's conversation with repeats, without the replies on offer
- **TormentTextTests** — speech and description told apart, in every language's style and for characters who speak without quotes
- **InfinityLogTrackerTests** — repeated lines, a full log, a cleared log
- **InfinityEngineTests** — finding the game's variables in an unknown build
- **BgeeAdapterOrchestrationTests** — voice routing, journal/player-choice toggles, remarks the game has recorded, segment batching
- **InfinityCharactersTests** — genders and recorded texts from archives, override files and expansion zips, in every language
- **BgeeConfigTests** — defaults, configurable GameName

### Sayeth.Games.Morrowind.Tests (30 tests)

- **MorrowindDialogTrackerTests** — repeated topics, reopened dialogues, failed reads
- **MorrowindDialogTextTests** — link markup, known and unknown placeholders
- **MorrowindAdapterOrchestrationTests** — event emission, speaker voice, batching, pipeline processing
- **MorrowindDialogReaderTests** — replies, gender and placeholders from simulated game memory
- **MorrowindConfigTests** — default values

### Sayeth.Games.Fallout.Tests (36 tests)

- **FalloutDialogTrackerTests** — repeated replies, repeated greetings in a new conversation, "Tell me about" answers, lines on screen or left over at attach, rejection of empty/garbage text, trimming
- **FalloutAdapterOrchestrationTests** — event emission with configured voice, pipeline processing, empty-text suppression
- **FalloutConfigTests** — default process names, supported builds, voice
- **FalloutBuildCheckTests** — PE timestamp parsing, refusal of unsupported builds, reading the reply (Cyrillic) and its speaker
- **FalloutCharactersTests** — archives of both games, decompression, genders, patches and loose-file overrides

### Sayeth.Games.Shadowrun.Tests (64 tests)

- **ConversationReaderTests** — new and repeated lines, text the game is still replacing, speakers by id, tag and portrait, picked answers
- **StoryTextReaderTests** — loading screens, titles shown again, the ending
- **FloatingTextReaderTests** — speech bubbles that are reused, delayed or take turns; remarks during a conversation
- **ShadowrunTextTests** — speech and description told apart, faulty marks, requirements of answers, telepathy, message board posts
- **MonoReaderTests** — classes and fields by name in a simulated .NET runtime, classes first used later, unknown builds
- **ShadowrunAdapterTests** — voice routing, event types, player-choice toggle, voice corrections

### Sayeth.Runtime.Tests (23 tests)

- **TtsEngineFactoryTests** — default-voice heuristics per engine, Piper-not-installed failure
- **GameAdapterFactoryTests** — adapter selection by key, Enhanced Edition naming, display names
- **PiperCatalogTests** — installed-marker handling, models required by the voice roles
- **KokoroModelManagerTests** — model lookup, legacy locations

### Sayeth.App.Tests (31 tests)

- **MainViewModelTests** — one engine load at a time, cancelling a load, Piper models per role, keeping voice choices when the list refreshes, error status, when Silence is available, using and choosing the skip key, offering to turn on the chat log of Neverwinter Nights
- **KeyboardListenerTests** — raw input to keys: prefixes, Pause, modifiers, the same key in another language, key names

---

## Tech Stack

| Technology | Purpose |
|-----------|---------|
| .NET 10 (C#) | Runtime and language |
| WPF | Settings UI (MVVM pattern) |
| Fixel (MacPaw) | Embedded UI typeface, shared with the website |
| Segoe Fluent Icons | UI icons (Segoe MDL2 Assets on Windows 10) |
| System.Speech | Windows SAPI TTS |
| PiperSharp | Piper neural TTS wrapper |
| KokoroSharp | Kokoro neural TTS wrapper (ONNX-based) |
| Microsoft.ML.OnnxRuntime | Supertonic inference (CPU) |
| qwentts.cpp + GGML | Qwen3-TTS inference (Vulkan / CUDA / CPU), called via P/Invoke |
| NAudio | Audio playback for Piper, Supertonic and Qwen3 (shared `WaveOutPlaybackHost`) |
| System.Text.Json | Configuration serialization |
| GeneratedRegex | Compiled regex for text processing (zero-allocation) |
| xUnit | Test framework |

---

## Known Limitations

- **Windows only** — SAPI requires Windows. Piper core is cross-platform, but the app targets `net10.0-windows`.
- **Experimental games** — Neverwinter Nights: Enhanced Edition is fully supported. The other games are read from their process memory (no mod required). BG:EE, BG2:EE, IWD:EE and PST:EE need a 64-bit version of the game; 2.7.3 (Planescape: the October 2026 update) is the one that was checked. Planescape's remarks outside conversations are not read. Remarks outside dialogues that the game has a recording of are left to the game; recorded lines inside dialogues are still read. Shadowrun: Dragonfall was checked in its Steam version; Shadowrun Returns and Hong Kong are not supported.
- **SAPI skips foreign text silently** — if you play in Ukranian but only have English SAPI voices, the engine silently skips Cyrillic text. Install Ukranian voice packs from Windows Settings, or use Piper with a Ukranian model.
- **Piper latency** — neural inference takes ~200-500ms per utterance depending on text length and model quality. SAPI is near-instant.
- **Qwen3 GPU support** — the GPU path uses Vulkan, which needs a GPU whose driver supports Vulkan (most NVIDIA, AMD and Intel GPUs); without one Qwen3 runs on the CPU. Only an NVIDIA GPU has been tested so far. A CUDA backend can be added (`build-release.ps1 -QwenCuda`) but only loads where NVIDIA's cuBLAS libraries (~500MB) are installed, and was not faster than Vulkan.
- **Skip key in the app only** — the console host has no global key; `S` works while its window is in front.

---

## Contributing

Bug reports, dictionary corrections, new games and new engines are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md).

---

## License

Sayeth is free and open source under the [GNU General Public License, version 3](LICENSE.txt). You may use, change and share it; if you distribute a changed version, you must offer its source code under the same license.

[NOTICE.txt](NOTICE.txt) adds a permission for game mods, which would otherwise conflict with the GPL when the game is closed source, and reserves the Sayeth name and logo: a modified version that you distribute needs its own.

Third-party components keep their own licenses, collected in the `LICENSES/` directory. Builds copy `LICENSE.txt`, `NOTICE.txt` and `LICENSES/` next to the executable; keep them in anything you distribute.

**Shipped with Sayeth**

| Component | License |
|-----------|---------|
| eSpeak NG 1.52.0 (separate program used by Kokoro) | GPL 3.0 or later, [source](LICENSES/eSpeakNG-SOURCE.txt) |
| KokoroSharp | MIT |
| Kokoro voices | Apache 2.0 |
| PiperSharp | MIT |
| Supertonic (code) | MIT |
| qwentts.cpp | MIT |
| ggml | MIT |
| ONNX Runtime | MIT |
| NAudio | MIT |
| NumSharp | Apache 2.0 |
| Newtonsoft.Json | MIT |
| SharpCompress | MIT |
| OpenTK | MIT |
| .NET, WPF, System.Speech, System.Numerics.Tensors | MIT |
| Fixel font | SIL Open Font License 1.1 |

**Downloaded on request**

| Component | License |
|-----------|---------|
| Kokoro TTS model | Apache 2.0 |
| Piper TTS | MIT (its package includes eSpeak NG, GPL 3.0 or later) |
| Piper voices | Varies per voice; see its model card |
| Supertonic 3 model weights | BigScience OpenRAIL-M (has use restrictions) |
| Qwen3-TTS model weights | Apache 2.0 |

When adding or updating a dependency, update its file in `LICENSES/` and these tables.
