# Contributing to Sayeth

Bug reports, voice and pronunciation corrections, new games and new TTS engines are all welcome. For anything larger than a small fix, please open an issue first, so we can agree on the approach before you spend time on it.

## Where to start

- **Wrong voice or pronunciation:** edit the files in `dictionaries/`; the README describes [voices](README.md#voice-assignment) and [pronunciation](README.md#phonetic-dictionaries).
- **A new game:** see [Adding a New Game](README.md#adding-a-new-game), especially "Finding a game's dialogue".
- **A new TTS engine:** see [Adding a New TTS Engine](README.md#adding-a-new-tts-engine).
- **Building and technical details:** see [BUILD.md](BUILD.md).

## Before you open a pull request

- Run `dotnet test`; all tests must pass. GitHub runs them on the pull request too.
- Add tests for new behaviour. Tests for a game use a simulated copy of its memory or files, so they run without the game installed.
- For a change to a game adapter, say which version and language of the game you tried it with.
- If you add or update a dependency, update its file in `LICENSES/` and the tables in the README's [License](README.md#license) section. Its license must be compatible with GPLv3.

## What can't be accepted

- Files taken from a game, or long passages of its text.
- Code copied from a project whose license isn't compatible with GPLv3. That includes projects Sayeth's adapters refer to: fallout1-re and fallout2-re (no commercial use), EEex (no license) and MWSE (GPLv2). Facts they document, such as addresses and memory layouts, are fine; write the code yourself.

## License of your contribution

By opening a pull request you confirm that you wrote the contribution or otherwise have the right to submit it, and you agree to license it under the same terms as Sayeth: the GNU General Public License version 3 with the additional permission for game mods in [NOTICE.txt](NOTICE.txt). You keep the copyright to your work.
