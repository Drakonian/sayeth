# Architecture

A game adapter turns whatever a game offers into text events. Everything after that is the same for all games.

```mermaid
flowchart LR
    game([Game]) --> adapter[Adapter] --> pipeline[Text pipeline] --> manager[TtsManager] --> engine[Engine]
```

1. The **adapter** notices a new line, finds out who says it, and decides on a role: `Male`, `Female`, `Narrator` or `Protagonist`.
2. The **text pipeline**, which the adapter is given, cleans the line and corrects pronunciations.
3. **`TtsManager`** looks up the voice for the role and interrupts or queues.
4. The **engine** speaks.

## Projects

| Project | Contents |
|---------|----------|
| `Sayeth.Core` | Interfaces, `TtsManager`, text pipeline, config, and what adapters share: process memory, log files, game folders, archives, speaker names |
| `Sayeth.Games.NWN1` | Neverwinter Nights ([notes](games/neverwinter-nights.md)) |
| `Sayeth.Games.BGEE` | BG:EE, BG2:EE, IWD:EE and PST:EE ([notes](games/infinity-engine.md)) |
| `Sayeth.Games.Morrowind` | Morrowind ([notes](games/morrowind.md)) |
| `Sayeth.Games.Fallout` | Fallout 1 and 2 ([notes](games/fallout.md)) |
| `Sayeth.Games.Shadowrun` | Shadowrun: Dragonfall ([notes](games/shadowrun.md)) |
| `Sayeth.TTS.*` | One project per engine ([notes](engines.md)); `Sayeth.TTS.Audio` is the playback that Piper, Supertonic and Qwen3 share |
| `Sayeth.Runtime` | `GameAdapterFactory` and `TtsEngineFactory`, the only places that know every game and engine |
| `Sayeth.App` | The WPF app |
| `Sayeth.Host` | The console version |

The app and the console version both build on `Sayeth.Runtime`. A game or engine registered there appears in both.

Core, the games and the neural engines target `net10.0`. SAPI, Runtime, Host and App need `net10.0-windows`.

## Adapters

`IGameAdapter` has `Start(Action<ITextEvent> onText)`, `Stop()` and `CanAttach()`. Adapters also have the callback `OnStatus` for progress and, if they read memory, `OnProblem` for what keeps the game from being read. The app shows a problem in a red box until the adapter reports `null`.

An `ITextEvent` has the text, its type, the suggested voice, and optionally **segments**, each with its own role. `"I know" she smiles "so what?"` becomes three segments: character, narrator, character. They are spoken in order as one line.

Lines that appear at the same time must become **one event with a segment per line**. As separate events, each would interrupt the one before, and only the last would be heard.

### Who is speaking

`SpeakerVoices` picks the role for a name. The first match wins:

1. The exact name in the game's `dictionaries/voices-*.json`
2. The gender of the very character that is speaking, when the adapter can read it from memory
3. The exact name in the game's files
4. A whole-word part of a name: "Lady Aribeth" matches "Aribeth"
5. Male

`GameVoiceLoader` reads the genders from the game's files in the background. `GameFolder` finds the game through its running process, or through Steam. When characters of both genders share a name ("Guard"), `CharacterGenders` goes with the majority.

| Game | Where the gender comes from |
|------|-----------------------------|
| Infinity Engine | The speaker in memory; creature files in the archives, `override/` and expansions |
| Neverwinter Nights | Creatures in the campaigns, bundled modules and the player's own modules |
| Morrowind | The speaker in memory |
| Fallout 1 and 2 | The speaker's id in memory, looked up in the prototypes of `master.dat`, `patch*.dat` and `data/proto/critters` |
| Dragonfall | The speaker in memory, or the name of their portrait |

## Text pipeline

`GameAdapterFactory` builds a chain of `ITextProcessor`s for each game:

1. `HtmlStripper` removes `<tags>`.
2. `PhoneticReplacer` applies the pronunciation dictionary: `phonetic-nwn1.json` for Neverwinter Nights, `phonetic-common.json` for the others.
3. `WhitespaceNormalizer` collapses spaces and line breaks.

## TtsManager

One background worker drives the engine. `Interrupt`, the default mode, stops the current line for a new one. `Queue` plays every line to its end.

- `Speak` says one text, `SpeakSequence` the segments of one line.
- `SkipLine` ends the current line with all its segments; `Stop` also clears the queue. In Interrupt mode they do the same.
- `SpeakingVoice` is the role being voiced, or null, and includes the time before the sound starts. The app samples it for the status dot and the **Silence** button.
- A role without a voice profile uses the narrator's.

## App

- MVVM with a hand-written `BaseViewModel` and `AsyncRelayCommand`; no toolkit. `MainViewModel` holds nearly everything.
- Callbacks from engines and adapters arrive on background threads and go through the injected `dispatch`, so tests run the view model without WPF.
- `Themes/Tokens.xaml` holds the colours and notes the contrast each must keep. The accent is the logo's amber, so no role may be yellow.
- The skip key comes from raw input (`WM_INPUT` with `RIDEV_INPUTSINK`), not `RegisterHotKey`: a game that sets `RIDEV_NOHOTKEYS` switches registered hotkeys off, and a hotkey no longer reaches other programs. Keys are compared by scan code, because letters and virtual-key codes move with the keyboard language.
- Don't set `Console.InputEncoding`. Without a console, the app crashes silently on start.

Settings are JSON (`SayethConfig`, `ConfigManager`) in `%AppData%\Sayeth\config.json`; [Customizing](../customizing.md#where-files-are-kept) lists the other files.
