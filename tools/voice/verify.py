"""Final gate on the shipped files: completeness, format, loudness, peak, edges, tempo, speaker consistency. usage: verify.py assets/voice picks.json refs.json"""
import sys, os, json, subprocess, re
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, soundfile as sf, librosa, pyloudnorm as pyln
from ttstext import LINES; from qc import QC
D, P, R = sys.argv[1], json.load(open(sys.argv[2])), json.load(open(sys.argv[3])); ix = json.load(open(D + '/index.json')); bad = []; S = []
# Zeilen der Mannschaft ("crew") dürfen noch ohne Aufnahme sein: das Spiel zeigt dann nur den Untertitel. Alle übrigen müssen da sein
todo = [l['id'] for l in LINES if l.get('crew') and l['id'] not in ix]; LINES = [l for l in LINES if l['id'] not in todo]
assert list(ix) == [l['id'] for l in LINES], 'index incomplete'
if todo: print('crew lines without recording', len(todo), ' '.join(todo))
q = QC(utmos=False); E = {}; W = {}; mt = pyln.Meter(48000, block_size=.4)
for l in LINES:
    i = l['id']; f = f"{D}/{ix[i]['file']}"
    pr = json.loads(subprocess.run(['ffprobe', '-v', 'error', '-show_streams', '-show_format', '-of', 'json', f], capture_output=True, text=True).stdout); st = pr['streams'][0]
    x = np.frombuffer(subprocess.run(['ffmpeg', '-v', 'error', '-i', f, '-f', 'f32le', '-ac', '1', '-ar', '48000', '-'], capture_output=True).stdout, np.float32); d = len(x) / 48000
    lu = mt.integrated_loudness(x) if d > .5 else -18; pk = 20 * np.log10(np.abs(x).max()); edge = 20 * np.log10(np.sqrt(np.mean(x[-480:] ** 2)) + 1e-9)
    S.append((lu, pk, len(l['text']) / d))
    if st['codec_name'] != 'opus' or st['channels'] != 1 or abs(d - ix[i]['duration']) > .06 or abs(lu + 18) > .7 or pk > -.5 or edge > -45 or not np.isfinite(x).all(): bad.append((i, st['codec_name'], round(d - ix[i]['duration'], 3), round(lu, 1), round(pk, 1), round(edge)))
    y, sr = sf.read(P[i], dtype='float32'); W[i] = q.emb(librosa.resample(y, orig_sr=sr, target_sr=16000)); E.setdefault(l['who'], []).append(i)
S = np.array(S); print('LUFS', S[:, 0].min().round(1), S[:, 0].max().round(1), 'peak max', S[:, 1].max().round(1), 'chars/s', np.percentile(S[:, 2], [5, 50, 95]).round(1))
C = {w: np.mean([W[i] for i in v], 0) for w, v in E.items()}; C = {w: c / np.linalg.norm(c) for w, c in C.items()}
for w, v in E.items():
    s = np.array([W[i] @ C[w] for i in v]); print(w, len(v), 'similarity to speaker centroid: mean', s.mean().round(2), 'min', s.min().round(2), v[int(s.argmin())], '| other speakers max', max(float(W[i] @ C[o]) for i in v for o in C if o != w).__round__(2))
    print('   weakest', [(v[k], round(float(s[k]), 2)) for k in np.argsort(s)[:5]])
print('MB', round(sum(os.path.getsize(f"{D}/{v['file']}") for v in ix.values()) / 1e6, 2), 'seconds', round(sum(v['duration'] for v in ix.values())), 'FAIL' if bad else 'OK', bad)
