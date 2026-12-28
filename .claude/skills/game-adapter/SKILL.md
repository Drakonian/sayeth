---
name: game-adapter
description: How to add a game to Sayeth, or fix or extend how an existing game's dialogue is read. Use for any work in src/Sayeth.Games.*, for reports such as "lines are skipped, repeated or read as garbage in <game>" or "this character has the wrong voice", for supporting another build or version of a game, and for questions about whether a game could be supported.
---

# Game adapters

## Read first

- `docs/development/games/<game>.md` for the game at hand. It explains how the game is read, and which earlier approaches failed; don't bring those back.
- `docs/development/adding-a-game.md` for a new game: how to find the dialogue, what to write and everywhere it has to be registered.
- `docs/development/architecture.md` for what happens to a line afterwards.

| Game keys | Project | Notes |
|-----------|---------|-------|
| `NWN1` | `Sayeth.Games.NWN1` | `neverwinter-nights.md` |
| `BG:EE`, `BG2:EE`, `IWD:EE`, `PST:EE` | `Sayeth.Games.BGEE` | `infinity-engine.md` |
| `Morrowind` | `Sayeth.Games.Morrowind` | `morrowind.md` |
| `Fallout1`, `Fallout2` | `Sayeth.Games.Fallout` | `fallout.md` |
| `Dragonfall` | `Sayeth.Games.Shadowrun` | `shadowrun.md` |

## A new game

1. Look for a reverse-engineering, script-extender or modding project that documents the game. Note its license: facts such as addresses may be used, code usually not.
2. Decide how the adapter will answer these four questions, and tell the user before writing it:
   - Where does the game keep the text it is showing?
   - What changes with each reply, even when the text is the same?
   - What leads from the line to its speaker's record?
   - How does the adapter recognise a build it doesn't know?
3. Write it with tests against a simulated copy of the game's memory or files.
4. Go through the "Registering it" table in `adding-a-game.md` to the end. The app's two files and the player docs are the ones that get forgotten.

## A fault in an existing game

Find out which step fails before changing anything: is the line read, is it recognised as new, does it get the right role, is it spoken? The app's Dialog Log shows lines that were read with their role; `%AppData%\Sayeth\logs\sayeth.log` shows problems and errors. Reproduce it in a test first.

A wrong voice for one character is usually a dictionary entry (`dictionaries/voices-*.json`), not code. Morrowind and Fallout have no dictionary.

## Check in the game

Passing tests show that the adapter matches the simulated game, not the real one. Addresses and offsets count as confirmed only after a run in the real game, which usually needs the user to play. Say what is still unconfirmed, and ask them to try the list under "Testing it" in `adding-a-game.md`.

When the game's behaviour turns out different from the notes, correct the notes in the same change.
