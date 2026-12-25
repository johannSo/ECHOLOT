"""wav -> Opus/WebM + manifest. Loops get 0.5 s circular pre/post-roll, the engine loops inside [start,end], so codec
padding or priming can never open the seam."""
import os, sys, json, subprocess, numpy as np, soundfile as sf
from concurrent.futures import ThreadPoolExecutor
BASE = os.environ.get('MSFX', os.path.expanduser('~/.cache/echolot-audio')); ROOT = os.path.abspath(os.path.dirname(__file__) + '/../..'); A = ROOT + '/public/assets/audio'; SR = 48000; PR = .5
from music import TR
DUCK = dict(st_discovery=.35, st_objective=.6, st_life_found=.3, st_crash=.15); BR = dict(europa_dive_singer=72, cruise_tension=72, jupiter=80, uranus_silence=80, moon=88, triton_base=88, credits=96)   # delivery budget: dark or layered stems need less
RN = lambda n: n[3:] if n.startswith('st_') else n
def enc(x, dst, kb, loop):
    n = len(x); p = int(PR * SR)
    if loop: idx = np.arange(-p, n + p) % n; x = x[idx]
    tmp = dst + '.tmp.wav'; out = dst[:-5] + '.part.webm'; os.makedirs(os.path.dirname(dst), exist_ok=True); sf.write(tmp, x, SR, subtype='PCM_24')
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', tmp, '-map_metadata', '-1', '-fflags', '+bitexact', '-c:a', 'libopus', '-b:a', f'{kb}k', '-vbr', 'on', '-compression_level', '10', '-application', 'audio', out], check=True); os.remove(tmp); os.replace(out, dst)
    s = PR if loop else 0.; return dict(file=os.path.basename(dst), start=s, end=s + n / SR, loop=bool(loop), gain=1., dur=round(n / SR, 4))
def main():
    jobs = []; M = {}; X = {}
    for n, d in TR.items():
        st = {}; M[RN(n)] = dict(loop=d['loop'], bars=d['bars'], duck=DUCK.get(n, 0), stems=st)
        for s in d['stems']:
            f = n if s == 'base' else f'{n}_{s}'; p = f'{BASE}/music/{f}.wav'
            if os.path.exists(p): jobs.append((p, f'{A}/music/{RN(f)}.webm', BR.get(f, d['br']), d['loop'], st, s))
            else: print('missing', p)
    meta = json.load(open(BASE + '/sfx/sfx.json'))
    for n, m in meta.items(): jobs.append((f'{BASE}/sfx/{n}.wav', f'{A}/sfx/{n}.webm', m['br'], m['loop'], X, n))
    def run(j):
        p, dst, kb, loop, tgt, k = j
        if os.path.exists(dst) and os.path.getmtime(dst) > os.path.getmtime(p):   # up to date
            n = sf.info(p).frames; s = PR if loop else 0.; return tgt, k, dict(file=os.path.basename(dst), start=s, end=s + n / SR, loop=bool(loop), gain=1., dur=round(n / SR, 4))
        x, _ = sf.read(p, always_2d=True, dtype='float32'); return tgt, k, enc(x, dst, kb, loop)
    only = sys.argv[1:]
    with ThreadPoolExecutor(3) as ex:
        for tgt, k, c in ex.map(run, jobs): tgt[k] = c
    for n, m in meta.items(): X[n].update(bus=m['bus'], group=m['group'], gain=m['gain'])
    V = {}
    for n in sorted(X):
        b, _, q = n.rpartition('_')
        if q.isdigit(): V.setdefault(b, []).append(n)
    V = {k: v for k, v in V.items() if len(v) > 1 and k not in ('choir', 'signal')}
    keep = {os.path.basename(j[1]) for j in jobs}
    for d in ('music', 'sfx'):
        for f in os.listdir(f'{A}/{d}'):
            if f not in keep: os.remove(f'{A}/{d}/{f}')
    json.dump(dict(bar=2.4, heartbeat=dict(lub=0, dub=.4, third=1.6, deep=2.0), music=M, sfx=dict(sorted(X.items())), variants=V), open(ROOT + '/src/audio/manifest.json', 'w'), indent=1)
    for d in ('music', 'sfx'): print(d, round(sum(os.path.getsize(f'{A}/{d}/{f}') for f in os.listdir(f'{A}/{d}')) / 1e6, 2), 'MB')
if __name__ == '__main__': main()
