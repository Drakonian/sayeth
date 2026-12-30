# Voice engines

How each engine works inside. To add one, see [Adding a TTS engine](adding-an-engine.md).

## Downloads

Every file comes from a fixed version of its source, and `ResumableDownload` refuses it if its hash isn't the one in the code. Sources that followed the newest version broke: from November 2026 Piper replaced most of its voices with ones Sayeth's Piper can't read. A new version therefore needs new hashes, and a try in the app.

## SAPI

Uses `System.Speech.Synthesis.SpeechSynthesizer` with per-utterance rate/volume applied directly on the synthesizer. Voice names come from Windows registry (installed TTS voices). COM-based voice enumeration is expensive, so results are cached. A pending-utterance counter backs `IsSpeaking` because `SpeakAsync` reports the Speaking state asynchronously.

## Piper

Piper runs as an external process (`piper.exe`). Sayeth invokes it directly (bypassing PiperSharp's `InferAsync`) to control stdin encoding:

```
piper.exe --model "model.onnx" --config "model.onnx.json" --espeak_data "..\..\..\piper\espeak-ng-data" --tashkeel_model "..\..\..\piper\libtashkeel_model.ort" --output-raw --length_scale 1.0
```

- **Input:** text via stdin (UTF-8 without a byte order mark)
- **Output:** raw PCM on stdout (16-bit, mono, at the model's declared `sample_rate` — read from the model config JSON)
- Sayeth wraps the raw PCM into a WAV header before playback via the shared `WaveOutPlaybackHost`
- Speed control: `--length_scale` (0.5 = 2x fast, 2.0 = 2x slow), mapped from the rate slider via `RateScale`

**Program.** The last release of [rhasspy/piper](https://github.com/rhasspy/piper), from 2023. The project is archived. Its successor, [piper1-gpl](https://github.com/OHF-Voice/piper1-gpl), releases only Python packages for Windows. The old program crashes on a path with a letter outside ASCII, and voices are under the player's Windows user name. So it runs in the voice's folder and gets relative paths only, also to its own data, which it would otherwise look up by full path.

**Voices.** `PiperModelManager` uses the revision of [piper-voices](https://huggingface.co/rhasspy/piper-voices) from 2 November 2026. In later ones most voices are in a format for the successor: symbols of several characters in `phoneme_id_map`, on which `piper.exe` stops with *is not a single codepoint*. That revision already had some, and `HiddenVoices` leaves them out. Its `voices.json` gives the MD5 of each voice's files; the list itself is checked with SHA-256. **Download Model** on an installed voice replaces the files that differ, which repairs voices downloaded by Sayeth 0.1.0.

## Qwen3

Qwen3-TTS runs in-process through [qwentts.cpp](https://github.com/ServeurpersoCom/qwentts.cpp), a C++/GGML port with a plain C ABI (`qwen.h`). The official release is PyTorch-only, and that route was measured at 1.5× *slower* than real time on an RTX 4090; qwentts.cpp runs 9–11× faster than real time on the same GPU.

**Native libraries.** qwentts.cpp publishes no binaries, so `native/build-qwentts.ps1` builds them from a pinned commit into `native/qwentts/win-x64/` (gitignored). `Sayeth.TTS.Qwen3.csproj` copies them next to the executable, which is where ggml looks for its backend DLLs:

| DLL | Role | Runtime requirement |
|-----|------|---------------------|
| `qwen.dll`, `ggml.dll`, `ggml-base.dll` | qwentts.cpp + ggml core | VC++ 2015-2022 runtime (already needed by ONNX Runtime) |
| `ggml-cpu-*.dll` | CPU backend, one per instruction-set level; ggml picks the best at runtime | — |
| `ggml-cuda.dll` (`-Cuda`) | NVIDIA backend | cuBLAS (`cublas64_*`, `cublasLt64_*`, ~500MB): CUDA toolkit on PATH, or bundled with `-BundleCudaRuntime` |
| `ggml-vulkan.dll` (`-Vulkan`) | Any-vendor GPU backend | GPU driver only |

A GPU backend that cannot load (e.g. no cuBLAS) is skipped silently; with both present ggml prefers CUDA, then Vulkan, then the CPU. Building needs Visual Studio C++ build tools, CMake 3.24+ and Ninja; `-Cuda` needs the CUDA toolkit and `-Vulkan` the Vulkan SDK.

On an RTX 4090 Vulkan and CUDA measured the same (0.6B: ~11-12× real time; 1.7B: ~9×), so `build-release.ps1` ships CPU + Vulkan, and CUDA for architectures 75–120 only with `-QwenCuda`. It calls the script with `-SkipIfCurrent`, which keeps an existing build only if its stamp (`qwentts-version.txt`: commit, backend options and compiler) matches, so a developer's local build — e.g. CUDA for just their own GPU — is rebuilt rather than shipped. It also compiles with MSVC 14.29 (the "MSVC v142" component of Visual Studio), whatever newer version is installed: a newer compiler can need a newer VC++ runtime than `VisualCppRuntime` and the installer ask for.

**First-run shader compilation.** On Vulkan the driver compiles every shader pipeline the first time an executable uses them (~10s, cached per executable afterwards; a driver update typically invalidates the cache). `Qwen3Engine` therefore warms up during loading with a short line and a 48-frame typical-length line — prompt processing picks kernels by prompt length, and the streamed codec decode steps through 1/2/4/8-frame chunks — so no compilation lands on a dialog line. On the CPU only the short line runs.

**Models.** GGUF conversions from `Serveurperso/Qwen3-TTS-GGUF` at a pinned revision, downloaded on first use into `%AppData%/Sayeth/qwen3/<revision>/` with resumable `.part` files: a talker GGUF per checkpoint (0.6B ~970MB, 1.7B ~2GB, Q8_0) plus the shared 12 Hz codec GGUF (~290MB).

**Interop** (`Qwen3Native`, `Qwen3Synthesizer`):

- Structs are blittable mirrors of `qwen.h` (UTF-8 `byte*` strings, C `bool` as `byte`); `Qwen3NativeLayoutTests` pins every size and offset to the values MSVC reports, so bump `Qwen3Native.AbiVersion` and those numbers together with the pinned commit
- **Streaming:** the `on_chunk` callback (an `[UnmanagedCallersOnly]` function pointer, state passed as a `GCHandle`) hands audio to `WaveOutPlaybackHost.OpenStream`; playback starts after ~0.3s of buffered audio when synthesis is faster than real time, otherwise when the line is complete, so slow CPUs never stutter
- **Cancellation:** the `cancel` callback reads the utterance's `CancellationToken`; the library polls it once per audio frame (~80ms)
- **Errors:** `qt_last_error` is thread-local and synthesis runs on the library's worker thread, so failures are also captured from the error-level log callback
- **Speed control:** there is no numeric speed parameter; on the 1.7B model the rate slider maps to an instruction ("Speak slowly."), which the 0.6B model ignores

## Kokoro

`KokoroEngine` wraps [KokoroSharp](https://github.com/Lyrcaxis/KokoroSharp), which has its own playback, so it doesn't use `WaveOutPlaybackHost`. The voices and eSpeak NG come with the NuGet package. KokoroSharp copies them to the build output only, so `src/Directory.Build.targets` copies them when publishing; without that, a published app can't load Kokoro. `KokoroModelManager` downloads the model to `%AppData%/Sayeth/kokoro/` and also accepts a complete copy left next to the app by an earlier version.

KokoroSharp runs eSpeak NG as a program for every line. eSpeak can't open its data by a path with a letter outside ASCII, and then every line comes out silent, without an error. The installer puts Sayeth in the user's folder, so the Windows user name is enough to cause it. In such a folder `PrepareESpeak` makes the app folder the current one and gives eSpeak a relative path.

Its speed parameter is a multiplier, the reciprocal of Piper's length scale. `RateScale` has a function for each; mixing them up inverts the slider.

## Supertonic

The project ended in 2026, and its files moved to the `supertone-oss-archive` accounts on GitHub and Hugging Face.

`SupertonicSynthesizer` is a port of the official C# example: four ONNX models run in turn, on the CPU. `SupertonicTextProcessor` prepares the text and splits it into sentences. Languages the model wasn't trained on use its language-agnostic mode, `na`.

The speed parameter goes from 0.7 to 2.0 with 1.05 as the natural pace, so the slider maps to 0.7–1.05 on the slow side and 1.05–2.0 on the fast one.
