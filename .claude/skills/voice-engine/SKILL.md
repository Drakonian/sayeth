---
name: voice-engine
description: How to add a text-to-speech engine to Sayeth, or fix or change an existing one (SAPI, Piper, Kokoro, Supertonic, Qwen3). Use for any work in src/Sayeth.TTS.*, TtsManager or TtsEngineFactory, for playback, interruption, latency, model download or GPU problems, and for updating qwentts.cpp or its native build.
---

# Voice engines

## Read first

- `docs/development/engines.md`: how each engine works inside, and why.
- `docs/development/adding-an-engine.md`: the rules `TtsManager` depends on, and everywhere an engine has to be registered. The rules apply to changes in existing engines too.

## Easy to break

- `Speak` and `Stop` run under `TtsManager`'s lock. Anything slow in them freezes the app and Interrupt mode.
- `IsSpeaking` must also be true between `Speak` and the first sound. Otherwise the manager starts the next line, which cancels this one.
- A line that was stopped must not start playing when its synthesis finishes later. `WaveOutPlaybackHost` guards against that with a token per utterance; keep using the token.
- The speed slider means a duration in some engines and a speed in others. `RateScale` has a function for each.

## Updating qwentts.cpp

These belong together; change them in one go:

1. `$Commit` in `native/build-qwentts.ps1`
2. `Qwen3Native.AbiVersion` and the structs in `Qwen3Native.cs`, if `qwen.h` changed
3. The sizes and offsets in `Qwen3NativeLayoutTests`, as MSVC reports them

Release builds use MSVC 14.29 on purpose; see `engines.md`.

## Check by listening

The tests use no models and can't tell whether speech sounds right. After a change to synthesis or playback, run the app, or ask the user to, and try the play buttons, a new line during another, and **Silence**. Say what you haven't tried.
