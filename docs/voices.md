# Voices

Sayeth has five voice engines. Choose one in the **TTS Engine** tab, then a voice for each role:

| Role | Reads |
|------|-------|
| **Male** | Male characters, and those whose gender is unknown |
| **Female** | Female characters |
| **Narrator** | Descriptions, narration and system messages |
| **Your character** | Your own replies, if you have turned them on |

The play button next to a voice lets you hear it. Kokoro, Supertonic and Qwen3 download their files the first time you press it or **Start**. A new voice, speed or volume applies from the next line; for a different engine, press **Stop** and **Start**.

## Which one?

| You want | Engine |
|----------|--------|
| To try Sayeth right now | [SAPI](#sapi) |
| English, on any PC | [Kokoro](#kokoro) |
| Ukrainian, Polish, Czech or another European language | [Supertonic](#supertonic) |
| The most expressive voices, with a graphics card | [Qwen3](#qwen3) |
| A particular accent, or a language the others lack | [Piper](#piper) |

## SAPI

The voices built into Windows. They start instantly but sound robotic.

To add a language, open Windows **Settings > Time & language > Speech > Add voices**. SAPI silently skips text it has no voice for, so if you play in Ukrainian with only English voices installed, you hear nothing.

## Piper

[Piper](https://github.com/OHF-Voice/piper1-gpl/) has natural voices in more than 30 languages. Each voice is a separate download.

1. Click **Install Piper** (about 20 MB).
2. Click **Browse** to list the voices for your language.
3. Select one and click **Download Model** (20–140 MB). Repeat for each voice you want.

A name such as `en_US-lessac-medium` gives the language and region, the voice, and the quality: `low` is the fastest, `high` sounds best.

A line takes about 200–500 ms to start.

Sayeth lists the voices its version of Piper can use, so some newer ones are missing. There are none for Japanese and Korean.

If a voice gives the error *is not a single codepoint*, select it and click **Download Model** again. Sayeth 0.1.0 could download voices it can't use, and this replaces them.

## Kokoro

[Kokoro](https://github.com/hexgrad/kokoro) has 54 very natural voices in one download of about 320 MB. It runs on the processor.

The first two letters of a voice are its language and gender, so `bf_emma` is a British woman:

| Letter | Language | | Letter | Language |
|--------|----------|-|--------|----------|
| `a` | English (US) | | `h` | Hindi |
| `b` | English (UK) | | `i` | Italian |
| `e` | Spanish | | `j` | Japanese |
| `f` | French | | `p` | Portuguese (Brazil) |
| | | | `z` | Chinese |

Good ones to start with: `af_heart`, `af_bella`, `am_michael`, `bf_emma`, `bm_george`.

## Supertonic

[Supertonic](https://github.com/supertone-oss-archive/supertonic) speaks 31 languages and is fast even without a graphics card. The download is about 400 MB.

It has ten voices: `M1`–`M5` are male and `F1`–`F5` female. Each speaks every language, with a slight English accent. The language is the one selected in **Game Settings**. For languages it doesn't know, such as Chinese or Norwegian, it guesses the pronunciation.

## Qwen3

[Qwen3-TTS](https://github.com/QwenLM/Qwen3-TTS) is the most expressive engine. It has two models:

| Model | Download | Choose it for |
|-------|----------|---------------|
| **0.6B** | 1.3 GB | Speed |
| **1.7B** | 2.3 GB | Quality. Only this one follows the **Speed** slider |

| Voice | Gender | Native language |
|-------|--------|-----------------|
| `Ryan`, `Aiden` | Male | English |
| `Uncle_Fu`, `Dylan`, `Eric` | Male | Chinese |
| `Serena`, `Vivian` | Female | Chinese |
| `Ono_Anna` | Female | Japanese |
| `Sohee` | Female | Korean |

Every voice speaks all ten languages (English, Chinese, Japanese, Korean, German, French, Russian, Portuguese, Spanish and Italian) but sounds best in its own. Other languages have a foreign accent.

**Speed.** Sayeth uses the graphics card if its driver supports Vulkan 1.2, and the processor otherwise. On an RTX 4090, speech starts within about 30 ms. On a 12-thread Intel processor it starts within about 80 ms with the 0.6B model and 150 ms with the 1.7B. Only an NVIDIA card has been tested so far.

**The first start takes about 10 seconds longer** while the graphics driver prepares itself. This can happen again after a driver update.

The Qwen3 panel shows what it runs on. It can also say:

| Message | Meaning |
|---------|---------|
| *running on the CPU (no supported GPU found)* | It works, just slower. A newer graphics driver may help |
| *can't use the GPU … switching to the CPU* | The graphics card is short of memory. Close other programs that use it, or choose the 0.6B model |
| *… is slower than real time on this PC …* | Each line waits until it is complete. Kokoro or Supertonic will feel faster |
| *engine files are missing from the Sayeth folder* | Reinstall Sayeth. If it happens again, check your antivirus quarantine |

## If an engine doesn't start

Every engine except SAPI needs the **Microsoft Visual C++ Redistributable (x64)**. The installer adds it; if you declined, [install it](https://aka.ms/vs/17/release/vc_redist.x64.exe) and try again.
