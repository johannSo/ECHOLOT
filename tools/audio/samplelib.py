"""Builds a tuned, trimmed sample index (npz cache) out of VSCO-2-CE, VCSL (both CC0) and Univ. of Iowa MIS.
Pitch class comes from the file name, octave by vote over the folder, fine tuning is measured."""
import os, re, sys, glob, json, numpy as np, soundfile as sf
from scipy.signal import resample_poly
SR = 48000
BASE = os.environ.get('MSFX', os.path.expanduser('~/.cache/echolot-audio'))
DL, CACHE = BASE + '/dl', BASE + '/cache'
os.makedirs(CACHE, exist_ok=True)
PC = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'B': 11}
hz = lambda m: 440 * 2 ** ((m - 69) / 12)

def load(p, sr=SR):
    x, r = sf.read(p, dtype='float32', always_2d=True)
    if x.shape[1] == 1: x = np.repeat(x, 2, 1)
    x = x[:, :2]
    if r != sr:
        from math import gcd
        g = gcd(int(r), sr); x = resample_poly(x, sr // g, int(r) // g, axis=0).astype('f4')
    return x - x.mean(0)

def env_db(m, hop=240):
    n = len(m) // hop
    return 20 * np.log10(np.sqrt((m[:n * hop].reshape(n, hop) ** 2).mean(1)) + 1e-9)

def harm_score(mag, df, f0s, nh=10):
    s = np.zeros(len(f0s))
    for h in range(1, nh + 1):
        s += np.interp(f0s * h, np.arange(len(mag)) * df, mag) / h ** .5
    return s

def spectrum(seg):
    n = 1 << 18; w = np.hanning(len(seg)); X = np.abs(np.fft.rfft(seg * w, n)); return X / (X.max() + 1e-12), SR / n

def measure(m, midi):
    """cents deviation from midi (+-70)"""
    X, df = spectrum(m); c = np.arange(-70, 71, 1.0); f = hz(midi) * 2 ** (c / 1200)
    nh = 6 if midi > 45 else 10
    s = harm_score(X, df, f, nh); return float(c[np.argmax(s)])

def octave_guess(m, pc):
    X, df = spectrum(m); X = np.sqrt(X); cands = [k for k in range(18, 110) if k % 12 == pc]
    out = {}
    for k in cands:
        f = hz(k) * 2 ** (np.arange(-40, 41, 4) / 1200)
        on = np.max(harm_score(X, df, f, 8)); half = np.max(harm_score(X, df, f * 1.5, 4)) * .7
        out[k] = on - half
    return out

def region(x, piano):
    m = np.abs(x).max(1); e = env_db(x.mean(1)); pk = e.max()
    on = int(np.argmax(e > pk - (30 if piano else 26))) * 240
    # refine backwards for soft attacks
    quiet = np.where(e > pk - (58 if piano else 44))[0]; end = (quiet[-1] + 1) * 240 if len(quiet) else len(x)
    pre = int(.004 * SR) if piano else int(.03 * SR)
    a = max(0, on - pre); y = x[a:end].copy()
    n = min(len(y), 96); y[:n] *= np.linspace(0, 1, n)[:, None]
    k = min(len(y), int(.03 * SR)); y[-k:] *= np.linspace(1, 0, k)[:, None]
    return y

NAME = re.compile(r'(?:^|[_\-\. ])([A-G])([#b]?)(-?\d)(?=[_\-\. ]|$)')
VEL = [(r'_v(?:l)?(\d)', int), (r'_(pp|mp|mf|ff|p|f)(?:_|\.)', lambda s: {'pp': 1, 'p': 1, 'mp': 2, 'mf': 2, 'f': 3, 'ff': 4}[s]), (r'dyn(\d)', int)]
def vel(n):
    for r, f in VEL:
        g = re.search(r, n)
        if g: return f(g.group(1))
    return 1

SETS = {  # id: (glob, plucked/struck?)
 'piano': ('vcsl/Chordophones/Zithers/Upright Piano, Knight/Sustains/*.wav', 1),
 'piano2': ('vsco/Keys/Upright Nr1/*.wav', 1),
 'grand': ('vcsl/Chordophones/Zithers/Grand Piano, Steinway B/Sus/*.wav', 1),
 'vln_sec': ('vsco/Strings/Violin Section/susVib/*.wav', 0),
 'vln_trem': ('vsco/Strings/Violin Section/Trem/*.wav', 0),
 'vla_sec': ('vsco/Strings/Viola Section/susvib/*.wav', 0),
 'vla_trem': ('vsco/Strings/Viola Section/trem/*.wav', 0),
 'vc_sec': ('vsco/Strings/Cello Section/susvib/*.wav', 0),
 'vc_trem': ('vsco/Strings/Cello Section/trem/*.wav', 0),
 'vc_pizz': ('vsco/Strings/Cello Section/pizzT/*.wav', 1),
 'cb': ('vsco/Strings/Solo Contrabass/SusVib/*.wav', 0),
 'cb_nv': ('vsco/Strings/Solo Contrabass/SusNV/*.wav', 0),
 'cb_pizz': ('vsco/Strings/Solo Contrabass/Pizz/*.wav', 1),
 'violin': ('vsco/Strings/Solo Violin/Arco Vib/*.wav', 0),
 'horn': ('vsco/Brass/F Horn/sus/*.wav', 0),
 'horn_mute': ('vsco/Brass/F Horn/mute/*.wav', 0),
 'tbn': ('vsco/Brass/Tenor Trombone/sus/*.wav', 0),
 'tuba': ('vsco/Brass/Tuba/sus/*.wav', 0),
 'clar': ('vsco/Woodwinds/Clarinet/susLong/*.wav', 0),
 'flute': ('vsco/Woodwinds/Flute/susNV/*.wav', 0),
 'bassoon': ('vsco/Woodwinds/Bassoon/sus/*.wav', 0),
 'harp': ('vcsl/Chordophones/Composite Chordophones/Concert Harp/*.wav', 1),
 'psaltery': ('vcsl/Chordophones/Zithers/Psaltery, Bowed and Plucked/LongBow/*.wav', 0),
 'vibes': ('vcsl/Idiophones/Struck Idiophones/Vibraphone/Soft Mallets/*.wav', 1),
 'vibes_bow': ('vcsl/Idiophones/Struck Idiophones/Vibraphone/Bowed/*.wav', 0),
 'chimes': ('vcsl/Idiophones/Struck Idiophones/Hand Chimes/*.wav', 1),
 'glass': ('vcsl/Idiophones/Friction Idiophones/Wine Glasses/Sustains/Slow/*.wav', 0),
 'organ': ('vcsl/Aerophones/Edge-blown Aerophones/Pipe Organ/Quiet/*.wav', 0),
 'organ_ped': ('vcsl/Aerophones/Edge-blown Aerophones/Pipe Organ/Quiet Pedal/*.wav', 0),
 'ren_organ': ("vcsl/Aerophones/Edge-blown Aerophones/Renaissance Organ/8'/*.wav", 0),
 'recorder': ('vcsl/Aerophones/Edge-blown Aerophones/Baroque Bass Recorder/Sustain/*.wav', 0),
 'recorder_t': ('vcsl/Aerophones/Edge-blown Aerophones/Baroque Tenor Recorder/Sustain/*.wav', 0),
 'didge': ('vcsl/Aerophones/Lip Aerophones/Didgeridoo/*.wav', 0),
}

def build(sid):
    pat, plucked = SETS[sid]; files = sorted(glob.glob(os.path.join(DL, pat).replace('[', '[[]')))
    items = []; votes = {}
    for f in files:
        n = os.path.basename(f)[:-4]; g = list(NAME.finditer(n))
        x = region(load(f), plucked); mono = x.mean(1)
        if len(x) < SR * .25: continue
        seg = mono[int(.12 * SR):int(.12 * SR) + int(1.6 * SR)]
        if len(seg) < SR * .15: seg = mono
        if g:
            L, a, o = g[-1].groups(); pc = (PC[L] + {'#': 1, 'b': -1, '': 0}[a]) % 12; nom = 12 * (int(o) + 1) + PC[L] + {'#': 1, 'b': -1, '': 0}[a]
            sc = octave_guess(seg, pc)
            for off in (-24, -12, 0, 12, 24): votes[off] = votes.get(off, 0) + sc.get(nom + off, -1)
        else: nom = None
        items.append([n, nom, x, seg])
    off = max(votes, key=votes.get) if votes else 0
    out = {}; meta = []
    for i, (n, nom, x, seg) in enumerate(items):
        if nom is None:  # unpitched name: detect freely
            best = max(((s, k) for pc in range(12) for k, s in octave_guess(seg, pc).items())); midi = best[1]
        else: midi = nom + off
        c = measure(seg, midi); e = env_db(x.mean(1)); a, b = int(.15 * len(e)), int(.75 * len(e))
        lev = float(np.sqrt((x[int(.05 * SR):int((.05 + (.5 if plucked else 2.)) * SR)] ** 2).mean()))
        meta.append(dict(k=f's{i}', name=n, midi=midi, cents=c, vel=vel(n), dur=len(x) / SR, rms=20 * np.log10(lev + 1e-9), var=float(np.std(e[a:b])) if b > a else 0))
        out[f's{i}'] = x.astype('f2') if 0 else x
    np.savez(f'{CACHE}/{sid}.npz', **out); json.dump(dict(offset=off, plucked=plucked, zones=meta), open(f'{CACHE}/{sid}.json', 'w'), indent=0)
    return off, meta

def build_iowa_cello():
    out = {}; meta = []; i = 0
    for f in sorted(glob.glob(DL + '/iowa/cello/*.aif')):
        p = os.path.basename(f).split('.'); dyn, string, rng = p[2], p[3], p[4]
        g = re.match(r'([A-G]b?)(\d)([A-G]b?)(\d)', rng)
        nn = lambda s, o: 12 * (int(o) + 1) + PC[s[0]] - (1 if s.endswith('b') else 0)
        lo, hi = nn(g[1], g[2]), nn(g[3], g[4]); x = load(f); e = env_db(x.mean(1), 480)
        th = e.max() - 38; on = e > th
        # close gaps < .15 s
        idx = np.flatnonzero(np.diff(np.r_[0, on.astype(int), 0])); segs = idx.reshape(-1, 2).tolist(); mer = []
        for a, b in segs:
            if mer and a - mer[-1][1] < 15: mer[-1][1] = b
            else: mer.append([a, b])
        want = hi - lo + 1; mer = [s for s in mer if s[1] - s[0] > 80]
        while len(mer) > want: mer.pop(int(np.argmin([(s[1] - s[0]) * (1 + max(0, e[s[0]:s[1]].max() - e.max() + 30) / 10) for s in mer])))
        seqok = len(mer) == want
        # assign pitch by detection within range
        for q, (a, b) in enumerate(mer):
            y = x[max(0, a * 480 - 1200):b * 480 + 1200]; seg = y.mean(1)[int(.3 * SR):int(2.3 * SR)]
            if len(seg) < 8000: continue
            sc = {}
            for pc in range(12): sc.update({k: v for k, v in octave_guess(seg, pc).items() if lo - 1 <= k <= hi + 1})
            midi = max(sc, key=sc.get)
            if seqok and midi != lo + q: print('   override', midi, '->', lo + q); midi = lo + q
            c = measure(seg, midi); y = region(y, 0); ee = env_db(y.mean(1))
            meta.append(dict(k=f's{i}', name=f'{dyn}.{string}', midi=midi, cents=c, vel={'pp': 1, 'mf': 2, 'ff': 3}[dyn], string=string, dur=len(y) / SR,
                             rms=20 * np.log10(np.sqrt((y[9600:96000] ** 2).mean()) + 1e-9), var=float(np.std(ee[int(.15 * len(ee)):int(.75 * len(ee))]))))
            out[f's{i}'] = y; i += 1
        print(rng, dyn, string, 'expected', hi - lo + 1, 'found', len(mer), [m['midi'] for m in meta[-len(mer):]])
    np.savez(f'{CACHE}/cello.npz', **out); json.dump(dict(offset=0, plucked=0, zones=meta), open(f'{CACHE}/cello.json', 'w'), indent=0, default=float)

if __name__ == '__main__':
    ids = sys.argv[1:] or list(SETS) + ['cello']
    for s in ids:
        if s == 'cello': build_iowa_cello(); continue
        off, m = build(s); c = [z['cents'] for z in m]
        print(f"{s:10s} n={len(m):3d} oct={off:+d} midi {min(z['midi'] for z in m)}-{max(z['midi'] for z in m)} vel {sorted({z['vel'] for z in m})} cents {np.median(c):+.0f} [{min(c):+.0f},{max(c):+.0f}] dur {np.median([z['dur'] for z in m]):.1f}s rms {np.median([z['rms'] for z in m]):.0f}", flush=True)
