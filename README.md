# GameVoice

A local-first, game-agnostic Text-to-Speech engine for games. No cloud APIs, no subscriptions — everything runs on your machine.

## Features

- **Multiple TTS engines** — Windows SAPI (built-in voices) and Piper (neural TTS with natural-sounding voices)
- **Game adapter system** — plugin architecture for adding new games
- **NWN1 EE support** — reads dialog from Neverwinter Nights: Enhanced Edition log files in real-time
- **Voice assignment** — separate voices for male, female, narrator, and protagonist
- **Combat filtering** — automatically skips attack rolls, damage, and other mechanical log lines
- **Multi-language** — supports English, Ukrainian, Russian, German, French, Spanish, and 18 more languages
- **Encoding auto-detection** — handles UTF-8 and Windows-1251 (Cyrillic) automatically
- **Text pipeline** — HTML stripping, phonetic replacement (Faerun names), whitespace normalization
- **Piper model browser** — browse and download neural TTS models from HuggingFace, filtered by language
- **WPF settings UI** — configure everything from a tabbed interface

## Architecture

```
Game (NWN1 log file)
  |
  v
IGameAdapter --> ITextEvent
  |
  v
TextPipeline (strip tags -> phonetic replace -> normalize)
  |
  v
TtsManager (interrupt mode, voice selection)
  |
  v
ITtsEngine (SAPI / Piper)
  |
  v
Audio output
```

### Projects

| Project | Description |
|---------|-------------|
| `GameVoice.Core` | Interfaces, TextPipeline, Config, TtsManager |
| `GameVoice.TTS.Sapi` | Windows SAPI provider |
| `GameVoice.TTS.Piper` | Piper neural TTS provider |
| `GameVoice.Games.NWN1` | Neverwinter Nights 1 EE adapter (log watcher + parser) |
| `GameVoice.Host` | Standalone console app |
| `GameVoice.App` | WPF configuration UI |

## Requirements

- Windows 10/11
- .NET 8 Runtime
- For Piper: downloaded automatically via the app

## Getting Started

### Build

```bash
dotnet build
```

### Run the UI

```bash
dotnet run --project src/GameVoice.App
```

### Run tests

```bash
dotnet test
```

### NWN1 Setup

1. Enable chat logging in NWN1 EE: edit `settings.tml` and set `game.log.chat.all = true`
2. Launch GameVoice, go to **Game Settings**
3. Select your language
4. Set the log folder if it differs from the default (`Documents/Neverwinter Nights/logs`)
5. Go to **TTS Engine**, pick SAPI or Piper, select voices
6. Click **Start**

### Using Piper (Neural TTS)

1. Go to **TTS Engine** tab
2. Select "Piper" as engine
3. Click **Install Piper** (one-time download)
4. Click **Browse** to see available models for your language
5. Select a model and click **Download Model**
6. Assign the model to voice slots

## Configuration

Settings are saved to `%AppData%/GameVoice/config.json`. Piper models are stored in `%AppData%/GameVoice/models/`.

### Phonetic Dictionaries

Custom pronunciation files are in the `dictionaries/` folder:

- `phonetic-nwn1.json` — Faerun name pronunciations (Aribeth, Nasher, etc.)
- `voices-nwn1.json` — character name to gender mapping for voice assignment

## Tech Stack

- .NET 8 (C#)
- WPF (settings UI)
- System.Speech (SAPI)
- PiperSharp + NAudio (neural TTS)
- System.Text.Json (config)
- xUnit (36 tests)

## License

TBD
