# Fallout 1 and 2

Both games share one adapter, `src/Sayeth.Games.Fallout`.

The games write no dialogue log (its `.MSG` text is packed in `MASTER.DAT`), so the
on-screen line is read from the live process. Unlike Morrowind, the engine hands us a
**fixed address**: it copies the current NPC reply, null-terminated, into a static
buffer in the executable image at a constant module RVA (`0x18DAF8` for the Steam +
Hi-Res Patch 4.1.8 build, `falloutwHR.exe`, image base `0x400000` → absolute
`0x58DAF8`). `FalloutMemoryReader` reads it each ~120ms poll, in the code page of the
selected language.

**New replies.** Two more fixed values tell when a line is new, even if its text repeats:

- `curReviewSlot` counts the replies of the conversation (up to 80; after that only changed
  text is noticed).
- `gReplyWin`, the reply window's handle, is -1 outside conversations. It matters because the
  counter restarts per conversation, so greeting the same person twice can show the same
  count and text. It stays open while bartering.

"Tell me about" answers overwrite the text without being counted, so changed text counts as
new too; asking about the same thing twice in a row is therefore spoken once. The line on
screen when Sayeth attaches is not spoken.

The Hi-Res Patch injects through `DDRAW.dll` but does not rebase the EXE, so the RVA is
stable for this build; the reader resolves the module base at runtime regardless.

Addresses differ between builds, so `FalloutBuild` lists them per build, keyed by the PE
header's TimeDateStamp; the reader refuses any other build, whose memory there holds
unrelated data. Known: the Hi-Res Patch 4.1.8 build and the `FALLOUTW.EXE` Steam ships, and
Fallout 2 US 1.02d.

**Fallout 2** keeps the same values under the same names, documented by fallout2-re for the
very executable Steam ships. Its Hi-Res Patch changes 38 bytes of that file and moves
nothing, so `fallout2.exe` and `fallout2HR.exe` are one build here. The prototype files are
the same too; only the archive format differs. There is no "Tell me about", and the reply
window also stays open on the party control screens.

**Speaker gender.** The engine's `dialog_target` pointer (named in fallout1-re, which was
made from Steam's `FALLOUTW.EXE`) holds the object being talked to; its prototype id is at
`+0x64`. `FalloutCharacters` maps ids to the gender stat (offset `0xB8` of each `.PRO`) read
from `master.dat`. To add a build, find `dialog_target` as the fifth of six consecutive
dwords initialised to `0, -1, 0, 0, 0, -1`, with ~20 code references; the reply buffer has 11.
`curReviewSlot` and `gReplyWin` follow it at `+0x180` and `+0x188`, with 16 references each.
