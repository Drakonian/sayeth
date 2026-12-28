# Infinity Engine

BG:EE, BG2:EE, IWD:EE and PST:EE share one adapter, `src/Sayeth.Games.BGEE`. Its tests run against a miniature of the game's memory.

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
