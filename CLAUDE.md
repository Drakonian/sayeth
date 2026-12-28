# Sayeth

A Windows app (.NET 10, WPF) that reads the dialogue of video games aloud with local text-to-speech. Older names, HearMe and GameVoice, may still turn up; use Sayeth.

```powershell
dotnet build
dotnet test                                  # close Sayeth first, or its DLLs are locked
dotnet test tests/Sayeth.Games.NWN1.Tests    # one project
dotnet run --project src/Sayeth.App
```

## Where things are

Game adapter → text pipeline → `TtsManager` → engine. `src/Sayeth.Core` has the interfaces and shared parts, `src/Sayeth.Games.*` one project per game or game engine, `src/Sayeth.TTS.*` one per voice engine. `src/Sayeth.Runtime` builds both by key, for `Sayeth.App` (WPF) and `Sayeth.Host` (console).

Read the matching page before working on:

| Topic | Page |
|-------|------|
| How the parts fit together, the app, voices for speakers | `docs/development/architecture.md` |
| A game | `docs/development/games/<game>.md`, and the `game-adapter` skill |
| A voice engine | `docs/development/engines.md`, and the `voice-engine` skill |
| Building, tests, CI, releases, the installer | `docs/development/building.md` |

## Rules

- `ITtsEngine.Speak` and `Stop` return at once and never throw; failures go to `OnError`.
- Lines that appear together are one event with segments. As separate events, only the last would be heard.
- Memory readers refuse a build they don't recognise and report it through `OnProblem`; they never guess.
- Decode game text with the selected language (`WindowsCodePage.For`), and don't rely on English words.
- Tests need no game and no downloaded model.
- Never copy code from fallout1-re, fallout2-re, EEex or MWSE; their licenses don't allow it. Facts such as addresses are fine. New dependencies must be compatible with GPLv3 and get a file and a table row in `LICENSES/`.

## Documentation

Each fact has one home. Update it there, in the same change as the code:

| Page | For | Holds |
|------|-----|-------|
| `README.md` | Players who have never seen Sayeth | What it is, games, getting started. Keep it to about two screens; details go below |
| `docs/*.md` | Players | Games, voices, customizing. No class names |
| `docs/development/` | Contributors and Claude | How it works and why, including approaches that failed |
| `.claude/skills/` | Claude | Procedures. They point to the pages above and don't repeat them |

Leave out what goes stale and can be looked up: numbers of tests, lists of files, package versions.
