<p align="center">
  <img src="docs/images/hero.svg" alt="Sayeth: voices for RPGs that only have text. Free, runs on your PC, no mods needed." width="100%">
</p>

<p align="center">
  <a href="../../releases/latest"><b>Download</b></a> ·
  <a href="https://sayeth.app">Website</a> ·
  <a href="docs/games.md">Games</a> ·
  <a href="docs/voices.md">Voices</a> ·
  <a href="docs/customizing.md">Customizing</a> ·
  <a href="CONTRIBUTING.md">Contributing</a>
</p>

<p align="center">
  <a href="https://github.com/Drakonian/sayeth/actions/workflows/ci.yml"><img src="https://github.com/Drakonian/sayeth/actions/workflows/ci.yml/badge.svg" alt="Tests"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-1F2632" alt="Windows 10 and 11">
  <a href="LICENSE.txt"><img src="https://img.shields.io/badge/license-GPLv3-1F2632" alt="License: GPLv3"></a>
</p>

Sayeth reads game dialogue aloud while you play, with different voices for the characters, the narrator and your own hero. It all runs on your PC, so there is no account and no cloud, and you only need the internet to download the voices.

<p align="center">
  <img src="docs/images/app-dialog-log.png" alt="The dialog log: each line with the voice that read it" width="49%">
  <img src="docs/images/app-voices.png" alt="Choosing an engine and a voice for each role" width="49%">
</p>

## Games

| Game | Support |
|------|---------|
| Neverwinter Nights: Enhanced Edition | Full |
| Baldur's Gate and Baldur's Gate II: Enhanced Edition | Experimental |
| Icewind Dale: Enhanced Edition | Experimental |
| Planescape: Torment: Enhanced Edition | Experimental |
| The Elder Scrolls III: Morrowind | Experimental |
| Fallout and Fallout 2 | Experimental |
| Shadowrun: Dragonfall - Director's Cut | Experimental |

Neverwinter Nights needs its chat log turned on, which Sayeth [does with one click](docs/games.md#neverwinter-nights-enhanced-edition). The others need no setup. See [which versions work and what is read](docs/games.md). Is yours missing? [Ask for it](../../issues/new?template=game_request.yml).

## Get started

1. **Install.** Download `Sayeth-Setup` from the [latest release](../../releases/latest) and run it. It is signed by Volodver LLC, the author's company. Windows may still ask you to confirm, because Sayeth is new.
2. **Choose the game.** In **Game Settings**, select your game and the language you play it in.
3. **Choose the voices.** In **TTS Engine**, pick an engine and a voice for each role. The play button next to a voice lets you hear it.
4. **Press Start** and play.

**Scroll Lock** skips the rest of a line without leaving the game. You can [choose another key](docs/customizing.md#skip-key).

## Voices

| Engine | Sound | Languages | Download |
|--------|-------|-----------|----------|
| **SAPI** | Robotic, the voices built into Windows | Those installed in Windows | None |
| **Piper** | Natural | 30+ | 20 MB, then 20–140 MB per voice |
| **Kokoro** | Very natural | English, Spanish, Japanese and others | 320 MB |
| **Supertonic** | Very natural | 31, including Ukrainian, Polish and Czech | 400 MB |
| **Qwen3** | Expressive, best with a graphics card | 10, including English, German and others | 1.3 or 2.3 GB |

SAPI works right away. For English, try **Kokoro** next; for most other languages, **Supertonic**. [More about each engine](docs/voices.md)

## Build it yourself

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/Drakonian/sayeth.git
cd sayeth
dotnet run --project src/Sayeth.App
```

Qwen3 also needs a [native library](docs/development/building.md#qwen3-native-library); the other engines work without it.

New games, new engines and corrected voices are all welcome. [CONTRIBUTING.md](CONTRIBUTING.md) shows where to start, and the [architecture overview](docs/development/architecture.md) explains how the parts fit together.

## License

Sayeth is free software under the [GNU GPL, version 3](LICENSE.txt). [NOTICE.txt](NOTICE.txt) adds a permission for game mods and reserves the Sayeth name and logo. You may record, stream and monetize gameplay with Sayeth's voices, as far as the game and the voice you use allow it. Some voices have their own terms; see [third-party licenses](LICENSES/README.md).

Sayeth is an independent project, not affiliated with the developers or publishers of these games.
