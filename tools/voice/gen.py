"""Generate N takes per line with the designed reference voices. Resumable; several workers may run (order fwd/rev, claim files).
usage: gen.py rawdir refs.json N fwd|rev|ids=a,b,c [seed]
refs.json: {"lot": {"ref": wav, "style": ""}, "johanna_late": {...}}"""
import json, os, sys, time, glob
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import soundfile as sf
from ttstext import LINES, spoken, CARRIER
from style import style
from vox import VoxMulti
RAW, REFS, N, ORDER = sys.argv[1], json.load(open(sys.argv[2])), int(sys.argv[3]), sys.argv[4]; seed = int(sys.argv[5]) if len(sys.argv) > 5 else 0
os.makedirs(RAW, exist_ok=True)
L = list(LINES)
if ORDER == 'rev': L = L[::-1]
if ORDER.startswith('ids='): s = ORDER[4:].split(','); L = [l for l in L if l['id'] in s]
def voice(l): return 'johanna_late' if l['who'] == 'johanna' and l['id'].startswith(('m8', 'm10')) and l['id'] != 'm10_r1' and 'johanna_late' in REFS else l['who']
from gen_cut import cut
G = 5  # lines per batch
def base(l): return f"{RAW}/{l['id']}_s{seed}"
def free(l):
    if os.path.exists(f'{base(l)}_{N-1}.wav'): return False
    try: return not os.path.exists('/proc/' + open(base(l) + '.claim').read())
    except FileNotFoundError: return True
v = VoxMulti(); print('loaded', flush=True)
L.sort(key=lambda l: len(l['text']), reverse=ORDER == 'rev')  # similar lengths share a batch
while True:
    g = [l for l in L if free(l)][:G]
    if not g: break
    for l in g: open(base(l) + '.claim', 'w').write(str(os.getpid()))
    a = time.time(); c = time.process_time()
    o = v.gen_many([(f"({REFS[voice(l)].get('style') or style(l, seed)})" + CARRIER.get(l['id'], '') + spoken(l), REFS[voice(l)]['ref']) for l in g], n=N, seed=seed * 1000 + sum(map(ord, g[0]['id'])))
    for l, t in zip(g, o):
        if l['id'] in CARRIER: t = [(cut(w, v.sr), ok) for w, ok in t]; t = [(w, ok and len(w) > v.sr * .5) for w, ok in t]
        for j, (w, ok) in enumerate(t): sf.write(f"{base(l)}_{j}{'' if ok else '_BAD'}.wav", w, v.sr)
        if not t[-1][1]: open(f'{base(l)}_{N-1}.wav', 'w').close()  # marker: line done, last take was a runaway
        print(l['id'], len(l['text']), [round(len(w) / v.sr, 1) for w, _ in t], [k for _, k in t], flush=True)
    d = sum(len(w) for t in o for w, _ in t) / v.sr; print('  batch wall', round(time.time() - a), 'cpu', round(time.process_time() - c), 'audio', round(d), 'cpu/s', round((time.process_time() - c) / d, 1), flush=True)
