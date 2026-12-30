# Adding a TTS engine

An engine should run on the player's PC without Python or a separate server. A native library called through P/Invoke (Qwen3) or an ONNX model (Supertonic) works well. Its license, and that of its model, must be compatible with GPLv3 or allow a separate download.

## Writing the engine

Create `src/Sayeth.TTS.YourEngine`, reference `Sayeth.Core`, and implement `ITtsEngine`. `TtsManager` depends on this:

- **`Speak` returns immediately.** The manager calls it under its lock; a blocking engine freezes everything.
- **`Speak` never throws.** Report failures through `OnError`, from any thread.
- **`Stop` is fast and never throws.** It cancels synthesis as well as playback.
- **`IsSpeaking` is true from `Speak` until the sound ends,** including the time before it starts. The manager polls it to know when the next line can start.
- **`OnProgress`** reports a first-use download or a slow load.

`WaveOutPlaybackHost` in `Sayeth.TTS.Audio` handles playback, cancelling and `IsSpeaking` for you. Give it finished audio, or chunks through `OpenStream`. The comment on the class shows the pattern.

Also:

- Download models with `ResumableDownload` into a folder of their own under `%AppData%\Sayeth`, from a [fixed version](engines.md#downloads) and with its hash.
- Convert the speed slider (-10 to +10) with `RateScale`, so it feels the same as in the other engines.
- Put the slow loading into `EnsureModelLoaded(CancellationToken)`, which the factory calls, so the player can cancel it.

## Registering it

| Where | What |
|-------|------|
| `Sayeth.sln`, `src/Sayeth.Runtime/Sayeth.Runtime.csproj` | The project and its reference |
| `src/Sayeth.Runtime/TtsEngineFactory.cs` | `EngineNames`, a case in `CreateAsync`, the voices in `GetVoices` and `PickDefaultVoices`, and the Visual C++ check if it has native code |
| `src/Sayeth.App/ViewModels/MainViewModel.cs` | An `IsYourEngine` property, also raised in `SelectedEngine`; the language in `ApplyVoiceProfiles` if the engine needs it |
| `src/Sayeth.App/MainWindow.xaml` | A description in the **TTS Engine** tab |
| `tests/Sayeth.Core.Tests`, `tests/Sayeth.Runtime.Tests/FactoryTests.cs` | Tests for the engine and the factory |
| `LICENSES/` | License files, and the tables in its `README.md` |
| `README.md`, `docs/voices.md`, `docs/customizing.md` | What players need to know, and the console option |
| `docs/development/engines.md` | How it works and why |
