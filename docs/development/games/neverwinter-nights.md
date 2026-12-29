# Neverwinter Nights: Enhanced Edition

The adapter is `src/Sayeth.Games.NWN1`. The game writes everything its chat window shows to `nwclientLog1.txt`, if `[game.log.chat.all]` in `settings.tml` is enabled. `Nwn1ChatLog` checks that and can turn it on.

```
[CHAT WINDOW TEXT] [Sat Mar  7 00:45:12] Aribeth: Welcome to Neverwinter, adventurer.
[CHAT WINDOW TEXT] [Tue Dec 29 07:16:45] Westan Fryar: "Goodbye."
[CHAT WINDOW TEXT] [Sat Mar  7 00:47:54] Eayle Smithdaughter attacks Aarin Gend : *hit* : (14 + 15 = 29)
```

## Following the log

`LogFileWatcher` uses a `FileSystemWatcher` and a 500 ms timer, because the game buffers its writes and the watcher misses some.

- The file is opened with `FileShare.ReadWrite`, so the game can keep writing.
- Reading starts at the end of the file. A file that got shorter is a new session and is read from the start.
- A change waits 100 ms before it is read, so a burst of writes arrives as one batch and is spoken as one sequence.

`Nwn1LineDecoder` decides per line: valid UTF-8 is read as UTF-8, anything else in the code page of the selected language. A short line that fits both follows what earlier lines showed.

## What a line is

`Nwn1TextParser` goes through these in order:

1. Take off the `[CHAT WINDOW TEXT] [time]` prefix; drop what the log adds itself.
2. Drop `[Server]` and `[Error]` lines.
3. Drop combat and other mechanical messages, and pause notices. The English patterns are always active; Russian and Ukrainian ones are added for those languages. They use a runtime `Regex` because they depend on the language. Messages in the form of speech (`Door : Damage Resistance absorbs 10 damage`) are also recognised by their wording in the game's text tables. The space before the colon is no sign of one: a character's name can end in a space.
4. `You chose: …` is the player's reply, read only if turned on. Version 8193.37 of the game doesn't write this; see "The player's replies".
5. `[DM] …` is narration.
6. `*…*` is an emote, read by the narrator.
7. `Speaker: text` is dialogue. Text in quotes gets the character's voice, the rest the narrator's. Notices such as `Loading Screen: …`, `Lost Item: …` and `Armor/Shield Applies: …` have the same form and are dropped by their label.
8. Anything else is a system message, read only if turned on. Notices that a player or game master joined or left are never read; single-player games log them too, and the name can be empty. The same goes for gold gained or lost.

**Descriptions.** The log gives a description under the character's name, just like speech. Campaigns tell them apart differently: Hordes of the Underdark and most premium modules put speech in quotes, while the original campaign and Shadows of Undrentide quote nothing. `GameLines` therefore reads the conversations of every installed campaign. Where most lines have quotes, a line without them is a description. It also takes the wording of all these notices from the game's text tables, in the player's language.

## The player's replies

The log gives a reply the player picked under the name of their character, in the same form as everyone else's speech. `PlayerCharacters` reads the names from `saves/*/player.bic` and `localvault/*.bic`. It looks at the folders again for each speaker who is no known character, because a character can be made after Sayeth has started. A name that a character in the game also has is never taken for the player's: a reply read aloud is better than a character gone silent.

## Speaker gender

The log has only names. `AuroraCharacters` reads the genders and names of all creatures from the campaigns, bundled modules and the player's `modules/*.mod`, in every installed language including fan translations.
