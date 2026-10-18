# HearMe

A local-first, game-agnostic Text-to-Speech engine for video games. Everything runs on your machine — no cloud APIs, no subscriptions, no internet required at runtime.

HearMe reads in-game dialog in real time and speaks it aloud using Windows built-in voices (SAPI), neural voices (Piper), or premium-quality neural voices (Kokoro, Supertonic). It supports multiple languages, automatic voice gender assignment, combat log filtering, and phonetic pronunciation dictionaries for fantasy names.

Currently supports **Neverwinter Nights: Enhanced Edition**, with experimental support for **Baldur's Gate: Enhanced Edition** and **Baldur's Gate II: Enhanced Edition** (dialog read directly from game memory — same Infinity Engine, one shared adapter), **The Elder Scrolls III: Morrowind** (dialog read from game memory via its `@topic#` hyperlink markup), and **Fallout 1** (dialog read from a fixed engine buffer in game memory), and a plugin architecture designed for adding more games.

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
- [License](#license)

---

## Features

- **Four TTS engines:**
  - **Windows SAPI** — uses system-installed voices, zero setup, works out of the box
  - **Piper Neural TTS** — natural-sounding neural voices, downloadable from HuggingFace, 30+ languages
  - **Kokoro Neural TTS** — premium quality (#1 on HuggingFace TTS Arena), 54 built-in voices, 9 languages, auto-downloads on first use
  - **Supertonic Neural TTS** — fast on-device neural TTS (Supertonic 3, 99M), 10 built-in voices, 31 languages including Ukrainian, auto-downloads on first use
- **Real-time dialog reading** — monitors the game's log file and speaks new dialog lines as they appear
- **Voice gender assignment** — separate voices for male NPCs, female NPCs, narrator, and the player character, with a character-to-gender mapping dictionary
- **Combat log filtering** — automatically skips attack rolls, damage numbers, saving throws, skill checks, and other mechanical messages (English, Ukrainian)
- **Multi-language support** — 24 languages with automatic encoding detection (UTF-8, Windows-1251 for Cyrillic)
- **Text processing pipeline** — strips HTML tags, normalizes whitespace, and applies phonetic pronunciation corrections for fantasy names
- **Piper model browser** — browse, filter by language, and download neural TTS models directly from the app
- **Speed and volume control** — adjustable speech speed (-10 to +10) and volume (0-100), works for both SAPI and Piper
- **Interrupt mode** — new dialog immediately interrupts the current speech, so you never wait for stale lines to finish
- **WPF app** — dark theme shared with the HearMe website; a live cast indicator lights the bar of the voice role currently speaking; the Dialog Log shows each line with the role it was routed to, and any line can be replayed (double-click, Enter, or its play button); tabbed settings for engine, voices, game, language, encoding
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
HearMe.sln
|
|-- src/
|   |-- HearMe.Core/              Core library (net8.0)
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
|   |   |   |-- LogFileWatcher.cs    FileSystemWatcher + 500ms polling timer
|   |   |-- Config/
|   |       |-- HearMeConfig.cs   Root config model
|   |       |-- ConfigManager.cs     JSON load/save
|   |
|   |-- HearMe.TTS.Audio/         Shared playback host (net8.0)
|   |   |-- WaveOutPlaybackHost.cs   NAudio playback + utterance cancellation,
|   |                                used by Piper and Supertonic
|   |
|   |-- HearMe.TTS.Sapi/          Windows SAPI provider (net8.0-windows)
|   |   |-- SapiEngine.cs            System.Speech.Synthesis wrapper with SSML
|   |
|   |-- HearMe.TTS.Piper/         Piper neural TTS provider (net8.0)
|   |   |-- PiperEngine.cs           piper.exe inference + WaveOutPlaybackHost
|   |   |-- PiperModelManager.cs     Download/install Piper + voice models
|   |
|   |-- HearMe.TTS.Kokoro/        Kokoro neural TTS provider (net8.0)
|   |   |-- KokoroEngine.cs          KokoroSharp wrapper with built-in playback
|   |
|   |-- HearMe.TTS.Supertonic/    Supertonic 3 neural TTS provider (net8.0)
|   |   |-- SupertonicEngine.cs      ITtsEngine with NAudio playback
|   |   |-- SupertonicSynthesizer.cs ONNX inference pipeline (4 models)
|   |   |-- SupertonicModelManager.cs Auto-download assets from HuggingFace
|   |   |-- SupertonicTextProcessor.cs Text preprocessing + sentence chunking
|   |   |-- SupertonicLanguages.cs   Language code mapping (31 languages)
|   |
|   |-- HearMe.Games.NWN1/        NWN1 EE adapter (net8.0)
|   |   |-- Nwn1Adapter.cs           IGameAdapter implementation
|   |   |-- Nwn1TextParser.cs        Log line parser with combat filtering
|   |   |-- Nwn1Config.cs            NWN-specific settings
|   |
|   |-- HearMe.Games.BGEE/        Infinity Engine EE adapter — BG:EE + BG2:EE (net8.0, experimental)
|   |   |-- BgeeAdapter.cs           IGameAdapter implementation (GameName from config)
|   |   |-- GameMemoryWatcher.cs     Reads dialog directly from game memory
|   |   |-- BgeeTextParser.cs        Combat/mechanical line filter
|   |   |-- BgeeConfig.cs            Per-game settings (name, player name, read toggles)
|   |
|   |-- HearMe.Games.Morrowind/   Morrowind adapter (net8.0, experimental)
|   |   |-- MorrowindAdapter.cs      IGameAdapter implementation
|   |   |-- MorrowindMemoryWatcher.cs Reads dialog from game memory (@topic# signature)
|   |   |-- MorrowindTextParser.cs   Dialogue detection + markup normalization
|   |   |-- MorrowindConfig.cs       Per-game settings (name, dialogue voice)
|   |
|   |-- HearMe.Games.Fallout1/    Fallout 1 adapter (net8.0, experimental)
|   |   |-- Fallout1Adapter.cs       IGameAdapter implementation
|   |   |-- FalloutMemoryReader.cs   Reads the fixed reply buffer (base + RVA)
|   |   |-- FalloutDialogWatcher.cs  Poll loop + baseline priming
|   |   |-- FalloutDialogTracker.cs  Change-detection (pure, testable)
|   |   |-- Fallout1Config.cs        Per-game settings (process names, buffer RVA, voice)
|   |
|   |-- HearMe.Runtime/           Composition layer (net8.0-windows)
|   |   |-- TtsEngineFactory.cs      Engine construction by name + voice heuristics
|   |   |-- GameAdapterFactory.cs    Adapter construction by game key (pipeline, voice map)
|   |   |-- PiperCatalog.cs          Piper model browsing/downloading
|   |
|   |-- HearMe.Host/              Console app (net8.0-windows)
|   |   |-- Program.cs               CLI entry point (built on HearMe.Runtime)
|   |
|   |-- HearMe.App/               WPF settings UI (net8.0-windows)
|       |-- MainWindow.xaml           Header, now-speaking panel, tabs: TTS Engine, Game Settings, Dialog Log
|       |-- Themes/
|       |   |-- Tokens.xaml           Colours, brushes, fonts, logo (mirrors the website design system)
|       |   |-- Controls.xaml         Implicit/keyed styles and templates for every control used
|       |-- Assets/                   App icon + embedded Fixel fonts
|       |-- Converters/
|       |   |-- EqualityConverter.cs  Multi-binding equality for role-bar triggers
|       |-- ViewModels/
|           |-- MainViewModel.cs      MVVM ViewModel (built on HearMe.Runtime)
|           |-- DialogLogEntry.cs     One logged line: time, text, voice role, event type
|           |-- BaseViewModel.cs      INotifyPropertyChanged base
|           |-- RelayCommand.cs       RelayCommand + AsyncRelayCommand (+ typed variant)
|
|-- tests/
|   |-- HearMe.Core.Tests/        TextPipeline, TtsManager, Config, PlaybackHost, engines
|   |-- HearMe.Games.NWN1.Tests/  TextParser, LogFileWatcher, Adapter
|   |-- HearMe.Games.BGEE.Tests/  TextParser, LineTracker, Config, adapter orchestration
|   |-- HearMe.Games.Morrowind.Tests/  Dialogue signature, normalization, orchestration
|   |-- HearMe.Games.Fallout1.Tests/  Dialogue tracker change-detection, orchestration, config
|   |-- HearMe.Runtime.Tests/     Engine/adapter factories, Piper catalog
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
- **.NET:** .NET 8 Runtime (or SDK for building from source)

### Per-Engine Requirements

| Engine | Setup | Download Size | Languages | Quality |
|--------|-------|--------------|-----------|---------|
| **SAPI** | None (uses Windows voices) | 0 | Depends on installed voice packs | Basic (robotic) |
| **Piper** | Click "Install Piper" + download a model | ~20MB + 20-80MB per model | 30+ languages | Good (neural) |
| **Kokoro** | None (auto-downloads on first use) | ~320MB model (one-time) | 9 languages (EN, JP, ZH, ES, FR, IT, PT, HI) | Excellent (neural, #1 on HuggingFace) |
| **Supertonic** | None (auto-downloads on first use) | ~400MB model (one-time) | 31 languages (incl. UK, RU, PL, CS) | Excellent (neural, 44.1kHz) |

**SAPI:** Install additional language packs from Windows Settings > Time & Language > Speech.

**Piper:** Requires the Piper executable and at least one voice model. Both are downloaded through the app UI. Models stored at `%AppData%/HearMe/models/`. Piper runs as a separate process (`piper.exe`) — CPU only.

**Kokoro:** The 320MB ONNX model downloads automatically on first use. Includes 54 built-in voices (no separate model downloads). Uses [KokoroSharp](https://github.com/Lyrcaxis/KokoroSharp) for inference. Runs on CPU.

**Supertonic:** The ~400MB ONNX assets (4 models + 10 voice styles) download automatically from HuggingFace on first use. Inference is ported from the official [Supertonic C# example](https://github.com/supertone-inc/supertonic) and runs on CPU via ONNX Runtime. Models stored at `%AppData%/HearMe/supertonic/`.

---

## Building from Source

```bash
git clone <repo-url>
cd HearMe
dotnet build
```

To run the WPF app:

```bash
dotnet run --project src/HearMe.App
```

To run the console host:

```bash
dotnet run --project src/HearMe.Host
```

To run tests:

```bash
dotnet test
```

To publish as a single-file executable:

```bash
dotnet publish src/HearMe.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

---

## Quick Start

1. Build and launch the WPF app (`dotnet run --project src/HearMe.App`)
2. Go to the **Game Settings** tab
3. Select your **Language** (this auto-configures encoding and filters combat log patterns)
4. Verify the **Log Folder** points to your NWN1 logs directory
5. Go to the **TTS Engine** tab
6. Choose **SAPI** (instant, uses system voices), **Piper** (good quality, 30+ languages), **Kokoro** (best quality, auto-downloads), or **Supertonic** (fast neural, 31 languages incl. Ukrainian, auto-downloads)
7. Select voices for Male, Female, and Narrator roles
8. Adjust Speed and Volume sliders
9. Click the **▶** button next to a voice to verify it works
10. Click **Start** — HearMe will begin reading dialog from NWN1 in real time
11. Click **Save Config** to persist your settings

---

## Setting Up NWN1 EE

Neverwinter Nights: Enhanced Edition must be configured to write chat/dialog to a log file.

### Step 1: Enable Chat Logging

Edit your NWN1 settings file:

- **Location:** `Documents/Neverwinter Nights/settings.tml`
- **Add or modify:** `game.log.chat.all = true`

This tells NWN1 EE to write all dialog, chat, and system messages to `nwclientLog1.txt`.

### Step 2: Log File Location

By default, HearMe looks for logs in:

```
Documents/Neverwinter Nights/logs/nwclientLog1.txt
```

If your installation is in a non-standard location, use the **Browse** button in Game Settings to point to the correct logs directory.

### Step 3: How Log Monitoring Works

HearMe uses a dual monitoring strategy:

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

Models are stored in `%AppData%/HearMe/models/`. Installed models appear with a checkmark in the browser.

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

---

## Language Support

HearMe supports 24 languages:

English, Ukrainian, German, French, Spanish, Russian, Portuguese, Italian, Polish, Czech, Dutch, Swedish, Danish, Norwegian, Finnish, Hungarian, Romanian, Greek, Turkish, Arabic, Chinese, Japanese, Korean, Vietnamese

The language setting (in Game Settings) affects three systems:

### 1. Log File Encoding

Different game localizations use different text encodings:

| Language | Default Encoding |
|----------|-----------------|
| Ukrainian, other Cyrillic | Windows-1251 |
| All others | UTF-8 |

The encoding can be overridden manually. The `auto` option reads the first 4KB of the log file and checks if it's valid UTF-8; if not, it falls back to Windows-1251.

### 2. Piper Model Filtering

When you click **Browse** to fetch available Piper models, the list is filtered by your selected language. For example, selecting "Ukranian" shows only `uk_*` models instead of scrolling through hundreds.

### 3. Combat Log Filtering

Combat patterns are language-specific. English patterns (`attacks`, `damages`, `Saving Throw`) are always active. Selecting Russian or Ukrainian adds localized patterns (`атакует`, `наносит урон`, `Спасбросок` / `атакує`, `завдає шкод`, `Рятівний кидок`).

---

## Voice Assignment

HearMe routes dialog to different voices based on who is speaking:

| Voice Type | Used For |
|-----------|---------|
| **Male** | Male NPCs (default for unknown speakers) |
| **Female** | Female NPCs |
| **Narrator** | DM narration, emotes, system messages |
| **Protagonist** | Player character choices |

### Character-to-Gender Mapping

The file `dictionaries/voices-nwn1.json` maps known NPC names to their gender:

```json
{
  "Aribeth": "Female",
  "Lady Aribeth": "Female",
  "Арибет": "Female",
  "Nasher": "Male",
  "Лорд Нашер": "Male",
  "Sharwyn": "Female",
  "Шарвин": "Female"
}
```

The dictionary includes all languages character names (40 entries total). Unknown speakers default to the Male voice. You can add your own character entries to this file.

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

Applies regex-based pronunciation corrections from JSON dictionary files. Uses `GeneratedRegex` (.NET 8) for compiled, high-performance pattern matching.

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

NWN1 logs combat mechanics alongside dialog. HearMe filters these out so you only hear actual speech.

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

Settings are stored at `%AppData%/HearMe/config.json`.

### Example Config

```json
{
  "language": "en",
  "ttsEngine": "SAPI",
  "defaultSpeakMode": "Interrupt",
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
| Config file | `%AppData%/HearMe/config.json` |
| Piper executable | `%AppData%/HearMe/piper/piper.exe` |
| Piper voice models | `%AppData%/HearMe/models/{model-key}/` |
| Kokoro ONNX model | `{app-dir}/kokoro.onnx` (auto-downloaded) |
| Kokoro voices | `{app-dir}/voices/` (bundled with NuGet) |
| Supertonic models + voices | `%AppData%/HearMe/supertonic/` (auto-downloaded) |
| Phonetic dictionaries | `{app-dir}/dictionaries/` |

---

## Console Host

For headless/CLI usage, the console host provides the same functionality without a GUI:

```bash
dotnet run --project src/HearMe.Host
```

The host uses the engine and game from your saved config; both can be overridden on the command line:

```bash
# Engine: --sapi, --piper, --kokoro, or --supertonic
dotnet run --project src/HearMe.Host -- --piper

# Game: NWN1, BG:EE, BG2:EE, Morrowind, or Fallout1
dotnet run --project src/HearMe.Host -- --supertonic --game Morrowind
```

### Console Controls

| Key | Action |
|-----|--------|
| `Q` | Quit |
| `S` | Stop current speech |

The console host prints each dialog event as it's detected:

```
HearMe - NWN1 TTS Companion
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

Implemented by `SapiEngine`, `PiperEngine`, `KokoroEngine`, and `SupertonicEngine`. Each engine handles its own audio output; Piper and Supertonic share the `WaveOutPlaybackHost` from `HearMe.TTS.Audio`. `Speak` is contractually non-blocking — `TtsManager` invokes it under its internal lock and polls `IsSpeaking` for completion. Failures are reported through `OnError`, never thrown from `Speak`.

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

`SpeakingVoice` reports the role of the utterance being voiced (null when idle), including the synthesis gap before audio starts. The WPF app samples it to light up that role's bar in the cast indicator.

### NWN1 Adapter Pipeline

```
LogFileWatcher (FSW + polling timer)
  |
  | raw log line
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

### Encoding Auto-Detection

The adapter reads the first 4KB of the log file and attempts to decode it as UTF-8. If decoding fails (invalid byte sequences), it falls back to Windows-1251. This allows English games (UTF-8) and Cyrillic games (Windows-1251) to work without manual configuration.

---

## Adding a New Game

To add support for a new game:

1. Create a new project: `dotnet new classlib -n HearMe.Games.YourGame`
2. Reference `HearMe.Core`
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
6. Register the game in `GameAdapterFactory` (`src/HearMe.Runtime`): add its key to `GameKeys` and a construction case to `Create`. Both the WPF app and the console host select adapters through this factory, so one registration covers both.

The adapter is responsible for producing `ITextEvent` objects. Everything downstream (text pipeline, TTS engine, voice routing) works automatically. If your game exposes text only in process memory (no log file), derive your watcher from `ProcessMemoryWatcher` in Core — it provides the poll loop, process-handle lifecycle, and candidate-region scanning; you supply the byte-signature extraction (see the BG:EE and Morrowind watchers).

---

## Adding a New TTS Engine

1. Create a new project: `dotnet new classlib -n HearMe.TTS.YourEngine`
2. Reference `HearMe.Core`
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

The `Speak` method must be non-blocking (start playback and return) — `TtsManager` relies on it. Report failures via `OnError` instead of throwing. The `IsSpeaking` property should reflect whether synthesis or playback is in progress; if you synthesize on a background task before playing, use `WaveOutPlaybackHost` from `HearMe.TTS.Audio`, which handles playback, interruption, and the synthesis-gap `IsSpeaking` logic for you.

Finally, register the engine in `TtsEngineFactory` (`src/HearMe.Runtime`): add its name to `EngineNames`, a construction case to `CreateAsync`, and its voice-naming heuristics to `GetVoices`/`PickDefaultVoices`.

---

## Testing

The project has 316 tests across six test projects:

```bash
dotnet test
```

### HearMe.Core.Tests (131 tests)

- **TextPipelineTests** — HTML stripping, whitespace normalization, phonetic replacement, pipeline chaining, FromJsonFile, edge cases
- **TtsManagerTests** — voice profile routing, fallback logic, interrupt/queue modes, SpeakSequence, speaking-role tracking, concurrent access, disposal
- **WaveOutPlaybackHostTests** — utterance-token lifecycle, Stop-vs-Play race guard
- **RateScaleTests** — slider→length-scale/speed-multiplier mapping
- **ConfigTests** — JSON round-trip, default values, legacy config migration, corrupt JSON recovery
- **PiperEngineTests** — error callback, stop safety, process management
- **SupertonicEngineTests** — voice listing, error callback, stop safety, language mapping, text preprocessing, sentence chunking

### HearMe.Games.NWN1.Tests (91 tests)

- **Nwn1TextParserTests** — speaker dialog, player choices, DM narration, emotes, combat filtering (EN/UK/RU), voice map, mixed dialog/narration segments
- **LogFileWatcherTests** — new line detection, file truncation, partial-line handling, encoding handling
- **Nwn1AdapterTests** — pipeline processing of segments, encoding detection, voice map loading, config defaults

### HearMe.Games.BGEE.Tests (40 tests)

- **BgeeAdapterParseTests** — color-coded dialog parsing, semantic text colors, mechanical-line filtering, configurable GameName (BG:EE / BG2:EE)
- **BgeeAdapterOrchestrationTests** — color→type→voice routing, journal/player-choice toggles, baseline suppression, segment batching
- **BgeeLineTrackerTests** — cross-copy de-duplication, history alignment, echo suppression
- **BgeeConfigTests** — defaults, configurable GameName

### HearMe.Games.Morrowind.Tests (18 tests)

- **MorrowindTextParserTests** — `@topic#` markup stripping, near-duplicate copies normalizing to one de-dup key, rejection of plain ESM text / journal HTML / binary noise, suffix/prefix fragment detection
- **MorrowindAdapterOrchestrationTests** — event emission, baseline suppression, batching, pipeline processing
- **MorrowindConfigTests** — default values

### HearMe.Games.Fallout1.Tests (19 tests)

- **FalloutDialogTrackerTests** — change-detection (new/changed/duplicate lines), baseline priming and suppression, rejection of empty/garbage reads, no-repeat across a transient garbage read, trimming
- **Fallout1AdapterOrchestrationTests** — event emission with configured voice, pipeline processing, empty-text suppression
- **Fallout1ConfigTests** — default process names, reply-buffer RVA, voice

### HearMe.Runtime.Tests (17 tests)

- **TtsEngineFactoryTests** — default-voice heuristics per engine, Piper-not-installed failure
- **GameAdapterFactoryTests** — adapter selection by key, BG:EE/BG2:EE naming
- **PiperCatalogTests** — installed-marker handling

---

## Tech Stack

| Technology | Purpose |
|-----------|---------|
| .NET 8 (C#) | Runtime and language |
| WPF | Settings UI (MVVM pattern) |
| Fixel (MacPaw) | Embedded UI typeface, shared with the website |
| Segoe Fluent Icons | UI icons (Segoe MDL2 Assets on Windows 10) |
| System.Speech | Windows SAPI TTS |
| PiperSharp | Piper neural TTS wrapper |
| KokoroSharp | Kokoro neural TTS wrapper (ONNX-based) |
| Microsoft.ML.OnnxRuntime | Supertonic inference (CPU) |
| NAudio | Audio playback for Piper and Supertonic (shared `WaveOutPlaybackHost`) |
| System.Text.Json | Configuration serialization |
| GeneratedRegex | Compiled regex for text processing (zero-allocation) |
| xUnit | Test framework |

---

## Known Limitations

- **Windows only** — SAPI requires Windows. Piper core is cross-platform, but the app targets `net8.0-windows`.
- **NWN1 + experimental BG:EE / BG2:EE** — Neverwinter Nights: Enhanced Edition is fully supported. Baldur's Gate: Enhanced Edition and Baldur's Gate II: Enhanced Edition support is experimental: dialog is read directly from the game's process memory (no mod required). Both share the same Infinity Engine, message-window memory format, and `Baldur.exe` process, so a single adapter serves both — selected via the **Game** dropdown. Voice-gender routing and combat-line filtering are tuned for English; in other localizations (e.g. Russian) speaker names won't match the voice map and all NPCs fall back to the Male voice. The architecture supports adding more games via new adapter projects.
- **SAPI skips foreign text silently** — if you play in Ukranian but only have English SAPI voices, the engine silently skips Cyrillic text. Install Ukranian voice packs from Windows Settings, or use Piper with a Ukranian model.
- **Piper latency** — neural inference takes ~200-500ms per utterance depending on text length and model quality. SAPI is near-instant.
- **No hotkey support yet** — global hotkeys for stop/pause are planned but not implemented.

---

## License

HearMe is open source. Third-party licenses are in the `LICENSES/` directory:

| Component | License |
|-----------|---------|
| Kokoro TTS model | Apache 2.0 |
| KokoroSharp | MIT |
| Piper TTS | MIT |
| PiperSharp | MIT |
| Supertonic (code) | MIT |
| Supertonic 3 model weights | BigScience OpenRAIL-M |
| Fixel font | SIL Open Font License 1.1 |
