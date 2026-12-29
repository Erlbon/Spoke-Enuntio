"""make.py <name> <voice.onnx> <out folder>: makes the zip of one voice that Roda fetches for Enuntio.

<voice.onnx> is a Piper voice as its makers give it out, with voice.onnx.json and MODEL_CARD beside it. The sounds it makes are
not changed. It gets what the engine asks for: some notes inside the file, tokens.txt, pairs.txt (the double sounds) and
voice.json."""
import io, json, os, sys, zipfile

VOICES = {   # what the zip says about where the voice comes from, and which of its speakers reads
    'norwegian': (0, 'The voice "talesyntese" of the Piper project, made from recordings by the National Library of Norway\n'
                     '(https://www.nb.no/sprakbanken/en/resource-catalogue/oai-nb-no-sbr-15/). Licence: CC0.'),
    'alba': (0, 'The voice "alba" of the Piper project, made from recordings by the University of Edinburgh\n'
                '(https://datashare.ed.ac.uk/handle/10283/3270), by way of the voice "hifi_tts_92" (Hi-Fi TTS, read by Cori Samuel).\n'
                'Licence of both: Creative Commons Attribution 4.0 (https://creativecommons.org/licenses/by/4.0/).'),
    'jenny': (0, 'Jenny (Dioco): the voice "jenny_dioco" of the Piper project, made from the Jenny recordings by Dioco\n'
                 '(https://github.com/dioco-group/jenny-tts-dataset), which may be used for anything as long as the voice is named\n'
                 '"Jenny", or "Jenny (Dioco)" where that is possible. It was made by way of the voice "hifi_tts_92" (Hi-Fi TTS, read by\n'
                 'Cori Samuel; Creative Commons Attribution 4.0, https://creativecommons.org/licenses/by/4.0/).'),
    'aru': (4, 'The voice "aru" of the Piper project, its fifth speaker, made from recordings by the University of Liverpool\n'
               '(https://www.liverpool.ac.uk/architecture/research/acoustics-research-unit/speech-corpus/), by way of the voice\n'
               '"hifi_tts_92" (Hi-Fi TTS, read by Cori Samuel).\n'
               'Licence of both: Creative Commons Attribution 4.0 (https://creativecommons.org/licenses/by/4.0/).'),
}
CHANGED = 'Changed for Spoke-Enuntio: notes were added inside voice.onnx, and its list of sounds is in tokens.txt and pairs.txt.\n'


def size(n):
    b = b''
    while n > 127:
        b += bytes([n & 127 | 128])
        n >>= 7
    return b + bytes([n])


def field(tag, data):
    return bytes([tag]) + size(len(data)) + data


name, src, out = sys.argv[1:4]
speaker, source = VOICES[name]
cfg = json.load(io.open(src + '.json', encoding='utf-8'))
notes = {'model_type': 'vits', 'comment': 'piper', 'language': cfg['language']['name_english'], 'voice': cfg['espeak']['voice'],
         'has_espeak': '1', 'n_speakers': str(cfg['num_speakers']), 'sample_rate': str(cfg['audio']['sample_rate'])}
model = open(src, 'rb').read()
for k, v in notes.items():
    model += field(0x72, field(0x0a, k.encode()) + field(0x12, v.encode()))

pairs, tokens = [], ''
for sound, ids in cfg['phoneme_id_map'].items():
    if sound == '\n':
        continue
    if len(sound) > 1:   # a double sound: the engine reads one sign for each sound, so it gets one of Unicode's private signs
        pairs.append(sound)
        sound = chr(0xe000 + len(pairs))
    tokens += '%s %d\n' % (sound, ids[0])
how = cfg['inference']
voice = {'espeak': cfg['espeak']['voice'], 'noise': how['noise_scale'], 'noiseW': how['noise_w'], 'speaker': speaker}

os.makedirs(out, exist_ok=True)
with zipfile.ZipFile(os.path.join(out, 'voice-%s.zip' % name), 'w', zipfile.ZIP_DEFLATED) as z:
    def put(file, data):   # with a fixed date, so the same voice always gives the same zip
        z.writestr(zipfile.ZipInfo(file, (2026, 1, 1, 0, 0, 0)), data, zipfile.ZIP_DEFLATED)
    put('voice.onnx', model)
    put('tokens.txt', tokens)
    put('pairs.txt', '\n'.join(pairs))
    put('voice.json', json.dumps(voice))
    put('SOURCE.txt', source + '\n\n' + CHANGED)
    put('MODEL_CARD', open(os.path.join(os.path.dirname(src), 'MODEL_CARD'), 'rb').read())
print(name, voice, 'double sounds:', len(pairs))
