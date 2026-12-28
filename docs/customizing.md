# Customizing

- [Correct a character's voice](#correct-a-characters-voice)
- [Correct a pronunciation](#correct-a-pronunciation)
- [Skip key](#skip-key)
- [Language and encoding](#language-and-encoding)
- [Where files are kept](#where-files-are-kept)
- [Without a window](#without-a-window)

The voice and pronunciation files are in the `dictionaries` folder where Sayeth is installed, normally `%LocalAppData%\Programs\Sayeth\dictionaries`. Changes apply the next time you press **Start**.

> [!IMPORTANT]
> An update replaces the files that come with Sayeth. Keep a copy of your changes, or better, [share them](../CONTRIBUTING.md) so everyone gets them.

## Correct a character's voice

Add the character's name, as the game shows it, to the file for your game:

```json
{
  "Aribeth": "Female",
  "Лорд Нашер": "Male"
}
```

| Game | File |
|------|------|
| Neverwinter Nights | `voices-nwn1.json` |
| Baldur's Gate | `voices-bgee.json` |
| Baldur's Gate II | `voices-bg2ee.json` |
| Icewind Dale | `voices-iwdee.json` (create it) |
| Planescape: Torment | `voices-pstee.json` (create it) |
| Shadowrun: Dragonfall | `voices-dragonfall.json` (create it), with the English name |

The voice can be `Male`, `Female`, `Narrator` or `Protagonist`. An exact name in this file always wins over the game's own data. Morrowind and the Fallout games have no such file.

## Correct a pronunciation

Add the word to `phonetic-nwn1.json` for Neverwinter Nights, or to `phonetic-common.json` for all other games:

```json
{
  "\\bAribeth\\b": "Ah-ri-beth",
  "\\bTyr\\b": "Teer"
}
```

The left side is a regular expression, and upper and lower case don't matter. `\\b` marks the edge of a word, so `\\bTyr\\b` changes "Tyr" but not "Tyrant".

## Skip key

**Scroll Lock** ends the current line. To use another key, click the button next to **Skip line key** in the **TTS Engine** tab and press the one you want, alone or with Ctrl, Alt or Shift. Many laptops have no Scroll Lock.

- The game receives the key too, so choose one it doesn't use.
- The key is remembered by its place on the keyboard and stays the same when you switch the keyboard language.
- If the game runs as administrator, run Sayeth as administrator too, or it may not notice the key.

## Language and encoding

Sayeth supports 24 languages: Arabic, Chinese, Czech, Danish, Dutch, English, Finnish, French, German, Greek, Hungarian, Italian, Japanese, Korean, Norwegian, Polish, Portuguese, Romanian, Russian, Spanish, Swedish, Turkish, Ukrainian and Vietnamese.

The language decides how the game's text is decoded, which language Supertonic and Qwen3 speak, which Piper voices are listed, and which combat messages are left out in Neverwinter Nights.

For Neverwinter Nights you can also set the **Encoding**. Leave it on `auto` unless letters come out wrong.

## Where files are kept

Everything you download or set is in `%AppData%\Sayeth`:

| Folder or file | Contents |
|----------------|----------|
| `config.json` | Your settings, saved when you press **Start** or **Save Config** and when you close Sayeth |
| `logs` | `sayeth.log`, to attach to a bug report |
| `piper`, `models` | Piper and its voices |
| `kokoro`, `supertonic`, `qwen3` | The other engines' models. Delete a folder to free the space; Sayeth downloads it again when needed |

By default a new line interrupts the one being read. To hear every line to its end instead, close Sayeth and set `"defaultSpeakMode": "Queue"` in `config.json`.

## Without a window

Sayeth also has a console version, which you need to [build yourself](development/building.md). It uses the settings saved by the app, and both the engine and the game can be given on the command line:

```powershell
dotnet run --project src/Sayeth.Host -- --supertonic --game Morrowind
```

| Option | Values |
|--------|--------|
| Engine | `--sapi`, `--piper`, `--kokoro`, `--supertonic`, `--qwen3` |
| `--game` | `NWN1`, `BG:EE`, `BG2:EE`, `IWD:EE`, `PST:EE`, `Morrowind`, `Fallout1`, `Fallout2`, `Dragonfall` |

**S** stops the current line and **Q** quits, while its window is in front. It has no skip key and doesn't read your own replies.
