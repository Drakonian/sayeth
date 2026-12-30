# Adding a game

Most of the work is finding the dialogue. The rest is one project and a few registrations. Read the [architecture](architecture.md) first, and the notes of the game most like yours:

| Your game | Closest example |
|-----------|-----------------|
| Writes its dialogue to a file | [Neverwinter Nights](games/neverwinter-nights.md) |
| Has a script engine, such as Lua | [Infinity Engine](games/infinity-engine.md) |
| Has a mod or script extender that documents its memory | [Morrowind](games/morrowind.md) |
| Keeps the line at a fixed address | [Fallout](games/fallout.md) |
| Is made with Unity | [Shadowrun: Dragonfall](games/shadowrun.md) |

## Finding the dialogue

What the existing adapters taught us, in order of importance:

1. **Take the text from where the game shows it.** A log file or mod API is best. Otherwise read the dialogue window, reply buffer or interface variable the game itself uses; a reverse-engineering or script-extender project for the game often documents it. Don't scan memory for text that looks like dialogue. Earlier versions did: they found leftovers and binary junk, and couldn't tell a repeat from an old copy.
2. **Recognise a new line by an event, not by its text.** Characters repeat themselves. Use something the game changes per reply: a new window element (Morrowind), a reply counter (Fallout), a new log line (Neverwinter Nights, Infinity Engine). Also find out what marks the start and end of a conversation.
3. **Identify the speaker by reference, not by name.** Follow the game's pointer or id to the character's record and read the gender there; this works in every language. If there is only a name, read the names from the game's files in every installed language. Name dictionaries are for corrections.
4. **Decode text with the selected language.** Older games store text in a Windows code page: use `WindowsCodePage.For(language)`, never a fixed encoding. Avoid filters that depend on English words.
5. **In Unity games, read the objects by name.** The .NET runtime keeps the names of all classes and fields in memory, so `MonoReader` in the Shadowrun adapter can follow them from outside the game. A decompiler such as ILSpy shows which ones hold the dialogue. The offsets inside `mono.dll` differ per Unity version; the functions it exports, such as `mono_class_get_name`, reveal them. Games built with IL2CPP have no `Managed` folder and need another approach.
6. **Refuse what you don't recognise.** Check the game's build or the type tags of its objects, so that an unknown version gives silence rather than nonsense, and report it through `OnProblem`.

You may use facts from other projects, such as addresses and layouts, but not their code unless its license fits; see [CONTRIBUTING.md](../../CONTRIBUTING.md#what-cant-be-accepted).

## Writing the adapter

1. Create `src/Sayeth.Games.YourGame` and `tests/Sayeth.Games.YourGame.Tests` like the existing ones, and add both to `Sayeth.sln`. The adapter references only `Sayeth.Core`.
2. Implement `IGameAdapter`, with `OnStatus` and `OnProblem`. Use what `Sayeth.Core` has:

   | Need | Use |
   |------|-----|
   | Read a running game's memory, survive its restarts | `GameProcess` |
   | Follow a log file | `LogFileWatcher` |
   | Turn a speaker's name into a voice | `SpeakerVoices` |
   | Find the game's folder, load genders in the background | `GameFolder`, `GameVoiceLoader` |
   | Split speech from description | `MarkedText` |

3. Send lines that appear together as one event with segments.

## Registering it

| Where | What |
|-------|------|
| `src/Sayeth.Runtime/Sayeth.Runtime.csproj` | Project reference |
| `src/Sayeth.Runtime/GameAdapterFactory.cs` | Key and display name in `Games`, and a case in `Create`. The key is saved in players' settings, so it can't change later |
| `src/Sayeth.App/ViewModels/MainViewModel.cs` | An `IsYourGame` property, also raised in `SelectedGame` and `LoadFromConfig` |
| `src/Sayeth.App/MainWindow.xaml` | A settings group in the **Game Settings** tab |
| `tests/Sayeth.Runtime.Tests/FactoryTests.cs` | The factory creates it |
| `dictionaries/` | `voices-*.json` if characters need corrections |
| `README.md`, `docs/games.md` | The game, its supported versions and what is read |
| `docs/customizing.md` | The `--game` key and the voice file |
| `.github/ISSUE_TEMPLATE/` | The game in the lists of `bug_report.yml` and `voice_correction.yml` |
| `docs/development/games/` | How it works and why |

## Testing it

The tests run without the game, against a simulated copy of its memory or files; see `GameMemory.cs` in the existing test projects. Then try the running game with:

- the same line twice, and the same character twice
- a conversation that is already open when Sayeth starts
- a version in another language, if there is one
- a female and a male character
