# Spoke-Enuntio

Spoke-Enuntio is speech for [Roda](https://github.com/Erlbon/Roda). You speak, and it writes your words in the program in
front. You mark a text, and it reads the text aloud. And it writes captions for what your PC plays.

*Enuntio* is Latin for "I speak out".

You do not start Enuntio yourself. Roda starts it. Without Roda, it does nothing.

All of it happens on your PC. Nothing you say, read or play is sent anywhere.

## Speak

Hold **Win+H**, speak, and let go. Your words land where the cursor is.

Choose Norwegian or English in the microphone's menu on Roda's menu bar. It stays that way until you change it.

You can speak for up to five minutes at a time. If Enuntio cannot write in the program in front, your words are on the
clipboard. That happens when another window came in front meanwhile, or when the program runs as administrator.

## Have text read aloud

Mark a text and press **Win+Shift+H**. Press it again to stop.

Most programs tell Enuntio which text is marked. In the others, Enuntio copies the text and then puts back what was on your
clipboard. If Windows' clipboard history is on, the text stays there, and Windows sends it to your other devices if you have
turned that on.

Enuntio sees for itself whether the text is Norwegian or English. For English you can choose between three voices.

## Captions for what your PC plays

Press **Win+Ctrl+L**, and what is said in a film, a meeting or any other sound your PC plays is written on the screen. Press it
again to stop, or click the small cross. The language is a choice of its own under "Captions" in the microphone's menu.

- The first words of a sentence come after two or three seconds. They may change until the sentence is finished.
- Drag the captions where you want them, also to another screen. They go away while nobody speaks.
- The microphone is not used, and nothing that is said is saved.
- They follow one language at a time, and they make mistakes, most of all with music under the speech.
- While they are on, they use a good part of the processor. On a slow PC they may fall behind and leave words out.

## What it needs

- 64-bit Windows 10 or 11, and a microphone.
- The speech model, which Roda fetches after asking you: about 570 MB to download, and 1 GB on the disk. While you use it, it
  takes up to 2 GB of memory. Five minutes after the last use, the memory is free again. Captions use the same model.
- A voice for each language you want read aloud: 58 to 71 MB each. Roda asks first here too.

While Enuntio is on, Win+H and Win+Ctrl+L open it, and not the voice typing and the captions of Windows. To give the keys back
to Windows, turn off speech in Roda's settings.

## For developers

The build, the releases, and the messages between Roda and Enuntio are in [docs/DEVELOPING.md](docs/DEVELOPING.md).

## Licence

Apache License 2.0, see [LICENSE](LICENSE). Enuntio uses sherpa-onnx, OpenAI's Whisper model, Silero VAD and voices of the Piper project,
and starts espeak-ng, a program of its own under the GNU General Public License. See
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
