# Third-party notices

Spoke-Enuntio is licensed under the Apache License 2.0 (`LICENSE`). It comes with these parts, each under its own licence.

## espeak-ng (GNU General Public License 3.0 or later)

In the folder `espeak-ng`: a program of its own that Enuntio starts to ask how words are said. It is espeak-ng 1.52.0
(https://github.com/espeak-ng/espeak-ng, Copyright the eSpeak NG contributors and Jonathan Duddington), built from its makers'
source, which is not changed, with only the data for English and Norwegian. Its licences are the `COPYING` files beside it. Its
source is a file of each Enuntio release (`espeak-ng-1.52.0.tar.gz`), and `espeak-ng/build.ps1` in Enuntio's source builds it.

## sherpa-onnx (Apache License 2.0)

`sherpa-onnx.dll` (inside `enuntio.exe`) and `sherpa-onnx-c-api.dll`, version 2.0.4: the engine that runs the speech model and the
voices. https://github.com/k2-fsa/sherpa-onnx, Copyright 2019-2023 Xiaomi Corporation. Its licence has the same text as `LICENSE`.

## ONNX Runtime (MIT)

`onnxruntime.dll`: https://github.com/microsoft/onnxruntime, Copyright (c) Microsoft Corporation.

## Silero VAD (MIT)

`silero_vad.onnx`: tells the captions whether anyone speaks. https://github.com/snakers4/silero-vad, Copyright (c) 2020-present
Silero Team. The file is the one that the makers of sherpa-onnx publish.

## Jost, Atkinson Hyperlegible Next, Atkinson Hyperlegible Mono (SIL Open Font License 1.1)

Roda's typefaces, in `Roda-Look/Fonts` (the submodule Roda-Look) and built into the program. Their licences' full texts are the
`*-OFL.txt` files there and in the `Fonts` folder beside the program. The fonts are not changed and are not sold on their own.

- Jost: https://github.com/indestructible-type/Jost, version 3.710 (Light, Regular, Medium, SemiBold, Bold, Italic). Copyright 2020
  The Jost Project Authors.
- Atkinson Hyperlegible Next: https://github.com/googlefonts/atkinson-hyperlegible-next, version 2.001 (Regular, Medium, SemiBold,
  Bold, Italic), made by the Braille Institute of America. Copyright 2020-2024 The Atkinson Hyperlegible Next Project Authors.
- Atkinson Hyperlegible Mono: https://github.com/googlefonts/atkinson-hyperlegible-next-mono (Regular, Bold, Italic, Bold Italic),
  made by the Braille Institute of America. Copyright 2020-2024 The Atkinson Hyperlegible Mono Project Authors.

## .NET (MIT)

In the larger of the two release files: https://github.com/dotnet, Copyright (c) .NET Foundation and Contributors.

The MIT License, for ONNX Runtime, Silero VAD, .NET and Whisper:

```text
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

# Fetched on its own

These are not in the program. Roda fetches them from Enuntio's release `parts-1` after asking. Each has a `SOURCE.txt` that names
its makers and its licence.

| Part | What it is | Licence |
|---|---|---|
| Speech model | Whisper "turbo" by OpenAI (https://github.com/openai/whisper, Copyright (c) 2022 OpenAI), in 8 bits by the makers of sherpa-onnx | MIT |
| Norwegian voice | "talesyntese" of the Piper project, from recordings by the National Library of Norway | CC0 |
| Alba | "alba" of the Piper project, from recordings by the University of Edinburgh | CC BY 4.0 |
| Jenny (Dioco) | "jenny_dioco" of the Piper project, from the Jenny recordings by Dioco | Free to use when the voice is named |
| Aru | "aru" of the Piper project, from recordings by the University of Liverpool | CC BY 4.0 |

The three English voices were made by way of the voice "hifi_tts_92" (Hi-Fi TTS, read by Cori Samuel; CC BY 4.0).
