"""Voice post-production: trim/pause clean-up, EQ, de-ess, compression, per-speaker treatment, -18 LUFS, Opus/WebM.
usage: post.py picks.json outdir      picks.json: {id: wavpath}"""
import json, os, subprocess, sys, zlib
import numpy as np, soundfile as sf, pyloudnorm as pyln
from scipy import signal as S
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ttstext import LINES
SR = 48000; ND = S.sosfilt
def bi(kind, f, g=0.0, q=0.707):  # RBJ biquads
    A = 10 ** (g / 40); w = 2 * np.pi * f / SR; al = np.sin(w) / (2 * q); c = np.cos(w); r = 2 * np.sqrt(A) * al
    if kind == 'pk': b = [1 + al * A, -2 * c, 1 - al * A]; a = [1 + al / A, -2 * c, 1 - al / A]
    if kind == 'ls': b = [A * ((A + 1) - (A - 1) * c + r), 2 * A * ((A - 1) - (A + 1) * c), A * ((A + 1) - (A - 1) * c - r)]; a = [(A + 1) + (A - 1) * c + r, -2 * ((A - 1) + (A + 1) * c), (A + 1) + (A - 1) * c - r]
    if kind == 'hs': b = [A * ((A + 1) + (A - 1) * c + r), -2 * A * ((A - 1) + (A + 1) * c), A * ((A + 1) + (A - 1) * c - r)]; a = [(A + 1) - (A - 1) * c + r, 2 * ((A - 1) - (A + 1) * c), (A + 1) - (A - 1) * c - r]
    return np.array([[*(np.array(b) / a[0]), *(np.array(a) / a[0])]])
hp = lambda f, n=2: S.butter(n, f, 'high', fs=SR, output='sos')
lp = lambda f, n=2: S.butter(n, f, 'low', fs=SR, output='sos')
db = lambda x: 10 ** (x / 20)
def chain(x, *sos):
    for s in sos: x = ND(s, x)
    return x
def env(x, at, rt):
    """peak-ish RMS follower with attack/release, computed at 1 kHz control rate"""
    H = 48; n = len(x) // H + 1; p = np.sqrt(np.mean(np.pad(x, (0, n * H - len(x))).reshape(n, H) ** 2, 1) + 1e-12); e = np.zeros(n); v = p[0]
    a, r = np.exp(-1 / (at * 1000)), np.exp(-1 / (rt * 1000))
    for i, q in enumerate(p): k = a if q > v else r; v = k * v + (1 - k) * q; e[i] = v
    return np.interp(np.arange(len(x)), np.arange(n) * H + H / 2, e)
def comp(x, thr, ratio, at=.006, rt=.12, knee=6):
    e = 20 * np.log10(env(x, at, rt) + 1e-9); o = e - thr
    g = np.where(o < -knee / 2, 0, np.where(o > knee / 2, o, (o + knee / 2) ** 2 / (2 * knee))) * (1 / ratio - 1)
    return x * db(g)
def deess(x, thr=-30, amt=.6):
    b = S.sosfiltfilt(S.butter(2, [5200, 10500], 'band', fs=SR, output='sos'), x)
    o = np.maximum(0, 20 * np.log10(env(b, .001, .04) + 1e-9) - thr); return x + b * (db(-np.minimum(o * amt, 9)) - 1)
def lufs(x): m = pyln.Meter(SR, block_size=min(.4, len(x) / SR * .9)); return m.integrated_loudness(x)
def norm(x, t=-18.0): return x * db(t - lufs(x))
def limit(x, c=db(-1.6)):
    pk = S.resample_poly(x, 2, 1); pk = np.maximum(np.abs(pk[::2]), np.abs(pk[1::2]))[:len(x)]
    from scipy.ndimage import maximum_filter1d, uniform_filter1d
    g = np.minimum(1, c / (maximum_filter1d(pk, 480) + 1e-9)); return x * uniform_filter1d(g, 240)
def cleanup(x, sr):
    if sr != SR: x = S.resample_poly(x, SR, sr)
    x = S.sosfiltfilt(hp(62), x); H = 480; n = len(x) // H; p = np.sqrt(np.mean(x[:n * H].reshape(n, H) ** 2, 1) + 1e-12); L = 20 * np.log10(p / np.percentile(p, 95))
    on = np.where(L > -34)[0]; a, b = max(0, on[0] - 5), min(n, on[-1] + 16); y = x[a * H:b * H].copy()
    # soft expander: keeps room/breath, pulls hiss between phrases down
    e = 20 * np.log10(env(y, .004, .09) / np.percentile(p, 95)); y *= db(-np.clip((-40 - e) * .6, 0, 14))
    # shorten overlong pauses (> .8 s) by cutting their middle
    on = L[a:b] > -34; segs = []; i = 0
    while i < len(on):
        j = i
        while j < len(on) and on[j] == on[i]: j += 1
        segs.append((on[i], i, j)); i = j
    out = []
    for k, (v, i, j) in enumerate(segs):
        s = y[i * H:j * H]
        if not v and 0 < k < len(segs) - 1 and j - i > 80:
            s0, s1 = s[:40 * H].copy(), s[-40 * H:].copy(); f = np.linspace(0, 1, 960); s0[-960:] *= 1 - f; s1[:960] *= f; s0[-960:] += s1[:960]; s = np.concatenate([s0, s1[960:]])
        out.append(s)
    y = np.concatenate(out); f = int(.008 * SR); y[:f] *= np.linspace(0, 1, f); f = int(.11 * SR); y[-f:] *= np.cos(np.linspace(0, np.pi / 2, f)) ** 2
    return norm(y, -20)
def noise(n, rng, *sos): w = chain(rng.standard_normal(n + 4800), *sos)[4800:]; return w / np.sqrt(np.mean(w ** 2))
def cabin_ir(rng):
    """near-field voice in a small, padded cabin: few early reflections 3-14 ms, RT60 ~ 0.14 s"""
    n = int(.16 * SR); t = np.arange(n) / SR; h = np.zeros(n)
    for ms, g in ((3.1, .34), (4.7, -.26), (6.9, .22), (9.2, .17), (13.6, -.12)): h[int(ms * 48)] += g
    d = rng.standard_normal(n) * np.exp(-6.9 * t / .14) * .035 * np.clip((t - .004) / .01, 0, 1); return chain(h + d, hp(220), lp(5200, 1))
def lot(x, rng, l):
    x = chain(x, hp(70), bi('ls', 170, 1.4), bi('pk', 330, -1.6, 1.0), bi('pk', 3300, 1.2, .8), bi('hs', 9500, 1.2)); x = deess(x, -33); x = comp(x, -24, 2.6)
    w = S.fftconvolve(x, cabin_ir(np.random.default_rng(7)))[:len(x) + 5000]; x = np.pad(x, (0, len(w) - len(x))); return x + w * db(-7)
FAR = {'m0': .1, 'm1': .15, 'm2': .28, 'm3': .4, 'm4': .68, 'm5': .72, 'm6': .8, 'm7': .84, 'm8': .95, 'm9': 1., 'm10': .55}
def falk(x, rng, l):
    d = FAR[l['id'].split('_')[0]]
    if l['id'] == 'm3_08': d = .55
    lo, hi = 250 + 70 * d, 3600 - 500 * d; x = comp(deess(x, -34), -26, 3.5, .004, .09); x = np.pad(x, (int(.13 * SR), int(.2 * SR)))
    x = chain(x, S.butter(4, [lo, hi], 'band', fs=SR, output='sos'), bi('pk', 1900, 3.0, .8)); x = norm(x, -20)
    k = 1.6 + .8 * d; x = np.tanh(x * k * 2.2) / (k * 2.2) * 1.15; x += .06 * chain(np.abs(x), S.butter(2, [500, 3000], 'band', fs=SR, output='sos')); x = ND(S.butter(3, [lo, hi], 'band', fs=SR, output='sos'), x)
    n = len(x); t = np.arange(n) / SR
    if d > .5:  # slow multipath shimmer + small fades, never deeper than -7 dB, never on phrase onsets
        dl = (.45 + .25 * np.sin(2 * np.pi * (.17 * t + rng.random()))) * 1e-3 * SR; x = x + .28 * (d - .4) * np.interp(np.arange(n) - dl, np.arange(n), x)
        g = np.ones(n); e = env(x, .003, .03); act = e > np.percentile(e, 75) * .35; T = .9
        while T < n / SR - .5:
            i = int(T * SR); w = int(rng.uniform(.03, .06) * SR)
            if act[i] and act[max(0, i - int(.12 * SR))]: g[i:i + w] = np.minimum(g[i:i + w], db(-rng.uniform(4, 7) * d)); T += rng.uniform(1.6, 3.4) / d
            else: T += .1
        from scipy.ndimage import uniform_filter1d
        x = x * uniform_filter1d(g, 240)
    s = np.sqrt(np.mean(x ** 2)); h = noise(n, rng, S.butter(2, [lo, hi], 'band', fs=SR, output='sos')); sw = 1 + .25 * np.sin(2 * np.pi * (.4 * t + rng.random())) * d
    x = x + h * sw * s * db(-36 + 8 * d); cl = np.zeros(n)  # carrier key-on / key-off transients
    for p in (0, n - int(.05 * SR)): c = rng.standard_normal(700) * np.exp(-np.arange(700) / 110); cl[p + 60:p + 760] += c
    x += ND(S.butter(2, [600, 2800], 'band', fs=SR, output='sos'), cl) * s * db(-6); f = int(.02 * SR); x[:f] *= np.linspace(0, 1, f); x[-f * 2:] *= np.linspace(1, 0, f * 2); return x
def johanna(x, rng, l):
    late = l['id'] != 'm5_14' and l['id'] != 'm5_15' and l['id'] != 'm5_16'
    x = comp(deess(x, -34), -25, 2.2, .01, .16); x = np.pad(x, (int(.35 * SR), int(.45 * SR))); n = len(x); t = np.arange(n) / SR
    dl = 40 + SR * (.0016 / (2 * np.pi * .7) * np.sin(2 * np.pi * (.7 * t + rng.random())) + .0005 / (2 * np.pi * 6.3) * np.sin(2 * np.pi * (6.3 * t + rng.random())))
    x = np.interp(np.arange(n) - dl, np.arange(n), x); hi = 9000 if late else 6800
    ir = np.zeros(int(.3 * SR)); tt = np.arange(len(ir)) / SR; ir = np.random.default_rng(3 + late).standard_normal(len(ir)) * np.exp(-6.9 * tt / (.28 if late else .36)) * np.clip((tt - .006) / .01, 0, 1); ir /= np.sqrt(np.sum(ir ** 2))
    x = x + S.fftconvolve(chain(x, hp(300), lp(4500)), ir)[:n] * db(-17 if late else -15)
    x = chain(x, hp(110 if late else 150), lp(hi, 3), bi('pk', 420, 1.2, .8), bi('pk', 2600, 1.8, .8)); x = norm(x, -20); x = np.tanh(x * 2.4) / 2.4; s = np.sqrt(np.mean(x ** 2))
    x += noise(n, rng, hp(900, 1), lp(7000)) * s * db(-39 if late else -36) + noise(n, rng, hp(60), lp(420, 1)) * s * db(-37)
    f = int(.16 * SR); x[:f] *= np.sin(np.linspace(0, np.pi / 2, f)); x[-f:] *= np.cos(np.linspace(0, np.pi / 2, f)); return x
def main():
    picks = json.load(open(sys.argv[1])); out = sys.argv[2]; os.makedirs(out, exist_ok=True); only = set(sys.argv[3:])
    ix = json.load(open(out + '/index.json')) if os.path.exists(out + '/index.json') else {}
    for l in LINES:
        i = l['id']
        if i not in picks or (only and i not in only): continue
        x, sr = sf.read(picks[i]); x = x if x.ndim == 1 else x[:, 0]; rng = np.random.default_rng(zlib.crc32(i.encode()))
        y = limit(norm({'lot': lot, 'falk': falk, 'johanna': johanna}[l['who']](cleanup(x, sr), rng, l))); y = limit(norm(y))
        q = subprocess.run(['ffmpeg', '-y', '-v', 'error', '-f', 'f32le', '-ar', '48000', '-ac', '1', '-i', '-', '-c:a', 'libopus', '-b:a', '56k', '-vbr', 'on', '-application', 'audio', '-fflags', '+bitexact', '-map_metadata', '-1', f'{out}/{i}.webm'], input=y.astype(np.float32).tobytes(), check=True)
        ix[i] = {'file': f'{i}.webm', 'duration': round(len(y) / SR, 3), 'who': l['who']}
    ix = {l['id']: ix[l['id']] for l in LINES if l['id'] in ix}
    json.dump(ix, open(out + '/index.json', 'w'), indent=0); print(len(ix), 'clips', round(sum(v['duration'] for v in ix.values())), 's', round(sum(os.path.getsize(f'{out}/{v["file"]}') for v in ix.values()) / 1e6, 2), 'MB')
if __name__ == '__main__': main()
