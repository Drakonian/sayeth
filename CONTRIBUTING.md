# Contributing to Sayeth

Bug reports, voice and pronunciation corrections, new games and new TTS engines are all welcome. [Open an issue](../../issues/new/choose) for any of them. The form asks whether you would like to help; a report alone is useful too.

For anything larger than a small fix, please open the issue before you start, so we can agree on the approach before you spend time on it.

## Where to start

- **Without programming:** try Sayeth in a game you own, above all one marked [experimental](README.md#games), and report what goes wrong. You can also offer to test in someone else's issue.
- **Wrong voice or pronunciation:** edit the files in `dictionaries/`, as described for [voices](docs/customizing.md#correct-a-characters-voice) and [pronunciation](docs/customizing.md#correct-a-pronunciation).
- **A new game:** see [Adding a game](docs/development/adding-a-game.md), especially "Finding the dialogue".
- **A new TTS engine:** see [Adding a TTS engine](docs/development/adding-an-engine.md).
- **How it works:** see the [architecture](docs/development/architecture.md), and [Building and releasing](docs/development/building.md).
- **With Claude Code:** `CLAUDE.md` and the skills in `.claude/skills/` point it to the same pages.

## Before you open a pull request

- Run `dotnet test`; all tests must pass. GitHub runs them on the pull request too.
- Add tests for new behaviour. Tests for a game use a simulated copy of its memory or files, so they run without the game installed.
- For a change to a game adapter, say which version and language of the game you tried it with.
- If you add or update a dependency, update its file in `LICENSES/` and the tables in its [README](LICENSES/README.md). Its license must be compatible with GPLv3.

## What can't be accepted

- Files taken from a game, or long passages of its text.
- Code copied from a project whose license isn't compatible with GPLv3. That includes projects Sayeth's adapters refer to: fallout1-re and fallout2-re (no commercial use), EEex (no license) and MWSE (GPLv2). Facts they document, such as addresses and memory layouts, are fine; write the code yourself.

## License of your contribution

By opening a pull request you confirm that you wrote the contribution or otherwise have the right to submit it, and you agree to license it under the same terms as Sayeth: the GNU General Public License version 3 with the additional permission for game mods in [NOTICE.txt](NOTICE.txt). You keep the copyright to your work.
