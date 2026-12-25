"""All sound effects: CC0 recordings (see sources.py) reshaped by physics (hull / suit / thin air / dense air / water transfer
functions) and layered with synthesis. Output: float wav + sfx.json (loop flag, bus, target level)."""
import sys, os, glob, json, zlib, numpy as np
from scipy import signal as S
from engine import SR, db, lows_mono, lufs, truepeak, limit, conv_circ, fftfilt_circ, eq, ir, make_ir, cubic, stretch, write, BASE, load, hz, midi
from synth import *
RAW, OUT, META = BASE + '/raw/', BASE + '/sfx', {}
_c, SRC = {}, set()
def dehum(x):
    """notch mains hum (50/60 Hz comb) where a narrow line really sticks out of the archive recording"""
    f, P = S.welch(x.mean(1), SR, nperseg=32768); P = 10 * np.log10(P + 1e-14)
    for f0 in (50, 60):
        for k in range(1, 9):
            i = int(round(f0 * k * 32768 / SR)); pk_ = P[i - 1:i + 2].max(); fl = np.median(np.concatenate([P[i - 14:i - 4], P[i + 5:i + 15]])) if i > 14 else P[i + 5:i + 20].mean()
            if pk_ - fl > 9: b, a = S.iirnotch(f0 * k, 25, SR); x = S.filtfilt(b, a, x, axis=0).astype('f4')
    return x
def damp(x, tau): return x * np.exp(-np.arange(len(x)) / SR / tau)[:, None].astype('f4')
def trim(x, thr=-13):
    e = np.sqrt(S.fftconvolve((x ** 2).mean(1), np.ones(2400) / 2400, 'same').clip(0)); i = int(np.argmax(e > e.max() * db(thr))); return x[max(0, i - 1200):]
def raw(key, a=0, d=None, ch=2):
    SRC.add(os.path.basename([p for p in sorted(glob.glob(RAW + '*')) if key in p][0]))
    if key not in _c:
        g = [p for p in sorted(glob.glob(RAW + '*')) if key in p]; assert g, key; _c.clear(); _c[key] = dehum(load(g[0]))
    x = _c[key]; x = x[int(a * SR):int((a + d) * SR) if d else None].copy(); return x if ch == 2 else x.mean(1)
def evenc(x, win=1.2, amt=.9):
    k = int(win * SR * 2); n = len(x); i = np.arange(-k, n + k) % n; return even(x[i], win, amt)[k:-k]
def rate(x, r):
    if x.ndim == 1: x = st(x)
    p = np.arange(1, (len(x) - 4) / r) * r; y = x
    if r > 1.3: y = sos(x, 'low', SR / 2 / r * .9, 4).astype('f4')
    return cubic(y.astype('f4'), p, np.zeros((len(p), 2), 'f4'))
def flt(x, *b):   # zero phase, zero padded
    n = len(x); y = np.pad(x, ((0, 4800), (0, 0))) if x.ndim == 2 else np.pad(x, (0, 4800)); return fftfilt_circ(y.astype('f4'), eq(*b))[:n]
def rms(x): return np.sqrt((x ** 2).mean()) + 1e-12
def nz(x, l=-20): return x / rms(x) * db(l)
def pk(x, l=-1): return x / (np.abs(x).max() + 1e-12) * db(l)
def fade(x, a=.004, b=.05):
    x = x.copy(); i, j = max(2, int(a * SR)), max(2, int(b * SR)); w = lambda n: (np.sin(np.linspace(0, np.pi / 2, n)) ** 2)[:, None] if x.ndim == 2 else np.sin(np.linspace(0, np.pi / 2, n)) ** 2
    x[:i] *= w(i); x[-j:] *= w(j)[::-1]; return x
def place(n, *ev):
    y = np.zeros((int(n * SR), 2), 'f4')
    for t, x, g in ev:
        x = st(x) if x.ndim == 1 else x; i = int(t * SR); k = min(len(x), len(y) - i)
        if k > 0: y[i:i + k] += (x[:k] * g).astype('f4')
    return y
def loopify(x, d, f=1.5):
    """equal power wrap: last f seconds are crossfaded into the head"""
    n, k = int(d * SR), int(f * SR); x = x if x.ndim == 2 else st(x)
    while len(x) < n + k: x = np.concatenate([x[:-k], x[-k:] * np.cos(np.linspace(0, np.pi / 2, k))[:, None] + x[:k] * np.sin(np.linspace(0, np.pi / 2, k))[:, None], x[k:]])
    y = x[:n].copy(); w = np.linspace(0, np.pi / 2, k)[:, None]; y[:k] = y[:k] * np.sin(w) + x[n:n + k] * np.cos(w); return y.astype('f4')
def decor(x, seed=1, amt=.6, t=.018):
    """mono archive recordings -> believable width"""
    r = R(seed); n = int(t * SR); out = []
    for c in range(2): h = r.standard_normal(n) * np.exp(-np.arange(n) / n * 4); h[0] += 3 / amt; out.append(S.fftconvolve(x.mean(1), h / np.sqrt((h ** 2).sum()))[:len(x)])
    return np.stack(out, 1).astype('f4')
def even(x, win=.4, amt=.8):
    """flatten long term level of archive loops"""
    m = np.sqrt(S.fftconvolve((x ** 2).mean(1), np.hanning(int(win * SR)) / np.hanning(int(win * SR)).sum(), 'same').clip(1e-12)); return (x * ((np.median(m) / m) ** amt)[:, None]).astype('f4')
def verb(x, name='room', wet=-12, tail=.6):
    y = np.pad(st(x), ((0, int(tail * SR)), (0, 0))); return (y + conv_circ(np.pad(y, ((0, SR), (0, 0))), ir(name))[:len(y)] * db(wet)).astype('f4')
def modal(d, modes, seed=0, exc=.002):
    t = T(d); r = R(seed); y = sum(a * np.sin(2 * np.pi * f * (1 + r.normal(0, .004)) * t + r.uniform(0, 6)) * np.exp(-t / tau) for f, a, tau in modes); e = noise(d, seed) * np.exp(-t / exc) * .5; return y * np.minimum(1, t / .0008) + e
def sdt(name): return zlib.crc32(name.encode())
def out(name, x, bus, group, loop=False, lu=None, peak=None, mono=False, br=None, gain=1.):
    """one-shots are peak- or loudness-aligned, loops loudness aligned"""
    x = x if x.ndim == 2 else st(x); x = x - x.mean(0) if not loop else lows_mono(fftfilt_circ(x, eq(('hp', 22, 2))), 110, 1.)
    if mono: x = np.repeat(x.mean(1, keepdims=True), 2, 1)
    if lu is not None:
        l = lufs(np.concatenate([x] * max(1, int(np.ceil(1.2 * SR / len(x)))))); x = x * db(lu - l)
    if peak is not None: x = pk(x, peak)
    x = limit(x.astype('f4'), -2., loop=loop and len(x) > SR); write(f'{OUT}/{name}.wav', x[:, :1] if mono else x)
    META[name] = dict(bus=bus, group=group, loop=bool(loop), ch=1 if mono else 2, br=br or (40 if mono else 64), gain=gain, fn=CUR[0]); print(f'{name:22s} {len(x) / SR:6.2f}s lufs {lufs(np.concatenate([x] * max(1, int(np.ceil(1.2 * SR / len(x)))))):6.1f} tp {truepeak(x):5.1f}', flush=True)
def onsets(x, thr=10, gap=.28, pre=.012, length=.42, n=5, seed=0, rank='clean'):
    """isolated transients of a recording, sorted by crest over the local floor"""
    h = 240; m = x.mean(1); e = 20 * np.log10(np.sqrt((m[:len(m) // h * h].reshape(-1, h) ** 2).mean(1)) + 1e-7); fl = S.medfilt(e, 151); p, q = S.find_peaks(e, height=np.median(e) + thr, distance=int(gap * SR / h), prominence=thr * .8); c = []
    for i in p:
        a = i
        while a > 1 and i - a < 24 and e[a] > e[i] - 22: a -= 1
        s = max(0, a * h - int(pre * SR)); y = x[s:s + int(length * SR)]
        if len(y) < length * SR: continue
        c.append((-(e[i] - e[max(0, a - 6):a + 1].mean()) + .5 * abs(e[i] - np.median(e[p])), fade(y, .006, length * .45)))
    c.sort(key=lambda q: q[0]); return [y for _, y in c[:n]]

G, CUR = {}, ['']
def sfx(f): G[f.__name__] = f; return f

@sfx
def engines():
    n = 10.
    a = nz(flt(even(decor(raw('G10-08', 20, 14))), ('lp', 520, 2), ('hp', 40, 2)), -22); b = nz(flt(even(decor(rate(raw('G43-15', 30, 16), .8), 2), .8, 1.), ('lp', 230, 2)), -18)
    c = nz(sos(noise(14, 3, 1.4, 2), 'band', [28, 85]) * (1 + .35 * lfo(14 * SR, 1.3, 2))[:, None], -17); t = T(14); w = sum(g * np.sin(2 * np.pi * f * t * (1 + .0008 * np.sin(t * 2.2)) + p) for f, g, p in ((368, 1, 0), (736, .35, 1), (1104, .25, 2), (371.3, .6, 3)))
    k = noise(14, 9); k = sos(np.sign(k) * np.maximum(0, np.abs(k) - 3.1), 'band', [60, 420]); m = min(map(len, (a, b, c)))
    x = a[:m] + b[:m] + c[:m] + nz(st(k), -33)[:m] + nz(st(w), -45)[:m]; out('engine_main_loop', loopify(np.tanh(x * 1.5), n), 'structure', 'ship', True, lu=-20, br=80)
    a = nz(flt(even(decor(raw('G10-06', 10, 12), 4)), ('lp', 1300, 1), ('hp', 70, 2)), -22); t = T(12); th = nz(st((np.sin(2 * np.pi * 62 * t) + np.sin(2 * np.pi * 65.1 * t + 1) + .5 * np.sin(2 * np.pi * 124.7 * t)) * (1 + .2 * lfo(len(t), 3, 5))), -24); c = nz(sos(noise(12, 5, 1, 2), 'band', [90, 340]), -23)
    m = min(len(a), len(th)); out('engine_lift_loop', loopify(a[:m] + th[:m] + c[:m], 8, 1.4), 'structure', 'ship', True, lu=-22, br=72)
    a = nz(even(decor(raw('G43-15', 34, 14), 5), .8, .9), -17); b = nz(flt(even(decor(raw('G08-26', 20, 14), 6)), ('hp', 120, 1), ('lp', 5000, 1)), -24)
    r = R(4); cr = np.zeros(14 * SR); i = r.integers(0, len(cr) - 600, 900); cr[i] = r.exponential(1, 900); cr = S.lfilter([1], [1, -.86], cr) - S.lfilter([1], [1, -.97], cr) * .1; cr = nz(decor(st(sos(cr, 'band', [180, 5200])), 8), -27); m = min(map(len, (a, b, cr)))
    out('engine_atmo_loop', loopify(np.tanh(1.3 * (a[:m] + b[:m] + cr[:m])), 10), 'air', 'ship', True, lu=-19, br=80)
@sfx
def rcs():
    src = ['extinguisher_CS', 'extinguisher;_long', 'extinguisher_blasts', 'extinguisher_CS']; clk = onsets(raw('MECHClik'), 14, .3, length=.12, n=6)
    for i, (s, d) in enumerate(zip(src, (.13, .2, .1, .16))):
        x = raw(s); e = np.convolve(np.abs(x).mean(1), np.ones(4800) / 4800, 'same'); p = int(np.argmax(e)); p = min(p, len(x) - int(.6 * SR)); h = x[p:p + int(.6 * SR)]; t = np.arange(len(h)) / SR; g = np.minimum(1, t / .006) * np.where(t < d, 1, np.exp(-(t - d) / .035))
        h = nz(flt(h * g[:, None].astype('f4'), ('lp', 1500, 1), ('hp', 90, 1), ('pk', 240 + 40 * i, 6, 1.5)), -24); th = st(sos(noise(.6, 40 + i), 'low', 160) * np.exp(-T(.6) / .05) * .5 + np.sin(2 * np.pi * (74 + 6 * i) * T(.6)) * np.exp(-T(.6) / .06)) * .35
        c1 = flt(clk[i % len(clk)], ('lp', 2600, 1)); out(f'rcs_{i + 1}', fade(verb(place(.6, (0, c1, .25 / np.abs(c1).max()), (.006, h, 1), (.008, th, .55), (d + .012, c1, .14 / np.abs(c1).max())), 'room', -16, .25), .001, .12), 'structure', 'ship', peak=-5, mono=True)
@sfx
def cabin():
    t = T(20); tu = nz(stretch(raw('MOTRTurb'), int(20 * SR), .3, 3), -30); h = sum(g * np.sin(2 * np.pi * f * t + p) * (1 + .3 * np.sin(2 * np.pi * b * t + p)) for f, g, b, p in ((55, 1, .1, 0), (55.35, .8, .15, 1), (82.5, .5, .2, 2), (110.2, .45, .1, 3), (165, .2, .25, 4), (220.5, .1, .3, 5)))
    s = nz(sos(noise(20, 11, 1.3, 2), 'band', [38, 240]), -26); air_ = nz(sos(noise(20, 12, .8, 2), 'band', [400, 2600]) * (1 + .25 * lfo(20 * SR, .2, 4))[:, None], -40)
    out('cruise_loop', loopify(flt(tu, ('lp', 900, 1), ('hp', 60, 1)) + nz(st(h), -22) + s + air_, 16, 3), 'structure', 'ship', True, lu=-24, br=72)
    v = nz(stretch(raw('ventilation'), int(19 * SR), 2.6, 3), -28); f = nz(flt(even(decor(raw('exhaust_fan', 1, 21), 4)), ('lp', 420, 2)), -30); L = min(len(v), len(f)); hm = sum(g * np.sin(2 * np.pi * q * T(L / SR + .1)[:L]) for q, g in ((100, 1), (200, .4), (300, .15)))
    out('cabin_loop', loopify(flt(v[:L], ('lp', 5000, 1), ('hp', 70, 1)) + f[:L] + nz(st(hm), -46), 15, 2.5), 'cabin', 'ship', True, lu=-30, br=64)
    t = T(12); hm = sum(np.sin(2 * np.pi * 400 * k * t + k * k) * a * (1 + .1 * lfo(len(t), .4, k)) for k, a in ((1, 1), (2, .35), (3, .45), (5, .2), (7, .1))); inv = np.sin(2 * np.pi * 2390 * t + 1.5 * np.sin(2 * np.pi * .31 * t)) * .1
    fan = nz(sos(noise(12, 13, .5, 2), 'band', [700, 4200]), -36); tk = np.zeros((len(t), 2), 'f4'); r = R(3)
    for i in range(9): c = modal(.05, ((r.uniform(1800, 3200), .6, .004), (r.uniform(4200, 6000), .3, .002)), i, .0008); a = int(r.uniform(0, 11.9) * SR); tk[a:a + len(c)] += st(c)[:len(tk) - a] * r.uniform(.01, .03)
    out('avionics_loop', loopify(nz(st(hm + inv), -42) + fan + tk * .5, 10, 1.5), 'cabin', 'ship', True, lu=-36, mono=True)
@sfx
def switches():
    k = onsets(raw('MECHClik'), 12, .25, length=.16, n=8); l = onsets(raw('MECHSwtch'), 12, .3, length=.2, n=4)
    for i, x in enumerate((k[1], l[0], k[3], l[1])): body = st(modal(.2, ((210 + 25 * i, .5, .012), (540 + 60 * i, .35, .008), (1900 + 210 * i, .15, .003)), i)); x = pk(x, -6); out(f'switch_{i + 1}', fade(verb(place(.2, (0, x, .8), (.001, body, .25)), 'room', -20, .15), .001, .1), 'cabin', 'ui', peak=-8, mono=True)
    c = onsets(raw('MECHLock'), 12, .3, length=.35, n=4); y = onsets(raw('Metal_Thump'), 10, .3, length=.6, n=2)
    out('core_pull', fade(place(1.5, (0, pk(c[0], -8), 1), (.18, flt(pk(c[1], -6), ('lp', 3000, 1)), .9), (.5, flt(pk(rate(raw('Valve_Squeaks', .5, .8), .7), -14), ('lp', 1800, 1)), .4), (.95, flt(pk(damp(y[0], .05), -5), ('lp', 1500, 1)), .8), (.95, st(modal(.4, ((92, .8, .05), (231, .4, .035), (517, .2, .02)), 5)), .35)), .001, .3), 'suit', 'foot', peak=-6, mono=True)
@sfx
def gear():
    mo = even(decor(raw('Intex', 6, 6), 2), .3, .9); hs = raw('R28-37', 4, 5); lk = onsets(raw('R15-07'), 12, .3, length=.7, n=4); th = onsets(raw('Metal_Thump'), 10, .3, length=.7, n=2); cr = raw('R16-30', 1, 3)
    for nm, up in (('gear_extend', 0), ('gear_retract', 1)):
        d = 4.4; m = mo[:int(3.1 * SR)]; t = np.arange(len(m)) / SR; r_ = (.42 + .10 * np.minimum(1, t / .5) - .06 * (t > 2.5) * (t - 2.5) / .6) * (1.12 if up else 1); p = np.cumsum(r_) + 1; m = cubic(m, p[p < len(m) - 4], np.zeros((int((p < len(m) - 4).sum()), 2), 'f4')); m = np.concatenate([m, m[::-1]])[:int(3.0 * SR)]
        m = fade(nz(flt(m, ('lp', 900, 1), ('hp', 70, 2), ('pk', 210, 5, 1.6)), -22), .15, .25); h = fade(nz(flt(rate(hs, .7)[:int(3 * SR)], ('lp', 1100, 1)), -33), .3, .5)
        T1, T2 = (flt(rate(lk[0], .55), ('lp', 1300, 1)), flt(damp(rate(th[0], .5), .09), ('lp', 700, 1))); hit_ = st(np.sin(2 * np.pi * 58 * T(.5)) * np.exp(-T(.5) / .07))
        c = fade(nz(flt(rate(cr, .45)[:int(2.4 * SR)], ('lp', 700, 1)), -34), .2, .6)
        ev = [(0, pk(T1, -9), .7), (.05, hit_, .25), (.2, m, 1), (.2, h, 1), (.6, c, 1), (3.15, pk(T2, -3), 1), (3.15, hit_, .75), (3.38, pk(T1, -10), .6)]; 
        if up: ev += [(3.6, pk(T2, -9), .7)]
        out(nm, fade(verb(place(d, *ev), 'room', -14, .4), .002, .5), 'structure', 'ship', peak=-4)
@sfx
def impacts():
    th = onsets(raw('Metal_Thump'), 10, .3, length=.8, n=2); tub = onsets(raw('Giant_Tub'), 10, .4, length=1., n=3); cr = raw('G27-11', 12, 2.5); hs = raw('R28-37', 2, 3); t = T(1.4)
    bd = perc('bassdrum_hit_f.wav'); lo = st(np.sin(2 * np.pi * np.cumsum(38 + 50 * np.exp(-t / .04)) / SR) * np.exp(-t / .22)); reg = flt(raw('G43-03', 8, 2.2), ('lp', 700, 1))
    out('touchdown', fade(verb(place(3., (0, pk(flt(bd, ('lp', 500, 1)), -3), .8), (0, lo, .7), (.01, pk(flt(rate(tub[0], .6), ('lp', 900, 1)), -5), .5), (.07, pk(flt(damp(rate(th[0], .5), .1), ('lp', 800, 1)), -8), .6), (.15, fade(pk(flt(rate(cr, .7), ('lp', 800, 1)), -16), .1, .8), 1), (.05, fade(pk(reg, -16), .02, 1.2), 1), (.3, fade(pk(flt(hs, ('lp', 900, 1)), -24), .1, 1.5), 1)), 'room', -13, .4), .001, .9), 'structure', 'ship', peak=-2)
    src = [('R26-05', 6, 4, .5), ('G27-11', 20, 3.5, .55), ('R16-30', 1.5, 3, .32), ('R29-47', 14, 4, .45)]
    for i, (k, a, d, r_) in enumerate(src):
        x = raw(k); e = np.convolve(np.abs(x).mean(1), np.ones(SR) / SR, 'same'); q = int(np.argmax(e[SR * 2:-SR * 4])) + SR * 2 - int(d * SR * .4); y = flt(trim(rate(x[q:q + int(d * SR * 1.2)], r_)), ('lp', 650, 1), ('hp', 45, 2), ('pk', 160, 4, 1.4)); out(f'creak_{i + 1}', fade(verb(y[:int(4.5 * SR)], 'room', -10, .5), .25, 1.4), 'structure', 'ship', peak=-9)
    out('dock_clunk', fade(verb(place(1.4, (0, pk(flt(rate(tub[1 % len(tub)], .7), ('lp', 1000, 1)), -3), .8), (.12, pk(flt(damp(rate(th[-1], .6), .09), ('lp', 1200, 1)), -7), .7), (0, lo, .3)), 'room', -13, .4), .001, .5), 'structure', 'ship', peak=-4, mono=True)
@sfx
def winds():
    def W(k, a, d, r_, *f, s=1, ev=.7): return nz(flt(even(decor(rate(raw(k, a, d * r_ + .5), r_), s, .9), 2.0, ev), *f), -22)
    a = W('G56-23', 5, 16, 1, ('lp', 2600, 1), s=3); b = W('G43-11', 12, 16, 1, ('lp', 160, 2), s=4); c = W('G43-15', 30, 16, .7, ('lp', 700, 1), s=5); m = min(map(len, (a, b, c))); fl = (1 + .4 * lfo(m, 5.5, 3) + .3 * lfo(m, .5, 5))[:, None]
    out('entry_loop', loopify(np.tanh(1.6 * (a[:m] * .7 + b[:m] * 1.1 + c[:m] * 1.2 * fl)), 12, 2.5), 'air', 'ship', True, lu=-18, br=80)
    x = W('G56-29', 1, 27, 1, ('hp', 260, 2), ('lp', 1500, 2), s=6, ev=.5); d = nz(flt(raw('G56-22', 8, 27), ('hp', 1500, 2), ('lp', 4200, 1)), -40); d = decor(d, 9); m = min(len(x), len(d)); out('wind_mars_loop', loopify(x[:m] + d[:m] * (1 + .7 * lfo(m, .15, 7))[:, None], 22, 4), 'air', 'env', True, lu=-31, br=56)
    x = W('G55-10', 8, 26, .6, ('lp', 420, 1), ('hp', 40, 2), s=7, ev=.6); l = nz(sos(noise(26, 14, 1.6, 2), 'band', [30, 130]) * (1 + .5 * lfo(26 * SR, .12, 8))[:, None], -23); m = min(len(x), len(l)); out('wind_titan_loop', loopify(x[:m] + l[:m], 22, 4), 'air', 'env', True, lu=-27, br=64)
    x = W('G56-28', 3, 26, .75, ('lp', 900, 1), ('hp', 50, 2), s=8); y = W('G56-25', 8, 26, .8, ('lp', 600, 1), s=9); m = min(len(x), len(y)); out('wind_venus_loop', loopify(x[:m] * .7 + y[:m], 20, 4), 'air', 'env', True, lu=-24, br=64)
    x = W('R27-28', 5, 26, .55, ('lp', 700, 1), ('hp', 35, 2), s=10); y = W('G43-09', 30, 26, .7, ('lp', 200, 2), s=11); z = W('G55-13', 10, 26, .8, ('lp', 2200, 1), ('hp', 200, 1), s=12); m = min(map(len, (x, y, z))); out('wind_jupiter_loop', loopify(x[:m] + y[:m] * .9 + z[:m] * .35, 22, 4), 'air', 'env', True, lu=-22, br=72)
@sfx
def airlock():
    hiss = raw('R17-35', 1, 9); hiss = np.concatenate([hiss, hiss[::-1]])[:int(9 * SR)]; lk = onsets(raw('MECHLock'), 12, .3, length=.4, n=4); cl = onsets(raw('R15-07'), 12, .3, length=.8, n=4); pump = even(raw('Maintenance_Free', 2, 8), .3, .9); r = R(2)
    def tv(x, fc):  # time varying lowpass by 24 crossfaded bands
        n = len(x); y = np.zeros_like(x); K = 14; F_ = np.geomspace(120, 9000, K); idx = np.interp(np.log(fc), np.log(F_), np.arange(K))
        for k in range(K): w = np.clip(1 - np.abs(idx - k), 0, 1); y += flt(x, ('lp', F_[k], 2)) * w[:, None].astype('f4')
        return y
    n = int(8 * SR); t = np.arange(n) / SR; p_ = np.exp(-np.maximum(0, t - .8) / 1.7); h = nz(decor(hiss[:n], 3), -20); on = np.clip((t - .7) / .15, 0, 1); y = tv(h, 200 + 7000 * p_) * (p_ ** .8 * on)[:, None].astype('f4'); pm = nz(decor(pump[:n], 4), -30) * (np.clip((t - .9) / .4, 0, 1) * (.15 + .85 * p_) * np.clip((7.2 - t) / .4, 0, 1))[:, None].astype('f4'); pm = tv(pm, 180 + 1500 * p_)
    ck = flt(rate(cl[0], .8), ('lp', 2400, 1)); low = st(np.sin(2 * np.pi * 52 * T(.6)) * np.exp(-T(.6) / .09))
    out('airlock_out', fade(place(8.6, (0, y + pm, 1), (.25, pk(lk[0], -8), .7), (.55, pk(ck, -6), .6), (.55, low, .25), (7.4, pk(flt(ck, ('lp', 320, 2)), -6), .6), (7.4, low, .35)), .002, .5), 'suit', 'foot', lu=-22)
    p2 = 1 - np.exp(-np.maximum(0, t - .8) / 1.5); e2 = (np.clip((t - .75) / .2, 0, 1) * np.exp(-np.maximum(0, t - 2.0) / 1.6)); y = tv(h, 180 + 7500 * p2) * (e2 * (.2 + .8 * p2))[:, None].astype('f4')
    out('airlock_in', fade(place(8.0, (0, y, 1), (.2, pk(flt(ck, ('lp', 350, 2)), -6), .7), (.2, low, .4), (6.4, pk(lk[1], -7), .7), (6.75, pk(ck, -6), .7), (6.75, low, .25)), .002, .6), 'suit', 'foot', lu=-22)
    sq = flt(rate(raw('G27-03', 10, 1.6), .6), ('lp', 1500, 1), ('hp', 110, 4)); out('hatch', fade(verb(place(2.6, (0, pk(lk[2 % len(lk)], -8), .7), (.15, fade(pk(sq, -14), .1, .5), 1), (1.35, pk(rate(cl[1], .6), -5), .8), (1.35, low, .5), (1.6, pk(lk[3 % len(lk)], -10), .6)), 'room', -12, .5), .002, .6), 'cabin', 'ship', peak=-4)
@sfx
def suit():
    air_ = nz(even(raw('Oxygen', 3, 6), .2, .9), -20)
    def breaths(period, k, eff, name, lu):
        n = int(period * k * SR); y = np.zeros((n, 2), 'f4'); r = R(sdt(name)); q = np.concatenate([air_, air_[::-1]] * 4)
        for i in range(k):
            t0 = i * period + r.normal(0, .04) * period / 4.8; di = period * (.30 + .03 * r.normal()) ; de = period * (.40 + .03 * r.normal()); lv = r.uniform(.88, 1.1)
            for j, (d, a, f1, f2, f3, g) in enumerate(((di, t0 + .05, 1050, 2300, 3400, .75), (de, t0 + di + period * .07, 560, 1350, 2500, 1.))):
                m = int(d * SR); o = r.integers(0, len(q) - m); s = q[o:o + m].mean(1); s = s * .25 + noise(m / SR + .01, r.integers(1 << 30), .4)[:m] * .08; u = np.linspace(0, 1, m); e = (np.sin(np.pi * u ** (.8 if j == 0 else .55)) ** (1.1 if j == 0 else 1.4)) * (1 + .12 * lfo(m, 6, int(r.integers(1e6))))
                f1, f2, f3 = (z * r.uniform(.95, 1.05) for z in (f1, f2, f3)); b = flt(s, ('hp', 170, 2), ('pk', f1, 9, 1.6), ('pk', f2, 6.5, 2.), ('pk', f3, 5, 3), ('lp', 4800 if j == 0 else 3300, 2)); b = b / rms(b) * .1 * e * g * lv
                idx = (int(a * SR) + np.arange(m)) % n; y[idx] += st(b)
                c = modal(.06, ((820 + 160 * j, .5, .006), (2100, .25, .003)), i * 2 + j) * .035 * (1 - .5 * eff); ii = (int((a - .02) * SR) + np.arange(len(c))) % n; y[ii] += st(c)
        y = fftfilt_circ(y, eq(('pk', 330, 4, 2), ('pk', 710, 3, 2.4), ('hs', 5000, -4))); y = y + conv_circ(y, make_ir(rt=.09, pre=.001, build=.001, er=1, seed=4)) * .5; out(name, y, 'suit', 'suit', True, lu=lu, mono=True, br=40)
    breaths(4.8, 4, 0, 'breath_calm_loop', -31); breaths(2.1, 6, 1, 'breath_exert_loop', -26)
    f = nz(flt(even(raw('Handheld', 14, 9), .3, .9), ('hp', 260, 2), ('lp', 3200, 1)), -30); p = np.zeros((int(9 * SR), 2), 'f4'); r = R(5)
    for i in range(10): c = sos(noise(.22, i), 'band', [90, 380]) * np.hanning(int(.22 * SR)); a = int((i * .9 + .1) * SR); p[a:a + len(c)] += st(c)[:len(p) - a] * .06
    t = T(9); mo = nz(st(np.sin(2 * np.pi * 183 * t) + .4 * np.sin(2 * np.pi * 366 * t) + .2 * np.sin(2 * np.pi * 549 * t)), -38); m = min(len(f), len(p)); x = f[:m] + mo[:m]; x = loopify(x, 7.2, 1.2); x += p[:len(x)]; out('suit_fan_loop', x, 'suit', 'suit', True, lu=-37, mono=True)
    c = onsets(raw('Swish'), 12, .3, length=.5, n=8)
    for i in range(4): x = flt(c[i], ('lp', 1800, 1), ('hp', 190, 4)); s = sos(noise(.5, 60 + i, .5), 'band', [300, 1800]) * np.sin(np.pi * np.linspace(0, 1, int(.5 * SR))) ** 2 * (1 + .8 * lfo(int(.5 * SR), 30, i)); out(f'suit_cloth_{i + 1}', fade(pk(x, -12) + pk(st(s), -13)[:len(x)], .02, .25), 'suit', 'foot', peak=-14, mono=True)
@sfx
def footsteps():
    r = R(77)
    A = {'regolith': [('R10-45', .85), ('R19-19', .8)], 'ice': [('R10-35', .95), ('R10-45', 1.08)], 'rock': [('R10-50', .75), ('R11-03', .8)], 'sand': [('R11-22', .8), ('R19-19', .9)]}
    pool = {}
    for k, L in A.items():
        P = []
        for key, q in L: P += [damp(rate(y, q), .11 if k == 'rock' else .16) for y in onsets(raw(key), 8, .33, length=.42, n=6)]
        pool[k] = P
    def thud(i, f, d, a): t = T(.4); return st((np.sin(2 * np.pi * np.cumsum(f * (1 + .5 * np.exp(-t / .015))) / SR) * np.exp(-t / d) + .3 * sos(noise(.4, 700 + i), 'low', 260) * np.exp(-t / (d * .7))) * np.minimum(1, t / a))
    spec = dict(regolith=((62, .05, .006), 380, .95), ice=((78, .035, .003), 620, .9), rock=((88, .03, .002), 700, .85), sand=((56, .06, .010), 300, .9))
    for k, ((f, d, a), lp, g) in spec.items():
        for i in range(5):   # vacuum: boot -> leg -> suit shell -> helmet air. Low, damped, no air-borne crunch
            x = pool[k][i % len(pool[k])]; w = flt(x, ('lp', lp * r.uniform(.9, 1.1), 2), ('pk', 145, 5, 1.6), ('hp', 38, 2)); tex = flt(x, ('hp', 350, 1), ('lp', 1500, 2)); j = st(sos(noise(.42, 300 + i, .5), 'band', [350, 1300]) * np.sin(np.pi * np.linspace(0, 1, int(.42 * SR))) ** 3)
            out(f'step_{k}_{i + 1}', fade(place(.5, (0, pk(w, -6), .55), (0, thud(i, f * r.uniform(.94, 1.06), d, a), .55 * g), (.004, pk(tex, -24 if k in ('regolith', 'sand') else -20), 1), (.05, pk(j, -31), 1)), .003, .2), 'suit', 'foot', peak=-8 + r.uniform(-1, 1), mono=True)
    P = [rate(y, .88) for y in onsets(raw('R10-10'), 8, .33, length=.45, n=4)] + [rate(y, .8) for y in onsets(raw('R10-45'), 8, .33, length=.45, n=4)]
    for i in range(5): x = P[(i * 3) % len(P)]; aw = flt(x, ('hp', 180, 1), ('lp', 1900, 2)); w = flt(x, ('lp', 420, 2)); out(f'step_mars_{i + 1}', fade(place(.55, (0, pk(aw, -15), 1), (0, pk(w, -8), .5), (0, thud(i + 20, 60, .05, .007), .4)), .003, .22), 'suit', 'foot', peak=-9 + r.uniform(-1, 1), mono=True)
    P = [rate(y, .72) for y in onsets(raw('R11-01'), 9, .33, length=.5, n=6)] + [rate(y, .7) for y in onsets(raw('R19-18'), 9, .33, length=.5, n=3)]
    for i in range(5): x = P[(i * 2) % len(P)]; aw = flt(x, ('lp', 4200, 1), ('pk', 420, 4, 1.2), ('hp', 60, 2)); out(f'step_titan_{i + 1}', fade(verb(place(.75, (0, pk(aw, -6), 1), (0, thud(i + 40, 54, .07, .008), .3)), 'dark', -26, .35), .003, .35), 'suit', 'foot', peak=-6 + r.uniform(-1, 1), mono=True)
    c = onsets(raw('Swish'), 12, .3, length=.5, n=4); s = flt(c[2], ('lp', 1500, 1)); out('jump', fade(place(.7, (0, thud(1, 58, .06, .01), .5), (.02, pk(s, -14), 1), (0, pk(flt(pool['regolith'][1], ('lp', 420, 2)), -8), .5)), .003, .3), 'suit', 'foot', peak=-9, mono=True)
    out('land', fade(place(.9, (0, thud(3, 46, .11, .006), .9), (0, pk(flt(pool['regolith'][2], ('lp', 380, 2)), -3), .7), (.05, pk(flt(c[1], ('lp', 1400, 1)), -15), 1), (.11, thud(4, 64, .05, .006), .3)), .002, .35), 'suit', 'foot', peak=-4, mono=True)
@sfx
def ui():
    def tone(ns, d, dt=.09, tau=.16, br=1.): return fade(place(d, *[(i * dt, st(modal(d, ((hz(midi(n)), .7, tau), (hz(midi(n)) * 2.003, .16 * br, tau * .6), (hz(midi(n)) * 3.98, .05 * br, tau * .25)), i, .0012) * np.minimum(1, T(d) / .002)), 1) for i, n in enumerate(ns)]), .0004, d * .45)
    k = onsets(raw('M185_Mouse,_Clicking'), 10, .2, length=.08, n=4); wood = lambda f, i: st(modal(.09, ((f, .7, .011), (f * 2.7, .25, .005), (f * 5.1, .1, .002)), i, .0006))
    out('ui_move', fade(place(.12, (0, wood(620, 1), .5), (0, pk(k[0], -20), 1)), .0005, .05), 'ui', 'ui', peak=-20, mono=True); out('ui_select', fade(place(.5, (0, wood(480, 2), .6), (0, pk(k[1], -14), 1), (.012, tone(['A4'], .45, tau=.09), .25)), .0005, .2), 'ui', 'ui', peak=-14, mono=True)
    out('ui_back', fade(place(.4, (0, wood(360, 3), .7), (.01, tone(['D4'], .35, tau=.08), .2)), .0005, .2), 'ui', 'ui', peak=-15, mono=True); out('ui_map', fade(verb(place(.9, (0, wood(420, 4), .5), (.02, tone(['D4', 'A4', 'E5'], .85, .07, .2), .3)), 'room', -12, .3), .0005, .4), 'ui', 'ui', peak=-14)
    out('ui_objective', fade(verb(place(1.6, (0, tone(['A4', 'D5'], 1.5, .16, .42), .5)), 'chamber', -9, .8), .001, .8), 'ui', 'ui', peak=-12)
    w = place(1.1, *[(i * .30, tone([n], .28, tau=.11, br=2.2), 1) for i, n in enumerate(('B4', 'F#4', 'B4'))]); out('ui_warn', fade(w, .001, .2), 'ui', 'ui', peak=-9, mono=True); out('ui_caution', fade(tone(['F#4'], .7, tau=.2, br=1.6), .001, .3), 'ui', 'ui', peak=-12, mono=True)
    n = int(6 * SR); y = np.zeros((n, 2)); r = R(6); t = np.arange(n) / SR; sw = np.sin(2 * np.pi * np.cumsum(587.33 * 2 ** (np.round(2 * np.sin(2 * np.pi * t / 6)) * 0 + .02 * np.sin(2 * np.pi * t / 3))) / SR) * (.5 + .5 * np.cos(2 * np.pi * t / 1.5)) ** 3
    b = fftfilt_circ(noise(6, 7, .3, 2).astype('f4'), eq(('hp', 500, 2), ('lp', 2600, 2))) * (.35 + .65 * (.5 + .5 * np.sin(2 * np.pi * t / 1.5)) ** 2)[:, None]
    y += b * .02 + st(sw) * .012
    for i in range(34): c = modal(.03, ((r.uniform(2200, 3600), .6, .003),), i, .0005); a = r.integers(0, n); y[(a + np.arange(len(c))) % n] += st(c) * r.uniform(.01, .05)
    out('scan_loop', y.astype('f4'), 'ui', 'ui', True, lu=-32, br=56); out('scan_confirm', fade(verb(place(1.3, (0, tone(['D5'], 1.2, tau=.2), .4), (.12, tone(['A5'], 1.1, tau=.3), .35)), 'chamber', -10, .7), .001, .7), 'ui', 'ui', peak=-13)
@sfx
def radio():
    b = [('hp', 320, 4), ('lp', 2900, 4)]; x = nz(flt(even(raw('Shortwave_radio_with', .5, 10), .4, .95), *b), -24); y = nz(flt(noise(11, 5, .2, 2).astype('f4'), *b), -27); m = min(len(x), len(y)); q = raw('R18-23', 4, 11); q = nz(flt(even(q, .5, .9), *b), -34); m = min(m, len(q)); out('radio_static_loop', loopify((x[:m] * .5 + y[:m] + q[:m]).mean(1), 7.5, 1.4), 'radio', 'ui', True, lu=-38, mono=True)
    t = T(.26); s = flt(noise(.26, 8, .2), *b) * np.exp(-t / .045) * np.minimum(1, t / .002); k = onsets(raw('MECHClik'), 12, .25, length=.06, n=2)
    out('radio_on', fade(place(.26, (0, st(s), .12), (0, pk(flt(k[0], *b), -14), 1), (.03, st(np.sin(2 * np.pi * 1180 * T(.05)) * np.hanning(int(.05 * SR))), .03)), .001, .08), 'radio', 'ui', peak=-16, mono=True); t = T(.34); s = flt(noise(.34, 9, .2), *b) * np.where(t < .14, 1, np.exp(-(t - .14) / .018)); out('radio_off', fade(place(.34, (0, st(s), .10), (.15, pk(flt(k[1], *b), -16), 1)), .004, .08), 'radio', 'ui', peak=-17, mono=True)
@sfx
def dust():
    r = R(12)
    for i in range(5): f = r.uniform(1400, 3800); x = modal(.25, ((f, .5, .010), (f * 1.62, .3, .006), (f * .41, .4, .018), (r.uniform(300, 520), .3, .03)), i, .0006); out(f'dust_hit_{i + 1}', fade(verb(st(x), 'room', -14, .2), .0004, .15), 'structure', 'ship', peak=-14 + r.uniform(-3, 3), mono=True)
@sfx
def water():
    x = nz(flt(even(decor(raw('Closed_Lid', 10, 26), 3), .5, .9), ('lp', 700, 1), ('hp', 60, 2)), -30); d = nz(sos(noise(26, 21, 1.8, 2), 'band', [28, 170]) * (1 + .4 * lfo(26 * SR, .1, 4))[:, None], -23); g = nz(flt(rate(raw('G27-11', 5, 12), .22)[:26 * SR], ('lp', 260, 2)), -36); g = np.pad(g, ((0, max(0, 26 * SR - len(g))), (0, 0)))[:26 * SR]; m = min(len(x), len(d)); out('underwater_loop', loopify(x[:m] + d[:m] + g[:m], 22, 3.5), 'water', 'dive', True, lu=-28, br=64)
    p = nz(flt(even(decor(raw('Maintenance_Free', 1, 12), 5), .3, .9), ('lp', 650, 1), ('hp', 80, 2)), -26); t = T(12); wz = nz(sos(noise(12, 22, 1, 2), 'band', [120, 620]) * (1 + .55 * np.sin(2 * np.pi * 7.5 * t) + .2 * np.sin(2 * np.pi * 15 * t))[:, None], -28); h = nz(st(np.sin(2 * np.pi * 96 * t) + .5 * np.sin(2 * np.pi * 192.4 * t) + .25 * np.sin(2 * np.pi * 288 * t)), -30); out('capsule_motor_loop', loopify(p[:len(t)] + wz[:len(p)] + h[:len(p)], 8, 1.6), 'water', 'dive', True, lu=-26, br=56)
    a = nz(flt(even(decor(raw('Steam_or_air_hissing', 2, 14), 6)), ('lp', 1500, 1), ('hp', 200, 1)), -32); b = nz(flt(decor(raw('Cauldron_Bubbling', 5, 14), 7), ('lp', 1100, 1)), -26); c = nz(sos(noise(14, 23, 1.5, 2), 'band', [40, 150]), -27); m = min(map(len, (a, b, c))); out('melt_loop', loopify(a[:m] + b[:m] + c[:m], 10, 2), 'water', 'dive', True, lu=-25, br=64)
    for i, (k, s, d, q) in enumerate((('Short_01', None, 2.0, .75), ('Short_02', None, 1.8, .8), ('R25-04', 3, 2.4, .7))):
        x = raw(k); e = np.convolve(np.abs(x).mean(1), np.ones(SR // 2) / (SR // 2), 'same'); a_ = max(0, int(np.argmax(e)) - int(.5 * SR)); y = flt(rate(x[a_:a_ + int(d * SR)], q), ('lp', 1300, 1), ('hp', 90, 2)); out(f'bubbles_{i + 1}', fade(verb(y, 'dark', -14, .5), .03, .7), 'water', 'dive', peak=-9)
    x = nz(flt(even(decor(raw('G43-09', 30, 20), 8), 1, .8), ('lp', 150, 2), ('hp', 24, 2)), -18); f = nz(sos(noise(20, 24, 1.2, 2), 'band', [35, 210]) * np.maximum(0, 1 + .8 * lfo(20 * SR, 7, 9) + .4 * lfo(20 * SR, .4, 2))[:, None], -20); m = min(len(x), len(f)); out('geyser_loop', loopify(x[:m] + f[:m], 14, 3), 'suit', 'env', True, lu=-24, br=56)
@sfx
def ice():
    r = R(31); br_ = onsets(raw('ICEBrk'), 8, .3, length=.6, n=2); cs = onsets(raw('ICECrsh_Dropping'), 6, .3, length=1.2, n=1); fr = raw('ICEFric')
    def disp(d, f0, f1, seed):   # flexural wave dispersion in a floating plate: high frequencies arrive first -> falling chirp
        n = int(d * SR); f = np.fft.rfftfreq(n, 1 / SR); tau = .035 + d * .42 * np.sqrt(f1 / np.maximum(f, f1)); ph = -2 * np.pi * np.cumsum(tau) * (f[1]); A_ = 1 / (1 + (f1 / np.maximum(f, 1)) ** 4) / (1 + (f / f0) ** 3) * np.maximum(f, 1) ** -.35; y = np.fft.irfft(A_ * np.exp(1j * ph), n); return y / np.abs(y).max()
    for i in range(3): d = (1.1, 1.6, .9)[i]; y = disp(d, (3800, 2600, 5200)[i], (170, 110, 260)[i], i); z = place(d + .4, (0, st(y), .6), (.02 + .02 * i, pk(flt(br_[i % len(br_)], ('lp', 3400, 1)), -5), .9), *[(r.uniform(.08, .5), pk(flt(rate(br_[(i + q) % len(br_)], r.uniform(.6, 1.3)), ('lp', 2200, 1)), -15), r.uniform(.3, 1)) for q in range(5)], (.03, st(sos(noise(d, 80 + i, 1), 'low', 130) * np.exp(-T(d) / .14)), .15)); z += place(d + .4, (.16 + .07 * i, st(y), .16), (.31 + .05 * i, st(disp(d * .6, 3000, 300, i + 9)), .09), (.62, st(disp(d * .5, 4200, 420, i + 19)), .05)); out(f'ice_crack_{i + 1}', fade(verb(z, 'ice', -15, 1.6), .001, 1.0), 'suit', 'env', peak=-6)
    src = [('R28-03', .30), ('G27-11', .28), ('R26-05', .3)]
    for i, (k, q) in enumerate(src): x = raw(k); e = np.convolve(np.abs(x).mean(1), np.ones(SR) / SR, 'same'); a_ = max(0, int(np.argmax(e)) - int(.7 * SR)); y = flt(trim(rate(x[a_:a_ + int(1.6 * SR)], q)), ('lp', 420, 2), ('hp', 30, 2)); out(f'ice_crack_{i + 4}', fade(verb(y, 'ice', -9, 1.8), .3, 2.2), 'suit', 'env', peak=-8)
@sfx
def creatures():
    # Nereus: two water-borne pings, the envelope of a heart. 2.4 s grid + tail
    def ping(f, d, a): t = T(d); return st(np.sin(2 * np.pi * f * t + .6 * np.sin(2 * np.pi * 6 * t)) * np.minimum(1, t / a) * np.exp(-t / (d * .22)) + .25 * np.sin(2 * np.pi * f * 2.01 * t) * np.exp(-t / (d * .1)))
    out('nereus_ping', fade(verb(verb(place(1.2, (0, ping(587.33, .7, .008), .6), (.4, ping(587.33, .55, .006), .38), (0, beat('lub'), .4), (.4, beat('dub'), .4)), 'dark', -9, 2.6), 'ice', -20, .1), .001, 1.6), 'water', 'dive', peak=-7)
    calls = [[('A2', 0, 2.6, 'F2'), ('D3', 2.4, 3.2, 'A2')], [('D3', 0, 1.0, None), ('D3', 1.2, .8, None), ('A2', 3.0, 3, 'D3')], [('F2', 0, 4.4, 'D2'), ('C3', 1.8, 3.4, 'F2')], [('E3', 0, 1.8, 'A3'), ('A2', 1.6, 1.4, 'E3'), ('D2', 2.8, 4, 'A2')], [('A3', 0, 1.0, 'E3'), ('G3', 1.2, 1.6, 'A3'), ('E3', 2.8, 1.0, 'G3'), ('A2', 3.9, 3, 'E3')]]
    for i, c in enumerate(calls):
        ev = []
        for j, (n_, t0, d, gl) in enumerate(c): ev.append((t0, field_note(midi(n_) + 12, d, 900 + i * 10 + j, bright=.75, beatrate=1.6 + .5 * i, att=.25, rel=1.2, glide=midi(gl) + 12 if gl else None, pulses=.7 - .1 * j, chirp=(.35 if j == 1 else 0)), 1.)); ev.append((t0, field_note(midi(n_), d, 950 + i * 10 + j, bright=.45, beatrate=.8, att=.4, rel=1.4), .55))
        D = max(t0 + d for _, t0, d, _ in c) + 2.2; x = place(D, *ev); cur = sos(noise(D, 70 + i, 1, 2), 'band', [60, 420]) * np.clip(np.convolve(np.abs(x).mean(1), np.ones(9600) / 9600, 'same'), 0, 1)[:, None] * .3
        out(f'singer_call_{i + 1}', fade(verb(flt(x + cur, ('lp', 2600, 1), ('hp', 34, 2)), 'dark', -11, 2.4), .05, 2.2), 'water', 'creature', peak=-5, br=72)
    fr = raw('ICEFric'); sc = raw('R16-42')
    for i in range(4):
        r = R(50 + i); ev = []; t0 = 0
        for s in range(3 + i % 2):
            d = r.uniform(.28, .5); n = int(d * SR); a = r.integers(0, len(fr) - n); g = fr[a:a + n]; b = sc[int(r.uniform(5, 40) * SR):][:n]; u = np.linspace(0, 1, n); teeth = (.5 + .5 * np.sin(2 * np.pi * np.cumsum(38 + 26 * u) / SR)) ** 2; e = np.sin(np.pi * u ** .6) ** 1.5 * (.35 + .65 * teeth); ev.append((t0, (nz(flt(g, ('lp', 2400, 1), ('hp', 200, 1)), -20) + nz(flt(b, ('lp', 1200, 1)), -27)) * e[:, None].astype('f4'), r.uniform(.6, 1))); t0 += d + r.uniform(.08, .2)
        out(f'grazer_scrape_{i + 1}', fade(verb(place(t0 + .1, *ev), 'dark', -14, .8), .01, .5), 'water', 'creature', peak=-10, mono=True)
    bl = raw('R28-07'); th = perc('bassdrum_roll_pp.wav')
    for i in range(3):
        r = R(60 + i); ev = []; q = (.34, .30, .38)[i]
        for j, (t0, d, g) in enumerate(((0, 2.0, .8), (2.4, 2.6, 1.))):   # two breaths, then the pause belongs to the caller (4 bars / 9.6 s grid)
            n = int(d * SR); s = rate(bl[int(r.uniform(1, 14) * SR):], q)[:n]; u = np.linspace(0, 1, n); e = np.sin(np.pi * u ** (.75 if j == 0 else .5)) ** 1.5; s = nz(flt(even(s, .3, .9), ('lp', 480 if j else 700, 1), ('hp', 40, 2), ('pk', 95 - 8 * i, 7, 1.6), ('pk', 210 - 15 * i, 5, 1.8)), -20); t = np.arange(n) / SR; m_ = np.sin(2 * np.pi * np.cumsum((46 - 3 * i) * (1 + .12 * (u if j == 0 else 1 - u))) / SR); m_ = st(np.tanh(2 * m_) * .09 * (1 + .4 * lfo(n, 9, i + 3))); ev.append((t0, (s + m_) * e[:, None].astype('f4'), g))
        out(f'floater_breath_{i + 1}', fade(verb(place(6., *ev), 'dark', -8, 3.), .05, 2.6), 'air', 'creature', peak=-4, br=64)
    x = stretch(rate(perc('40tamtam.bow.aif'), .5), int(16 * SR), .8, 4); x = evenc(tuned(evenc(x), [midi(q) for q in ('D1', 'A1', 'D2', 'F2', 'A2', 'D3')], 40, .75)); t = np.arange(len(x)) / len(x); e = (.72 + .28 * np.sin(2 * np.pi * 2 * t)) * (1 + .25 * np.sin(2 * np.pi * 33 * t)); out('film_resonance_loop', fftfilt_circ((nz(x, -22) * e[:, None]).astype('f4'), eq(('lp', 520, 1), ('hp', 30, 2))), 'air', 'creature', True, lu=-27, br=56)
    n = int(14.4 * SR); y = np.zeros((n, 2), 'f4'); r = R(71); g = load(BASE + '/perc/susCymb1_bow_20.wav')
    for i in range(46): m_ = midi(r.choice(['D6', 'E6', 'G6', 'A6', 'D7', 'E7', 'A5'])); b_ = int(r.integers(0, 6)) * 2.4 + r.choice([0, .4, 1.6], p=[.3, .3, .4]) + abs(r.normal(0, .07)); f = hz(m_); c = modal(1.6, ((f, .5, .4), (f * 2.76, .12, .16), (f * 5.4, .04, .06)), i, .0004) * np.minimum(1, T(1.6) / .01); p = r.uniform(.15, .85); c = np.stack([c * np.sqrt(1 - p), c * np.sqrt(p)], 1) * r.uniform(.2, 1); y[(int(b_ * SR) + np.arange(len(c))) % n] += c.astype('f4')
    b_ = evenc(tuned(evenc(stretch(g, n, .3, 6)), [midi(q) for q in ('D5', 'A5', 'E6')], 90, .95)); out('fan_shimmer_loop', conv_circ(y, ir('ice')) * .5 + y * .35 + nz(b_, -40), 'suit', 'creature', True, lu=-31, br=64)
    for i, q in enumerate(('A3', 'D4', 'E4', 'G4', 'A4')): m_ = midi(q); x = field_note(m_, 5.2, 500 + i, bright=.55, beatrate=.7, att=1.1, rel=2.4) + .5 * np.pad(field_note(m_ + 12, 4.6, 520 + i, bright=.3, beatrate=.5, att=1.6, rel=2.2), ((0, int(.8 * SR)), (0, 0)))[:int(7.6 * SR)]; out(f'choir_{i + 1}', fade(verb(flt(x, ('hs', 4000, -4)), 'ice', -8, 2.6), .02, 2.6), 'suit', 'creature', peak=-9, br=64)
@sfx
def signals():
    for k, p in (('lub', -5), ('dub', -7), ('third', -12), ('deep', -6)): x = beat(k, 1); out(f'pulse_{k}', fade(verb(x, 'dark' if k == 'deep' else 'room', -14, .6), .001, .4), 'suit', 'signal', peak=p, mono=True)
    def rx(y, seed):  # receiver: band limited, slightly overdriven, fading, on a bed of synchrotron noise
        n = len(y); f = 1 + .35 * lfo(n, .35, seed); h = fftfilt_circ(y.astype('f4'), eq(('hp', 165, 3), ('lp', 1700, 2), ('pk', 400, 6, 1.2))); h = np.tanh(h / np.abs(h).max() * 2.2) * .5 * f[:, None]; b = fftfilt_circ(noise(n / SR, seed, .5, 2).astype('f4'), eq(('hp', 260, 3), ('lp', 2700, 3))); cr = R(seed).random((n, 1)) > .99993; b = b * (1 + .5 * lfo(n, .8, seed + 1))[:, None] * .022; c = S.lfilter([1], [1, -.93], cr * R(seed + 1).uniform(.1, .5, (n, 1)), axis=0); return (h + b + fftfilt_circ(np.repeat(c, 2, 1).astype('f4'), eq(('hp', 400, 2), ('lp', 2600, 2))) * .5).astype('f4')
    for i, ks in enumerate((('lub', 'dub'), ('lub', 'dub', 'third'), ('lub', 'dub', 'third', 'deep'), ('lub', 'dub', 'third', 'deep', 'fourth'), ('lub', 'dub', 'third', 'deep', 'fourth', 'choir'))):
        n = int(9.6 * SR); y = np.zeros((n, 2)); r = R(90 + i)
        for b in range(4):
            j = r.normal(0, .03) * 2.4 if b else 0
            for k in ks:
                if k == 'fourth': x = field_note(midi('E5'), .5, 77, att=.25, rel=.7) * .5; t0 = 1.0
                elif k == 'choir': x = sum(field_note(midi(q), 1., 80 + b, att=.4, rel=.8) for q in ('D4', 'A4')) * .3; t0 = .2
                else: x = beat(k, b); t0 = dict(lub=0, dub=.4, third=1.6, deep=2.0)[k] * (1 + r.normal(0, .02))
                if k == 'deep': x = x + np.tanh(3 * x) * .25
                a = int((b * 2.4 + j + t0) * SR); y[(a + np.arange(len(x))) % n] += x
        out(f'signal_{i + 1}_loop', rx(y, 40 + i), 'signal', 'signal', True, lu=-24, mono=True, br=48)

if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True); p = OUT + '/sfx.json'
    if os.path.exists(p): META.update(json.load(open(p)))
    for g in (sys.argv[1:] or G):
        print('##', g, flush=True); SRC.clear(); CUR[0] = g; G[g]()
        for n in [n for n in META if META[n].get('fn') == g]: META[n]['src'] = sorted(SRC)
        json.dump(META, open(p, 'w'), indent=0)
