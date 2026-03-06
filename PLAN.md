# GameVoice - Universal Game TTS Engine

## Vision
A local-first, game-agnostic Text-to-Speech system that works as both a standalone companion app (for non-Unity games like NWN1) and as an embeddable library (for Unity games via Harmony modding). No external APIs, no cloud, no subscriptions.

---

## Architecture

```
GameVoice.sln
|
|-- src/
|   |-- GameVoice.Core/              # Game-agnostic core library
|   |   |-- TTS/
|   |   |   |-- ITtsEngine.cs        # TTS provider abstraction
|   |   |   |-- TtsManager.cs        # Orchestrator: queue, interrupt, delay
|   |   |   |-- VoiceProfile.cs      # Voice settings (rate, pitch, volume, name)
|   |   |   |-- VoiceType.cs         # Enum: Narrator, Female, Male, Protagonist
|   |   |-- TextPipeline/
|   |   |   |-- ITextProcessor.cs    # Pipeline step interface
|   |   |   |-- TextPipeline.cs      # Chain of processors
|   |   |   |-- HtmlStripper.cs      # Remove HTML/rich text tags
|   |   |   |-- PhoneticReplacer.cs  # Regex-based pronunciation fixes
|   |   |   |-- WhitespaceNormalizer.cs
|   |   |-- GameAdapter/
|   |   |   |-- IGameAdapter.cs      # Game-specific text source abstraction
|   |   |   |-- ITextEvent.cs        # Represents a text event (dialog, bark, book, etc.)
|   |   |   |-- TextEventType.cs     # Enum: Dialog, Narration, UI, Bark, Journal, etc.
|   |   |-- Config/
|   |   |   |-- GameVoiceConfig.cs   # Unified settings model
|   |   |   |-- ConfigManager.cs     # Load/save JSON config
|   |   |-- PhoneticDictionary.cs    # Shared pronunciation dictionary (JSON, regex)
|   |
|   |-- GameVoice.TTS.Sapi/          # Windows SAPI provider
|   |   |-- SapiEngine.cs            # System.Speech.Synthesis wrapper
|   |   |-- SsmlBuilder.cs           # SSML generation for voice/pitch/rate
|   |
|   |-- GameVoice.TTS.Piper/         # Piper neural TTS provider (cross-platform)
|   |   |-- PiperEngine.cs           # PiperSharp wrapper
|   |   |-- PiperModelManager.cs     # Download/manage voice models
|   |
|   |-- GameVoice.TTS.Apple/         # macOS 'say' command provider
|   |   |-- AppleEngine.cs           # Process-based, sanitized input
|   |
|   |-- GameVoice.Host/              # Standalone console/tray app
|   |   |-- Program.cs               # Entry point, DI setup
|   |   |-- GameDetector.cs          # Auto-detect running game
|   |   |-- AdapterLoader.cs         # Load game adapter (plugin DLLs)
|   |
|   |-- GameVoice.Games.NWN1/        # Neverwinter Nights 1 EE adapter
|   |   |-- Nwn1Adapter.cs           # Implements IGameAdapter
|   |   |-- LogFileWatcher.cs        # FileSystemWatcher on nwclientLog*.txt
|   |   |-- Nwn1TextParser.cs        # Parse NWN log format into TextEvents
|   |   |-- Nwn1Config.cs            # NWN-specific settings (log path, filters)
|   |
|   |-- GameVoice.Games.Unity/       # Base library for Unity game adapters
|   |   |-- UnityAdapterBase.cs      # Common Harmony patching utilities
|   |   |-- UnityButtonFactory.cs    # Reusable UI button injection
|   |   |-- UnityTextHook.cs         # Generic TextMeshPro/UGUI text hooks
|   |
|-- tests/
|   |-- GameVoice.Core.Tests/
|   |-- GameVoice.TTS.Sapi.Tests/
|   |-- GameVoice.Games.NWN1.Tests/
|
|-- docs/
|   |-- adding-a-game.md             # Guide for creating new game adapters
|   |-- adding-a-tts-engine.md       # Guide for adding TTS providers
|
|-- dictionaries/
|   |-- phonetic-common.json         # Shared pronunciation fixes
|   |-- phonetic-nwn1.json           # NWN1-specific names (Nasher, Aribeth, etc.)
```

---

## Key Interfaces

### ITtsEngine (TTS Provider)
```csharp
public interface ITtsEngine
{
    string Name { get; }
    bool IsAvailable { get; }
    string[] GetVoices();
    void Speak(string text, VoiceProfile profile);
    void Stop();
    bool IsSpeaking { get; }
}
```

### IGameAdapter (Game Plugin)
```csharp
public interface IGameAdapter
{
    string GameName { get; }
    bool CanAttach();                          // Is this game running/detectable?
    void Start(Action<ITextEvent> onText);     // Start watching for text events
    void Stop();                               // Stop watching
}
```

### ITextEvent (What the game produces)
```csharp
public interface ITextEvent
{
    string Text { get; }
    TextEventType Type { get; }                // Dialog, Narration, Bark, Journal...
    VoiceType? SuggestedVoice { get; }         // Hint for gender/narrator selection
    DateTime Timestamp { get; }
}
```

---

## Data Flow

```
Game (NWN1 log / Unity hook)
  |
  v
IGameAdapter -- produces --> ITextEvent
  |
  v
TextPipeline (strip tags -> phonetic replace -> normalize)
  |
  v
TtsManager (queue, interrupt logic, voice selection)
  |
  v
ITtsEngine (SAPI / Piper / Apple)
  |
  v
Audio output
```

---

## NWN1 Adapter Strategy

NWN1 EE writes all dialog/chat to log files when `game.log.chat.all = true` in `settings.tml`.

- **LogFileWatcher**: Uses `FileSystemWatcher` + periodic tail on `nwclientLog1.txt`
- **Nwn1TextParser**: Parses log lines to identify:
  - NPC dialog (lines with speaker names)
  - Player responses
  - System messages (filtered out)
  - DM narration
- **Config**: Path auto-detection from `~/Documents/Neverwinter Nights/`

### NWN1 Log Format Examples
```
[CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:00] Aribeth: Welcome to Neverwinter, adventurer.
[CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:05] You chose: I'm here to help.
```

---

## Unity Game Adapter Strategy

For future Unity games (like the Pathfinder mod), the `GameVoice.Games.Unity` base provides:

- Reusable Harmony patch helpers
- Button injection into UI
- TextMeshPro hover/click hooks
- The game-specific mod references `GameVoice.Core` + `GameVoice.Games.Unity` and only needs to define its own patches targeting game-specific classes

---

## Phase Plan

### Phase 1 - Foundation
- [ ] Solution structure and project scaffolding
- [ ] `GameVoice.Core`: ITtsEngine, IGameAdapter, ITextEvent, TextPipeline, Config
- [ ] `GameVoice.TTS.Sapi`: Windows SAPI provider with SSML
- [ ] Unit tests for core + text pipeline

### Phase 2 - NWN1 Adapter
- [ ] `GameVoice.Games.NWN1`: Log watcher, text parser
- [ ] NWN1 phonetic dictionary (Faerun names)
- [ ] `GameVoice.Host`: Console app that ties it all together
- [ ] End-to-end testing with NWN1 EE

### Phase 3 - Enhanced TTS
- [ ] `GameVoice.TTS.Piper`: Neural TTS for better voice quality
- [ ] `GameVoice.TTS.Apple`: macOS support
- [ ] Voice model management (download, select)

### Phase 4 - Unity Game Support
- [ ] `GameVoice.Games.Unity`: Base adapter for Unity/Harmony games
- [ ] Port Pathfinder WotR as proof-of-concept Unity adapter
- [ ] Documentation: "How to add a new game"

### Phase 5 - Polish
- [ ] System tray UI (WinForms/WPF notification icon)
- [ ] Auto-detect running game
- [ ] Hotkey support (global stop/pause)
- [ ] Installer / single-file publish

---

## Tech Stack
- .NET 8 (LTS, self-contained publish)
- System.Speech (SAPI)
- PiperSharp (neural TTS)
- Lib.Harmony (for Unity game adapters only)
- System.Text.Json (config)
- xUnit (tests)

---

## Design Principles
1. **Local-first**: No external APIs, no internet required, no API keys
2. **Plugin architecture**: New games = new adapter DLL, nothing else changes
3. **Dual-mode**: Works standalone (NWN1) AND embedded in Unity mods
4. **Cross-platform ready**: Core + Piper work on Windows/Linux/macOS
5. **Minimal dependencies**: Each project only references what it needs

---

## Lessons from Pathfinder Mod (What to Fix)

Reviewed the PathfinderTextToSpeechMod codebase. These are anti-patterns to avoid:

1. **No static mutable globals**: The Pathfinder mod uses `Main.Speech`, `Main.Settings`, `Main.Logger` as public static fields everywhere. We use dependency injection instead.
2. **Cache compiled Regex**: Pathfinder creates `new Regex("<[^>]+>")` on every call. We compile once as `static readonly` or use `GeneratedRegex` (.NET 8).
3. **Sanitize shell input (macOS)**: Pathfinder's `AppleSpeech` passes user text directly to `/bin/bash -c` with only `"` stripped. This is command injection. We must properly escape or use argument arrays.
4. **Don't destroy/reinit to stop**: Pathfinder calls `destroySpeech()` + `initSpeech()` just to stop playback. We use proper cancel/stop APIs.
5. **Avoid recomputing derived data**: Pathfinder's `VoicesDict` property creates a new Dictionary on every access. Cache it.
6. **Write tests**: Pathfinder has 1 test file. We aim for good coverage on Core and TextPipeline.

---

## NuGet Packages

| Package | Project | Purpose |
|---------|---------|---------|
| `System.Speech` | TTS.Sapi | Windows SAPI (built into .NET on Windows) |
| `PiperSharp` | TTS.Piper | Local neural TTS wrapper |
| `Lib.Harmony` | Games.Unity | Harmony patching for Unity mods |
| `Microsoft.Extensions.DependencyInjection` | Host | DI container |
| `Microsoft.Extensions.Hosting` | Host | Generic host for background services |
| `System.Text.Json` | Core | Config serialization (no Newtonsoft needed) |
| `xunit` + `xunit.runner.visualstudio` | Tests | Test framework |

---

## Scaffolding Commands (Phase 1)

```bash
cd C:\Users\Drakonian\Documents\GameVoice

# Solution
dotnet new sln -n GameVoice

# Core library
dotnet new classlib -n GameVoice.Core -o src/GameVoice.Core -f net8.0
dotnet sln add src/GameVoice.Core

# SAPI TTS provider
dotnet new classlib -n GameVoice.TTS.Sapi -o src/GameVoice.TTS.Sapi -f net8.0
dotnet sln add src/GameVoice.TTS.Sapi

# NWN1 adapter
dotnet new classlib -n GameVoice.Games.NWN1 -o src/GameVoice.Games.NWN1 -f net8.0
dotnet sln add src/GameVoice.Games.NWN1

# Host app
dotnet new console -n GameVoice.Host -o src/GameVoice.Host -f net8.0
dotnet sln add src/GameVoice.Host

# Tests
dotnet new xunit -n GameVoice.Core.Tests -o tests/GameVoice.Core.Tests -f net8.0
dotnet sln add tests/GameVoice.Core.Tests

# References
dotnet add src/GameVoice.TTS.Sapi reference src/GameVoice.Core
dotnet add src/GameVoice.Games.NWN1 reference src/GameVoice.Core
dotnet add src/GameVoice.Host reference src/GameVoice.Core
dotnet add src/GameVoice.Host reference src/GameVoice.TTS.Sapi
dotnet add src/GameVoice.Host reference src/GameVoice.Games.NWN1
dotnet add tests/GameVoice.Core.Tests reference src/GameVoice.Core
```

---

## Phase 1 Detailed Breakdown

### Step 1: Scaffold solution (use commands above)

### Step 2: GameVoice.Core interfaces
```
src/GameVoice.Core/
  TTS/
    ITtsEngine.cs          # Speak, Stop, IsSpeaking, GetVoices
    TtsManager.cs          # Queue management, interrupt mode, voice selection
    VoiceProfile.cs        # Record: Name, Rate, Volume, Pitch
    VoiceType.cs           # Enum: Narrator, Female, Male, Protagonist
  TextPipeline/
    ITextProcessor.cs      # string Process(string input)
    TextPipeline.cs        # List<ITextProcessor>, runs in order
    HtmlStripper.cs        # Compiled regex to strip tags
    PhoneticReplacer.cs    # Applies phonetic dictionary
    WhitespaceNormalizer.cs # Trim, collapse whitespace, normalize newlines
  GameAdapter/
    IGameAdapter.cs        # Start(callback), Stop, GameName, CanAttach
    ITextEvent.cs          # Text, Type, SuggestedVoice, Timestamp
    TextEventType.cs       # Enum: Dialog, Narration, Bark, Journal, System, UI
  Config/
    GameVoiceConfig.cs     # Root config: TTS settings, adapter settings
    ConfigManager.cs       # Load/save from JSON file
```

### Step 3: GameVoice.TTS.Sapi
- Wrap `System.Speech.Synthesis.SpeechSynthesizer`
- Build SSML from VoiceProfile (voice name, rate, pitch, volume)
- Implement proper `Stop()` via `SpeechSynthesizer.SpeakAsyncCancelAll()`
- List voices via `SpeechSynthesizer.GetInstalledVoices()`

### Step 4: Tests
- TextPipeline tests (tag stripping, phonetic replacement, whitespace)
- TtsManager tests (queue behavior, interrupt mode)
- Config serialization round-trip tests

### Step 5: Verify it speaks
- Minimal Program.cs that loads config, initializes SAPI, speaks "Hello from GameVoice"
