# Third-party licenses

Sayeth itself is under the [GNU GPL, version 3](../LICENSE.txt), with the additions in [NOTICE.txt](../NOTICE.txt). The components below keep their own licenses, and the texts are in this folder. Builds copy `LICENSE.txt`, `NOTICE.txt` and these texts next to the executable; keep them in anything you distribute.

## Shipped with Sayeth

| Component | License |
|-----------|---------|
| eSpeak NG 1.52.0 (separate program used by Kokoro) | GPL 3.0 or later, [source](eSpeakNG-SOURCE.txt) |
| KokoroSharp | MIT |
| Kokoro voices | Apache 2.0 |
| PiperSharp | MIT |
| Supertonic (code) | MIT |
| qwentts.cpp | MIT |
| ggml | MIT |
| ONNX Runtime | MIT |
| NAudio | MIT |
| NumSharp | Apache 2.0 |
| Newtonsoft.Json | MIT |
| SharpCompress | MIT |
| OpenTK | MIT |
| .NET, WPF, System.Speech, System.Numerics.Tensors | MIT |
| Fixel font | SIL Open Font License 1.1 |

## Downloaded on request

| Component | License |
|-----------|---------|
| Kokoro TTS model | Apache 2.0 |
| Piper TTS | MIT (its package includes eSpeak NG, GPL 3.0 or later) |
| Piper voices | Varies per voice; see its model card |
| Supertonic 3 model weights | BigScience OpenRAIL-M (has use restrictions) |
| Qwen3-TTS model weights | Apache 2.0 |

When you add or update a dependency, update its file here and these tables.
