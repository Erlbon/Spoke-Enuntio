# Spoke-Enuntio for developers

Back to the [README](../README.md).

## The parts

| Part | What it is |
|---|---|
| `src/Enuntio` | `enuntio.exe`, the program that Roda starts (.NET 10, WPF, for 64-bit Windows 10 and 11) |
| `espeak-ng` | Builds `espeak-ng.exe` from its makers' source. Enuntio asks it how words are said |
| `parts` | Makes the zips of the voices |
| `tests/Enuntio.Tests` | The tests |

The speech model and the voices are not in the program. They are files of the release `parts-1` here, and Roda's
`spokes.json` names each with its checksum.

## How Roda uses it

Roda loads none of this code. It starts `enuntio.exe` and talks to it, so a new Enuntio does not need a new Roda.

Roda keeps the settings, the microphone's menu and the downloads.

```
enuntio.exe serve [--keys]
```

- Enuntio runs until its input ends.
- Each message is one line of JSON (camelCase, UTF-8) on its input or its output. Its error output is lines for Roda's log.
- **Add fields and messages, but never rename or remove them.** Each side ignores what it does not know.

With `--keys`, a low-level keyboard hook takes Win+H, Win+Shift+H and Win+Ctrl+L before Windows sees them.

| Roda says (`op`) | Fields | What happens |
|---|---|---|
| `settings` | `language`: `no` or `en`; `voice`: the voice for English; `speech`: the model's folder; `voices`: each voice's name and its folder; `captions`: the language the captions' key turns on; `place`: where the captions were dragged to | What Enuntio uses from now on. Sent first, and at every change |
| `speak` | | It listens, as when Win+H goes down. The words go to the window in front at this moment |
| `write` | | It stops listening and writes the words, as when the key comes up |
| `read` | | It reads the marked text of the window in front |
| `quiet` | | It stops reading |
| `captions` | `language`: `no`, `en`, `auto`, or none; optional `pid` (capture only that process tree), `embed` (emit `caption` events instead of showing the floating box), `translate` (translate foreign speech to English) | It writes what the PC or target process plays, or stops |
| `transcribe` | `audio`: path to a 16 kHz PCM WAV file (or none to cancel); `output`: target `.srt` path; `language`: `no`, `en`, or `auto`; `translate`: boolean | Turns the audio file into a timestamped `.srt` subtitle file |
| `letGo` | | It stops the captions and closes the model and the voice, so that their files can be changed |
| `texts` | `texts`: English to the user's language | The words Enuntio shows from now on |

| Enuntio says (`event`) | Fields | When |
|---|---|---|
| `ready` | `keys` (the hook is in place), `canCaption`, `canTranscribe`, `texts` (every text Enuntio has, in English) | Once, at the start |
| `state` | `speaking`, `writing`, `reading`, and `captions`: their language, or none | One of them changed |
| `caption` | `text` | Live caption text when captions were started with `embed: true` |
| `transcribeProgress` | `percent` (0–100), `output` | Progress while writing an `.srt` file |
| `transcribeDone` | `output`, `cues`, `error` (or null) | An `.srt` file finished, failed, or was cancelled |
| `place` | `place` | The captions were dragged. Send it back in `settings` |
| `missing` | `part`: `speech`, or a voice's name | It was asked for something whose files are not there |

The voices are `norwegian`, `alba`, `jenny` and `aru`. All texts are in `Texts.cs`. When you change one, also change it in
Roda's `texts.json`.

## Build and test

You need the .NET 10 SDK, and Visual Studio or its Build Tools with C++ and CMake for espeak-ng.

```powershell
git submodule update --init   # Roda-Look, the box Roda and its Spokes share
espeak-ng\build.ps1
dotnet test Spoke-Enuntio.slnx -p:Platform=x64
```

`build.ps1` fetches espeak-ng's source and checks it. You need it once.

One test reads a sentence aloud with each voice and has the speech model write it down. It runs only when `ENUNTIO_PARTS`
names a folder with the parts, unpacked: `speech`, `norwegian`, `alba`, `jenny` and `aru`.

### Make a release

GitHub makes the releases (`.github/workflows/release.yml`).

1. In a pull request, change the version in `Directory.Build.props`.
2. In the same pull request, write the release notes in `docs/release-notes/<version>.md`.
3. Merge the pull request when its check passes.

After the merge, GitHub runs the tests again on Windows, starts the packed program (`tests/Start-Packed.ps1`), and publishes the
release. If a step fails, it publishes nothing. A version that already has a tag is not published again.

`pack.ps1` makes the release files. The small zip, whose name ends in `-net10`, has no .NET in it: it runs on the .NET that
Roda's Spokes share. The source of espeak-ng is a release file too, because its licence asks for that.

### Make the parts

`python parts/make.py alba <voice.onnx> <out folder>` makes the zip of a voice from
[Piper's voices](https://huggingface.co/rhasspy/piper-voices). The speech model is sherpa-onnx's Whisper "turbo" in 8 bits
(`turbo-encoder.int8.onnx`, `turbo-decoder.int8.onnx`, `turbo-tokens.txt`), in a zip as it is.

Publish them by hand as a release that is **not** the latest one, because Roda takes the program from the latest. New parts get
a new release (`parts-2`), so that an older Roda still finds its own.

## Good to know

- Whisper hears 30 seconds at a time. Longer speech is cut at its quietest spot.
- Whisper is told the language. Left to itself, it takes short Norwegian for Swedish.
- It makes words up when it hears nothing, so a recording without speech never reaches it.
- The captions hear every program except Enuntio and what it starts (Windows' process loopback), so they do not write down what
  it reads aloud.
- For the captions, the small Silero model tells speech from music. A phrase is written again and again while it is spoken, and
  the last time when it ends.
- espeak-ng leaves the punctuation out. Enuntio asks for each clause by itself and puts the marks back, or the voice reads
  without pauses.
