# Morrowind

The adapter is `src/Sayeth.Games.Morrowind`.

Morrowind writes no conversation log (only the quest journal), so dialogue is read from the open dialogue window in the live `Morrowind.exe`. `MorrowindDialogReader` walks the UI tree from the main menu root to the `MenuDialog` window and collects the text of its `MenuDialog_hyper` elements, one per reply. Addresses and layouts come from the MWSE project's documentation of the final `Morrowind.exe` (Steam's executable is encrypted on disk, so they can only be checked in a running game).

- **New replies.** The window keeps the whole conversation and appends an element per reply, so `MorrowindDialogTracker` recognises a new reply by its element, not its text: asking about a topic twice speaks it twice. Replies on screen when Sayeth attaches are not spoken.
- **Text.** The stored text still has `@topic#` links and placeholders such as `%PCName`; `MorrowindDialogText` strips the former and fills in the latter from the player's and speaker's records. A placeholder without a known value is left out.
- **Speaker gender.** A pointer property of the window leads to the speaker (mobile actor → reference → NPC), whose flag `0x1` means female. A property's type is a single byte; the bytes after it are garbage.
- **Safety.** Each object's type tag is verified, so an unknown build yields nothing rather than nonsense.

An earlier version searched all memory for `@topic#` markup instead. It spoke binary data and loading-screen tips that happened to match, skipped replies without a link, and could not tell a repeated reply from a leftover copy.
