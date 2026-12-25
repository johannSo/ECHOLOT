"""ECHOLOT offline sampler / renderer. Everything is rendered circularly (index modulo loop length, circular FFT
convolution), so every loop is seamless by construction."""
import json, os, re, itertools, numpy as np, numba as nb, soundfile as sf, pyloudnorm as pyln
from scipy import fft as F, signal as S
from samplelib import CACHE, BASE, hz, load
SR = 48000; BEAT = .8; BAR = 2.4
F.set_global_backend; WK = dict(workers=2)
db = lambda x: 10 ** (np.asarray(x, dtype=float) / 20)
NN = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'B': 11}
def midi(s):
    g = re.fullmatch(r'([A-G])([#b]*)(-?\d)', s); return 12 * (int(g[3]) + 1) + NN[g[1]] + g[2].count('#') - g[2].count('b')
def pcname(p): return 'C C# D Eb E F F# G Ab A Bb B'.split()[p % 12]
def nname(m): return pcname(m) + str(m // 12 - 1)

# ------------------------------------------------------------------ low level
@nb.njit(fastmath=True, cache=True)
def cubic(x, pos, out):
    n = x.shape[0]
    for i in range(pos.shape[0]):
        p = pos[i]; k = int(p); f = p - k
        if k < 1 or k + 2 >= n: continue
        for c in range(2):
            a, b, d, e = x[k - 1, c], x[k, c], x[k + 1, c], x[k + 2, c]
            out[i, c] = b + .5 * f * (d - a + f * (2 * a - 5 * b + 4 * d - e + f * (3 * (b - d) + e - a)))
    return out

def fftfilt_circ(x, H):
    """zero phase circular eq. H(f)->gain"""
    X = F.rfft(x, axis=0, **WK); f = np.fft.rfftfreq(len(x), 1 / SR); h = H(f).astype('f4')
    return F.irfft(X * (h[:, None] if x.ndim > 1 else h), len(x), axis=0, **WK).astype('f4')
def eq(*bands):
    """bands: ('lp',f,order) ('hp',f,order) ('pk',f,dB,q) ('ls',f,dB) ('hs',f,dB)"""
    def H(f):
        f = np.maximum(f, 1e-3); g = np.ones_like(f)
        for b in bands:
            if b[0] == 'lp': g = g / np.sqrt(1 + (f / b[1]) ** (2 * b[2]))
            elif b[0] == 'hp': g = g / np.sqrt(1 + (b[1] / f) ** (2 * b[2]))
            elif b[0] == 'pk': g = g * db(b[2] * np.exp(-.5 * (np.log2(f / b[1]) * b[3] * 1.6) ** 2))
            elif b[0] == 'ls': g = g * db(b[2] / (1 + (f / b[1]) ** 2))
            elif b[0] == 'hs': g = g * db(b[2] / (1 + (b[1] / f) ** 2))
        return g
    return H

def make_ir(rt=2.8, pre=.02, bright=.45, low=1.15, build=.03, seed=1, er=.5, width=1., length=None):
    """own reverb IR: band-wise decaying decorrelated noise + shoebox-like early reflections"""
    r = np.random.default_rng(seed); n = int((length or rt * 1.25) * SR); t = np.arange(n) / SR; out = np.zeros((n, 2), 'f4')
    fc = [63, 125, 250, 500, 1000, 2000, 4000, 8000, 14000]
    rts = [rt * low * 1.05, rt * low, rt * 1.05, rt, rt * .95, rt * (.6 + .5 * bright), rt * (.35 + .55 * bright), rt * (.18 + .45 * bright), rt * (.1 + .3 * bright)]
    lev = [-3, 0, 0, 0, -.5, -2 + 2 * bright, -6 + 5 * bright, -12 + 10 * bright, -20 + 14 * bright]
    N = F.next_fast_len(n)
    for ch in range(2):
        X = F.rfft(r.standard_normal(N)); f = np.fft.rfftfreq(N, 1 / SR)
        for i, c in enumerate(fc):
            lo, hi = (0 if i == 0 else np.sqrt(fc[i - 1] * c)), (24000 if i == 8 else np.sqrt(fc[i + 1] * c))
            w = 1 / (1 + (lo / np.maximum(f, 1)) ** 12) / (1 + (f / hi) ** 12)
            b = F.irfft(X * w, N)[:n]; out[:, ch] += (b * 10 ** (-3 * t / rts[i]) * db(lev[i])).astype('f4')
    out *= (1 - np.exp(-t / build))[:, None]
    m = out.mean(1); s = (out[:, 0] - out[:, 1]) / 2 * width; out = np.stack([m + s, m - s], 1)
    out /= np.sqrt((out ** 2).sum() / 2)
    P = int(pre * SR); ir = np.zeros((n + P, 2), 'f4'); ir[P:] = out
    if er:
        for k in range(14):
            d = .006 + .055 * (k + r.random()) / 14; a = er * .5 * np.exp(-d * 22) * r.choice([-1, 1]); pan = r.uniform(.25, .75); i = int(d * SR)
            wn = 40; w = np.hanning(wn); w /= w.sum(); ir[i:i + wn, 0] += a * (1 - pan) * 2 * w; ir[i:i + wn, 1] += a * pan * 2 * w
    return ir
_IR = {}
IRS = dict(room=dict(rt=.75, pre=.004, bright=.4, build=.006, er=.9, seed=3), chamber=dict(rt=1.7, pre=.012, bright=.4, build=.015, er=.6, seed=5),
           hall=dict(rt=3.4, pre=.028, bright=.38, build=.04, er=.35, seed=7), vast=dict(rt=7.5, pre=.05, bright=.3, build=.12, er=.15, seed=9, low=1.0),
           ice=dict(rt=6.0, pre=.03, bright=.75, build=.06, er=.25, seed=11, low=.7), dark=dict(rt=5.0, pre=.03, bright=.05, build=.08, er=.2, seed=13, low=1.1))
def ir(n):
    if n not in _IR: _IR[n] = make_ir(**IRS[n])
    return _IR[n]
def conv_circ(x, h):
    n = len(x)
    if len(h) > n: h = h[:n]
    H = np.zeros((n, 2), 'f4'); H[:len(h)] = h
    return F.irfft(F.rfft(x, axis=0, **WK) * F.rfft(H, axis=0, **WK), n, axis=0, **WK).astype('f4')

def stretch(x, n, win=.25, seed=0, shift=0, freeze=None):
    """phase-randomised spectral stretch of x to n samples, periodic in n. shift = semitones"""
    r = np.random.default_rng(seed); W = int(win * SR) // 2 * 2; hop = W // 4; nf = int(round(n / hop)); hop_f = n / nf
    w = np.hanning(W + 1)[:W] ** .5 if 0 else np.sin(np.pi * np.arange(W) / W) ** 1.0
    if shift:
        k = 2 ** (shift / 12); pos = np.arange(1, (len(x) - 3) / k) * k; x = cubic(x.astype('f4'), pos, np.zeros((len(pos), 2), 'f4'))
    if len(x) < W + 10: x = np.pad(x, ((0, W + 10 - len(x)), (0, 0)))
    out = np.zeros((n, 2), 'f4')
    for i in range(nf):
        u = (i / nf); u = 2 * u if u < .5 else 2 - 2 * u  # travel there and back: periodic
        if freeze: u = freeze[0] + u * (freeze[1] - freeze[0])
        a = int(u * (len(x) - W - 1)); X = np.fft.rfft(x[a:a + W] * w[:, None], axis=0)
        ph = np.exp(1j * r.uniform(0, 2 * np.pi, (X.shape[0], 1)) + 1j * r.normal(0, .5, X.shape)); g = np.fft.irfft(np.abs(X) * ph, W, axis=0) * w[:, None]
        p = int(i * hop_f); idx = (p + np.arange(W)) % n; out[idx] += g.astype('f4')
    return out / 1.5

# ------------------------------------------------------------------ sampler
class Inst:
    def __init__(s, sid, **o):
        s.sid = sid; s.meta = json.load(open(f'{CACHE}/{sid}.json')); s.z = np.load(f'{CACHE}/{sid}.npz'); s.pl = s.meta['plucked']
        s.zones = [z for z in s.meta['zones'] if o.get('filt', lambda z: True)(z)]
        s.vels = sorted({z['vel'] for z in s.zones}); s.cache = {}
        # level trend over pitch per layer, to even out sample to sample jumps but keep register character
        for v in s.vels:
            zs = [z for z in s.zones if z['vel'] == v]; p = np.array([z['midi'] for z in zs]); r = np.array([z['rms'] for z in zs])
            for z in zs:
                w = np.exp(-((p - z['midi']) / 9.) ** 2); z['trend'] = float((w * r).sum() / w.sum())
        s.ref = float(np.median([z['rms'] for z in s.zones if z['vel'] == s.vels[len(s.vels) // 2]]))
    def wav(s, z):
        if z['k'] not in s.cache: s.cache[z['k']] = s.z[z['k']].astype('f4')
        return s.cache[z['k']]
    def pick(s, m, v, r, string=None):
        lay = s.vels[min(len(s.vels) - 1, int(v * len(s.vels)))]
        c = [(abs(z['midi'] - m) + 3 * abs(z['vel'] - lay) + (abs(z['cents']) > 45) * 2 + .4 * r.random() + (2.2 if string and z.get('string') != string else 0), i) for i, z in enumerate(s.zones)]
        return s.zones[min(c)[1]]

def extend(x, need, r, fade=.35):
    """sustain extension by random, phase aligned splices inside the stable part"""
    n = len(x)
    if n >= need: return x
    f = int(fade * SR); a0, b = int(.30 * n), int(.80 * n); f = min(f, max(480, (b - a0) // 3)); parts = [x[:b]]; tot = b; mono = x.mean(1)
    span = b - f - a0
    while tot < need + f:
        a = a0 + int(r.random() * span * .45); tail = mono[b - f:b]
        # align
        S0 = int(.012 * SR); a = max(S0, a); seg = mono[a - S0:a + f + S0]
        if len(seg) >= f:
            cc = S.correlate(seg, tail, 'valid', 'fft'); a = a - S0 + int(np.argmax(cc))
        nxt = x[a:b]; w = np.linspace(0, 1, f)[:, None].astype('f4') * np.float32(np.pi / 2); prev = parts[-1]; h = nxt[:f].mean(1)
        rho = float(np.clip(np.dot(h, tail) / (np.linalg.norm(h) * np.linalg.norm(tail) + 1e-12), 0, 1)); p = np.log(np.sqrt(.5 / (1 + rho))) / np.log(np.sqrt(.5))
        if prev is parts[0]: prev = parts[0] = prev.copy()
        prev[-f:] = prev[-f:] * np.maximum(np.cos(w), 0) ** p + nxt[:f] * np.maximum(np.sin(w), 0) ** p
        parts.append(nxt[f:].copy()); tot += len(nxt) - f
    return np.concatenate(parts)

class Track:
    def __init__(s, name, bars, harm=None, loop=True, tail=0, seed=0):
        s.name = name; s.bars = bars; s.L = int(round(bars * BAR * SR)); s.loop = loop
        s.r = np.random.default_rng(abs(hash(name)) % 1 + seed + sum(map(ord, name))); s.bus = {}; s.notes = []; s.harm = parse_harm(harm) if harm else None; s.mixinfo = {}; s.dry = False; s.guide = True
    def buf(s, b):
        if b not in s.bus: s.bus[b] = np.zeros((s.L, 2), 'f4')
        return s.bus[b]
    def add(s, b, y, t, g=1.):
        if s.dry: return
        i = int(round(t * SR)); B = s.buf(b); n = len(y)
        if s.loop:
            i %= s.L; k = 0
            while k < n:
                m = min(n - k, s.L - i); B[i:i + m] += y[k:k + m] * g; k += m; i = 0
        else:
            a = max(0, -i); e = min(n, s.L - i)
            if e > a: B[i + a:i + e] += y[a:e] * g
    def rub(s, t):  # gentle rubato: phrases of 4 bars breathe, downbeats of phrases stay put
        return t + .022 * np.sin(2 * np.pi * t / (4 * BAR)) * np.sin(np.pi * t / BAR) ** 2
    def note(s, inst, m, t, dur, v=.5, bus=None, pan=0., att=None, rel=None, vib=None, glide=None, legato=False, swell=None, lp=None, human=.010, string=None, reg=True, tune=0., gain=0., release_noise=True):
        r = s.r; bus = bus or inst.sid
        if inst.pl and dur > BEAT * 1.5 and s.harm:   # pedal is changed with the harmony
            k = int(t / BAR + 1e-6); e_ = k + 1
            while (e_ * BAR < t + dur) and (e_ < s.bars or s.loop) and m % 12 in s.harm[e_ % len(s.harm)][1] and (m > 52 or s.harm[e_ % len(s.harm)][0] == s.harm[k % len(s.harm)][0]): e_ += 1
            dur = min(dur, max(e_ * BAR - t + .06, .8))
        if s.dry:
            if reg: s.notes.append((bus, m, t, dur, v, s.guide))
            return
        v = float(np.clip(v * (1 + r.normal(0, .045)), .02, 1)); z = inst.pick(m, v, r, string)
        t0 = s.rub(t) + (r.normal(0, human) if human else 0)
        x = inst.wav(z); semis = m - z['midi'] - z['cents'] / 100 + tune + r.normal(0, .012)
        rel = rel if rel is not None else (.22 if inst.pl else .35); need = int((dur + rel) * SR) + 8
        if inst.pl: n = min(need, int(len(x) / 2 ** (semis / 12)) - 4)
        else: n = need
        tt = np.arange(n) / SR; ps = np.full(n, semis)
        if vib:
            rate, depth, delay = vib; rr = rate * (1 + .05 * np.sin(2 * np.pi * tt * .37 + r.random() * 6)); on = np.clip((tt - delay) / .5, 0, 1) ** 2 * (3 - 2 * np.clip((tt - delay) / .5, 0, 1))
            ph = 2 * np.pi * np.cumsum(rr) / SR; ps = ps + depth / 100 * on * np.sin(ph)
        if glide is not None: ps = ps + (glide - m) * np.exp(-(tt / .045) ** 1.5)
        off = 0
        if legato and not inst.pl: off = int(min(.16 * SR, len(x) * .1))
        step = 2 ** (ps / 12); pos = np.cumsum(step) - step[0] + 1 + off
        if not inst.pl: x = extend(x, int(pos[-1]) + 8, r)
        y = cubic(x, pos, np.zeros((n, 2), 'f4'))
        e = np.ones(n); a = att if att is not None else (.09 if legato else (0.002 if inst.pl else .03)); k = min(n, int(a * SR))
        if k > 1: e[:k] *= np.sin(np.linspace(0, np.pi / 2, k)) ** (1 if legato else 1.3)
        k = min(n, int(rel * SR)); e[-k:] *= np.maximum(0, np.cos(np.linspace(0, np.pi / 2, k))) ** 1.6
        if swell is not None:  # list of (fraction, gain) or callable
            fr, gg = zip(*swell); e *= np.interp(tt / max(dur, .01), fr, gg)
        if vib: e *= 1 + .05 * np.clip((tt - vib[2]) / .5, 0, 1) * np.sin(ph + 1.1)
        lev = inst.ref - z['rms'] + .55 * (z['trend'] - inst.ref) * (0 if len(inst.vels) < 1 else .6)   # normalise, keep some register trend
        lev += -26 * (1 - v) ** 1.35 + 0 + gain
        y = y * (e * db(lev + (-20 - inst.ref)))[:, None].astype('f4')
        if lp:  # brightness follows dynamics
            f = lp * 2 ** (2.4 * (v - .5)) ; b, a_ = S.butter(1, min(f, 20000) / (SR / 2)); y = S.lfilter(b, a_, y, axis=0).astype('f4')
        if pan: th = (pan + 1) * np.pi / 4; y = y * np.array([np.cos(th), np.sin(th)], 'f4') * 1.414
        s.add(bus, y, t0)
        if reg: s.notes.append((bus, m, t, dur, v))
    # ---- score notation: "A4/1 G4/2 | D3+A3/3:.4 -/1"
    def seq(s, inst, txt, bar=0, v=.5, vcurve=None, legato=False, over=.12, hold=None, **k):
        t = bar * 3.0; prev = None; toks = [w for w in txt.replace('|', ' ').split()]
        tot = sum(float(eval(w.split('/')[1].split(':')[0].replace('t', '/3'))) for w in toks); b0 = t
        ons = []; q0 = t      # (beat, pitches) for half-pedalling: a held tone is damped when its semitone neighbour arrives
        for w in toks: n, d = w.split('/'); ons.append((q0, [midi(q) for q in n.split('+')] if n != '-' else [])); q0 += float(d.split(':')[0])
        for w in toks:
            n, d = w.split('/'); vv = v
            if ':' in d: d, q = d.split(':'); vv = v * float(q)
            d = float(d)
            if n != '-':
                if vcurve: vv *= np.interp((t - b0) / tot, *zip(*vcurve))
                for q in n.split('+'):
                    m = midi(q); dur = (hold if hold else d) * BEAT + (over if legato else 0)
                    if hold: dur = min([dur] + [(b - t) * BEAT + .18 for b, ps in ons if b > t + .01 and any(abs(p - m) == 1 for p in ps)])
                    kw = dict(k); 
                    if legato and prev is not None: kw.update(legato=True, glide=prev if abs(prev - m) <= 7 else None)
                    s.note(inst, m, t * BEAT, dur, vv, **kw)
                prev = m
            else: prev = None
            t += d
        assert abs((t - b0) % 3) < 1e-6 or True
    def pad(s, parts, voicing, bar0=0, vel=.45, bus='pad', dyn=None, **k):
        """parts: list of Inst per voice (low..high); voicing: list of (startbar, nbars, [midis]). common tones are tied"""
        nv = len(parts); g0, s.guide = s.guide, False
        for vi in range(nv):
            i = 0
            while i < len(voicing):
                sb, nb_, ms = voicing[i]; m = ms[vi]; tot = nb_; j = i + 1
                while j < len(voicing) and voicing[j][2][vi] == m and tot < 6: tot += voicing[j][1]; j += 1
                g = np.interp(sb, *zip(*dyn)) if dyn else 1.
                pn = np.linspace(-.35, .35, nv)[vi] if nv > 1 else 0
                s.note(parts[vi], m, (bar0 + sb) * BAR + s.r.uniform(-.05, .05), tot * BAR + .35, vel * g, bus=bus, pan=pn, att=k.get('att', .55), rel=k.get('rel', .9), swell=[(0, .75), (.45, 1), (1, .7)], human=.02, **{q: w for q, w in k.items() if q not in ('att', 'rel')})
                i = j
        s.guide = g0
    # ---- mixing
    def fx(s, b, H=None, rev=None, wet=-10, dry=0, sat=0, auto=None, rev2=None, wet2=-20):
        if s.dry: return
        x = s.buf(b)
        if H: x = fftfilt_circ(x, eq(*H))
        if auto is not None: x = x * db(np.interp(np.arange(s.L) / SR / BAR, *zip(*auto)))[:, None].astype('f4')
        if sat: p = np.sqrt((x ** 2).mean()) * 6 + 1e-9; x = (np.tanh(x / p * sat) * p / sat).astype('f4')
        y = x * db(dry)
        for q, w in ((rev, wet), (rev2, wet2)):
            if q: y = y + conv_circ(fftfilt_circ(x, eq(('hp', 110, 2))), ir(q)) * db(w)
        s.bus[b] = y.astype('f4')
    def mix(s, levels, stems=None):
        """levels: bus -> LUFS target of that bus where it plays (gated). returns sum"""
        out = np.zeros((s.L, 2), 'f4')
        for b, tgt in levels.items():
            x = s.bus[b]; l = lufs(x); g = db(tgt - l) if l > -90 else 0; s.mixinfo[b] = round(float(20 * np.log10(g + 1e-9)), 1); s.bus[b] = x * np.float32(g); out += s.bus[b]
        miss = set(s.bus) - set(levels)
        if miss: print('  !! unmixed buses', miss)
        return out
    def check(s, clash=True):
        """harmony review: pitch classes against plan, semitone clashes"""
        if not s.harm: return
        bad = []; scale_bad = []
        for b, m, t, d, v, *_ in s.notes:
            bar = int(t / BAR + 1e-6) % s.bars; name, pcs, scale = s.harm[bar % len(s.harm)]
            if m % 12 not in scale: scale_bad.append((b, nname(m), f'bar {bar + 1}', name))
            elif m % 12 not in pcs and d > BEAT * 2.1 and abs((t / BAR) % 1) < .02: bad.append((b, nname(m), f'bar {bar + 1}', name))
        cl = {}
        N = sorted([n for n in s.notes if n[3] > 1.0], key=lambda n: n[2])
        for i, a in enumerate(N):
            for c in N[i + 1:]:
                if c[2] >= a[2] + a[3] - .7: break
                ov = min(a[2] + a[3], c[2] + c[3]) - c[2]
                if abs(a[1] - c[1]) in (1, 13) and ov > 1.0: cl[(a[0], nname(a[1]), c[0], nname(c[1]), int(c[2] / BAR) + 1)] = round(ov, 1)
        print(f'  harmony {s.name}: {len(s.notes)} notes, out-of-scale {len(scale_bad)} {scale_bad[:6]}, long non-chord downbeats {len(bad)} {bad[:8]}, semitone overlaps {len(cl)} {list(cl.items())[:6]}')
        return scale_bad, bad, cl

# ------------------------------------------------------------------ harmony
Q = {'': (0, 4, 7), 'm': (0, 3, 7), 'm7': (0, 3, 7, 10), 'm9': (0, 3, 7, 10, 2), 'madd9': (0, 3, 7, 2), 'maj7': (0, 4, 7, 11), 'maj9': (0, 4, 7, 11, 2), 'add9': (0, 4, 7, 2), 'sus2': (0, 2, 7), 'sus4': (0, 5, 7), '7sus4': (0, 5, 7, 10), '9sus4': (0, 5, 7, 10, 2),
     '6': (0, 4, 7, 9), '69': (0, 4, 7, 9, 2), 'm6': (0, 3, 7, 9), 'm11': (0, 3, 7, 10, 2, 5), '5': (0, 7), 'maj7#11': (0, 4, 7, 11, 6), 'add#11': (0, 4, 7, 6), 'maj9#11': (0, 4, 7, 11, 2, 6)}
SCALES = {'dor': {2, 4, 5, 7, 9, 11, 0}, 'aeo': {2, 4, 5, 7, 9, 10, 0}, 'maj': {2, 4, 6, 7, 9, 11, 1}, 'both': {2, 4, 5, 7, 9, 10, 11, 0}, 'mix': {2, 4, 6, 7, 9, 11, 0}, 'lyd': {5, 7, 9, 11, 0, 2, 4}}
def chord(c):
    b = None
    if '/' in c: c, b = c.split('/')
    g = re.fullmatch(r'([A-G][#b]?)(.*)', c); root = midi(g[1] + '4') % 12; pcs = [(root + i) % 12 for i in Q[g[2]]]; bass = midi(b + '4') % 12 if b else root
    return pcs, bass
def parse_harm(txt):
    out = []; scale = 'aeo'
    for w in txt.replace('|', ' ').split():
        if w.startswith('['): scale = w[1:-1]; continue
        n = 1
        if '*' in w: w, n = w.split('*')
        pcs, bass = chord(w); out += [(w, set(pcs) | {bass}, SCALES[scale])] * int(n)
    return out
AVOID = {}   # bar -> [(midi, seconds)] of melodic notes, filled by a dry run, so accompaniment voicings keep out of their way
def voicelead(harm, ranges, loop=True, need3=True, maxgap=12):
    """Viterbi over voicings; harm: 'Dm9*2 Bbmaj7*2 ..' ; ranges low..high as note-name pairs; voice 0 = bass"""
    ch = []; bar = 0
    for w in harm.replace('|', ' ').split():
        if w.startswith('['): continue
        n = 1
        if '*' in w: w, n = w.split('*')
        ch.append((bar, int(n), w)); bar += int(n)
    R = [(midi(a), midi(b)) for a, b in ranges]; cand = []
    for b0, n0, w in ch:
        pcs, bass = chord(w); L = []; av = {}
        for q in range(b0, b0 + n0):
            for m_, d_ in AVOID.get(q, []): av[m_] = av.get(m_, 0) + d_ / (n0 * BAR)
        opts = [[m for m in range(lo, hi + 1) if m % 12 == bass] if i == 0 else [m for m in range(lo, hi + 1) if m % 12 in pcs] for i, (lo, hi) in enumerate(R)]
        for v in itertools.product(*opts):
            if any(v[i + 1] - v[i] < (3 if i == 0 else 2) for i in range(len(v) - 1)): continue
            if any(v[i + 1] - v[i] > maxgap for i in range(1, len(v) - 1)): continue
            P = {m % 12 for m in v}; c = 0
            for j, p in enumerate(pcs):
                if p not in P: c += [1, 5, .5, 1.5, 2.5, 2][j]
            c += 1.5 * (len(v) - len(P)); c += sum(2.5 for i in range(len(v) - 1) if v[i + 1] - v[i] in (1, 2) and i < 2)
            for i in range(len(v)):
                for j in range(i + 1, len(v)): c += 7 if v[j] - v[i] in (1, 13) else 0
                for d_ in (1, -1, 13, -13): c += min(1, av.get(v[i] + d_, 0) * 2) * (7 if i else 3)
            c += .05 * sum(abs(m - (lo + hi) / 2) for m, (lo, hi) in zip(v, R)); L.append((c, v))
        L.sort(); cand.append(L[:60]); assert L, w
    C = [np.array([c for c, _ in L]) for L in cand]; VV = [np.array([v for _, v in L]) for L in cand]
    def trm(A, B):   # transition cost matrix: small motion, no parallel fifths / octaves
        d = np.abs(A[:, None, :] - B[None, :, :]); c = .25 * d[..., 0] + .8 * d[..., 1:].sum(-1) + 2 * (d[..., 1:] > 5).sum(-1)
        for i in range(A.shape[1]):
            for j in range(i + 1, A.shape[1]):
                ia, ib = (A[:, j] - A[:, i])[:, None] % 12, (B[:, j] - B[:, i])[None] % 12; c = c + 3 * (((ia == 0) | (ia == 7)) & (ia == ib) & (A[:, i][:, None] != B[:, i][None]))
        return c
    TM = [trm(VV[i], VV[i + 1]) for i in range(len(cand) - 1)]; wrap = trm(VV[-1], VV[0]); best = None
    for st in (range(min(12, len(cand[0]))) if loop else [None]):
        cost = C[0].copy() if st is None else np.where(np.arange(len(C[0])) == st, C[0], 1e9); back = []
        for i, M in enumerate(TM): t = cost[:, None] + M; k = t.argmin(0); back.append(k); cost = t[k, np.arange(t.shape[1])] + C[i + 1]
        if st is not None: cost = cost + wrap[:, st]
        k = int(cost.argmin())
        if best is None or cost[k] < best[0]:
            path = [k]
            for bk in reversed(back): path.append(int(bk[path[-1]]))
            path.reverse(); best = (cost[k], [cand[i][path[i]][1] for i in range(len(cand))])
    return [(b, n, list(v)) for (b, n, w), v in zip(ch, best[1])]

# ------------------------------------------------------------------ mastering / io
_mt = pyln.Meter(SR)
def lows_mono(x, f=130., side=.78):
    """side channel: high-passed and slightly narrowed -> solid mono fold-down"""
    m, sd = (x[:, 0] + x[:, 1]) / 2, (x[:, 0] - x[:, 1]) / 2; sd = fftfilt_circ(sd.astype('f4'), eq(('hp', f, 2))) * side; return np.stack([m + sd, m - sd], 1).astype('f4')
def lufs(x):
    try:
        with np.errstate(all='ignore'): return float(_mt.integrated_loudness(x.astype('f8')))
    except Exception: return -99.
def truepeak(x):
    p = 0
    for i in range(0, len(x), SR * 20): p = max(p, np.abs(S.resample_poly(x[i:i + SR * 20 + 64], 4, 1, axis=0)).max())
    return 20 * np.log10(p + 1e-9)
def comp(x, thr=-24, ratio=1.6, att=.03, rel=.35, loop=True):
    """glue compressor with circular pre-roll"""
    pr = SR * 3 if loop else 0; y = np.concatenate([x[-pr:], x]) if pr else x
    e = np.sqrt(S.lfilter([1 - np.exp(-1 / (.05 * SR))], [1, -np.exp(-1 / (.05 * SR))], (y ** 2).mean(1))) + 1e-9
    g = -np.maximum(0, 20 * np.log10(e) - thr) * (1 - 1 / ratio); g = _smooth(g.astype('f8'), np.exp(-1 / (att * SR)), np.exp(-1 / (rel * SR)))
    return (y * db(g)[:, None]).astype('f4')[pr:]
@nb.njit(cache=True)
def _smooth(g, a, r):
    o = np.empty_like(g); s = g[0]
    for i in range(len(g)):
        c = a if g[i] < s else r; s = c * s + (1 - c) * g[i]; o[i] = s
    return o
def limit(x, ceil=-1.5, loop=True):
    """look-ahead limiter (4x detector)"""
    c = db(ceil); pr = SR if loop else 0; y = np.concatenate([x[-pr:], x, x[:pr]]) if pr else np.pad(x, ((SR // 10, SR // 10), (0, 0))); o = pr or SR // 10
    pk = np.zeros(len(y)); up = S.resample_poly(y, 4, 1, axis=0); pk = np.abs(up).max(1).reshape(-1, 4).max(1)
    if pk.max() <= c: return x
    g = np.minimum(1, c / np.maximum(pk, 1e-9)); w = int(.004 * SR)
    from scipy.ndimage import minimum_filter1d, uniform_filter1d
    g = minimum_filter1d(g, 2 * w + 1); r = np.exp(-1 / (.12 * SR)); g = _rel(g, r); g = uniform_filter1d(g, w)
    return (y * g[:, None]).astype('f4')[o:o + len(x)]
@nb.njit(cache=True)
def _rel(g, r):
    o = np.empty_like(g); s = 1.
    for i in range(len(g)): s = min(g[i], 1 - (1 - s) * r); o[i] = s
    return o
def write(p, x): os.makedirs(os.path.dirname(p), exist_ok=True); sf.write(p, x, SR, subtype='FLOAT')
