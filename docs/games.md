# Games

- [Neverwinter Nights: Enhanced Edition](#neverwinter-nights-enhanced-edition)
- [Baldur's Gate, Baldur's Gate II and Icewind Dale: Enhanced Editions](#baldurs-gate-baldurs-gate-ii-and-icewind-dale-enhanced-editions)
- [Planescape: Torment: Enhanced Edition](#planescape-torment-enhanced-edition)
- [The Elder Scrolls III: Morrowind](#the-elder-scrolls-iii-morrowind)
- [Fallout and Fallout 2](#fallout-and-fallout-2)
- [Shadowrun: Dragonfall - Director's Cut](#shadowrun-dragonfall---directors-cut)
- [If you hear nothing](#if-you-hear-nothing)

In every game:

- Select the **language you play the game in** under **Game Settings**. Older games store their text in a format that depends on it.
- You can start Sayeth before or after the game.
- Characters get a male or female voice from the game's own data. If one is wrong, you can [correct it](customizing.md#correct-a-characters-voice) in most games.
- Your own replies are skipped unless you turn them on, because you have just read them.

Neverwinter Nights writes its dialogue to a log file. In the other games, Sayeth reads the dialogue from the game's memory. It only reads and never changes the game, so you need no mod.

## Neverwinter Nights: Enhanced Edition

**Turn on the chat log.** The game doesn't write its log by default.

1. Press **Start** in Sayeth. If the log is off, Sayeth says so and shows a **Turn on chat log** button.
2. Close the game.
3. Press the button once. Your old settings are kept next to the file as `settings.tml.sayeth-backup`.

<details>
<summary>Turning it on by hand</summary>

Close the game first, because it saves its settings on exit and would undo your change. In `Documents\Neverwinter Nights\settings.tml`, find this section and set it to `true`:

```toml
[game.log.chat.all]
enabled = true
```

The game writes the section itself, so change it there rather than adding a second one.
</details>

**What is read:** dialogue, descriptions and Dungeon Master narration. Speech in quotes gets the character's voice, and the text around it the narrator's. Combat rolls, damage, skill checks and similar messages are left out in English, Russian and Ukrainian.

**Settings:** *Read player choices* reads your own replies. *Read system messages* reads the game's other messages. If the game keeps its files in an unusual place, set the **Log folder** to the one that contains `nwclientLog1.txt`.

## Baldur's Gate, Baldur's Gate II and Icewind Dale: Enhanced Editions

**Versions:** 64-bit versions of the game. Checked with 2.7.3.

**What is read:** dialogue, and remarks outside dialogue that the game has no recording of. Recorded remarks, such as answers to orders, are left to the game. Recorded lines inside a dialogue are still read.

**Settings:** *Read my character's phrases* reads your own replies.

## Planescape: Torment: Enhanced Edition

**Versions:** 64-bit versions of the game. Checked with the October 2026 update.

**What is read:** conversations. Speech gets the character's voice, descriptions the narrator's. Remarks outside conversations are not read.

**Language:** make sure the right one is selected. The Ukrainian translation marks speech differently from the others.

**Settings:** *Read my character's phrases* reads your own replies.

## The Elder Scrolls III: Morrowind

**Versions:** the final version of `Morrowind.exe`, such as the one on Steam.

**What is read:** the replies in the dialogue window. The topics you click are not read. Characters added by mods get the right voice too; talking creatures use the male voice.

## Fallout and Fallout 2

**Versions:** Sayeth knows these versions and says so if yours is a different one.

| Game | Version |
|------|---------|
| Fallout | The original from Steam, or with the Hi-Res Patch 4.1.8 |
| Fallout 2 | US version 1.02d, with or without the Hi-Res Patch |

**What is read:** what the characters say to you. Talking computers use the male voice.

**Good to know:** asking "Tell me about" the same thing twice in a row is read only once. These games show no names, so single characters can't be corrected.

## Shadowrun: Dragonfall - Director's Cut

**Versions:** checked with the Steam version. Shadowrun Returns and Hong Kong are not supported.

**What is read:** conversations, speech bubbles, loading screens, titles and the ending. Descriptions and terminals use the narrator's voice; spirits and drones use the male one.

**Settings:** *Read my character's phrases* reads your own replies.

**Language:** any, including fan translations.

## If you hear nothing

| What you see | What to do |
|--------------|------------|
| "Windows doesn't let Sayeth read the game" | The game runs as administrator. Run Sayeth as administrator too |
| "This version of the game is not supported" | Compare your version with the ones above, and [report it](../../../issues/new?template=bug_report.yml) with the message |
| "Neverwinter Nights isn't writing its chat log" | [Turn on the chat log](#neverwinter-nights-enhanced-edition) |
| Lines appear in the **Dialog Log**, but there is no sound | Press the play button next to the voice in **TTS Engine**. With SAPI, Windows may have no voice for this language; see [Voices](voices.md#sapi) |

If that doesn't help, press **Open log folder** and attach `sayeth.log` to a [bug report](../../../issues/new?template=bug_report.yml).
