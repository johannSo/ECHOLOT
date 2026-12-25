"""QC every take in a raw dir (resumable). usage: score.py rawdir refs.json ; writes rawdir/qc.json"""
import sys, os, json, glob, re
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ttstext import LINES, spoken
from qc import QC
import soundfile as sf, librosa
RAW, REFS = sys.argv[1], json.load(open(sys.argv[2])); B = {l['id']: l for l in LINES}; F = RAW + '/qc.json'
C = json.load(open(F)) if os.path.exists(F) else {}
q = QC(); E = {}
def emb(p):
    if p not in E: y, sr = sf.read(p, dtype='float32'); E[p] = q.emb(librosa.resample(y, orig_sr=sr, target_sr=16000))
    return E[p]
import time
while True:
    n = 0
    for p in sorted(glob.glob(RAW + '/*.wav')):
        b = os.path.basename(p)
        if (b in C and C[b].get('mt') == int(os.path.getmtime(p))) or '_BAD' in b or time.time() - os.path.getmtime(p) < 3 or os.path.getsize(p) < 1000: continue
        i = re.match(r'(.+)_s\d+_\d+\.wav', b)[1]; l = B[i]; k = 'johanna_late' if l['who'] == 'johanna' and i[:2] in ('m8', 'm1') and 'johanna_late' in REFS else l['who']
        r = q.run(p, spoken(l), emb(REFS[k]['ref'])); r['mt'] = int(os.path.getmtime(p)); C[b] = r; n += 1; json.dump(C, open(F + '.t', 'w')); os.replace(F + '.t', F)
        print(b[:-4], *(f'{k}={r[k]:.2f}' for k in ('dur', 'cps', 'maxpause', 'tail', 'f0', 'f0st', 'floor', 'per', 'mos', 'sim')), flush=True)
    if '--follow' not in sys.argv: break
    if not n: time.sleep(20)
