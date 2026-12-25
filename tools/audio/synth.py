"""Synthesised layers shared by score and sfx: heartbeat, field voices, breath, noise."""
import numpy as np
from scipy import signal as S
from engine import SR, db, hz, conv_circ, fftfilt_circ, eq, ir, stretch, load, BASE
R = np.random.default_rng
def T(d): return np.arange(int(d * SR)) / SR
def st(x, w=0., seed=0):
    if x.ndim == 2: return x.astype('f4')
    return np.stack([x, x], 1).astype('f4')
def sos(x, kind, f, order=2):
    return S.sosfilt(S.butter(order, np.array(f) if np.ndim(f) else min(f, SR * .48), kind, fs=SR, output='sos'), x, axis=0)
def noise(d, seed=0, color=0., ch=1):
    """color exponent: 0 white, 1 pink, 2 brown"""
    n = int(d * SR); r = R(seed); X = np.fft.rfft(r.standard_normal((n, ch)), axis=0); f = np.maximum(np.fft.rfftfreq(n, 1 / SR), 18); X *= (f ** (-color / 2))[:, None]
    y = np.fft.irfft(X, n, axis=0); y /= y.std() + 1e-12; return y[:, 0] if ch == 1 else y
def adsr(n, a, d, curve=5.): t = np.arange(n) / SR; return np.minimum(1, t / max(a, 1e-4)) ** 1.5 * np.exp(-np.maximum(0, t - a) / d)
def lfo(n, f, seed=0, depth=1.):
    """slow periodic random curve in n samples, 0 mean, |.|<=~1"""
    r = R(seed); k = max(1, int(round(f * n / SR))); t = np.arange(n) / n * 2 * np.pi; y = np.zeros(n)
    for h in range(1, 5): y += np.sin(t * max(1, round(k * h * .7)) + r.uniform(0, 7)) / h ** .8
    return depth * y / (np.abs(y).max() + 1e-9)

def beat(kind, seed=0):
    """heartbeat voices, tuned around D. lub, dub = Mika/Nereus; third = Enceladus; deep = Titan"""
    r = R(seed)
    if kind == 'lub': d, f0, f1, dec, a, k = .62, 104, 55., .115, .006, 1.0
    elif kind == 'dub': d, f0, f1, dec, a, k = .45, 128, 73.4, .075, .004, .72
    elif kind == 'deep': d, f0, f1, dec, a, k = 1.9, 44, 36.7, .52, .07, 1.1
    elif kind == 'third':
        t = T(.7); y = sum(g * np.sin(2 * np.pi * f * t + p) * np.exp(-t / tau) for f, g, tau, p in ((220, .6, .07, 0), (440, .35, .09, 1), (587.3, .3, .13, 2), (1174.7, .10, .10, 1), (1760, .04, .05, 0)))
        y *= np.minimum(1, t / .004); return st(y + .15 * sos(noise(.7, seed), 'low', 500) * np.exp(-t / .02)) * .45
    t = T(d); f = f1 + (f0 - f1) * np.exp(-t / .03); ph = 2 * np.pi * np.cumsum(f) / SR; e = adsr(len(t), a, dec)
    y = np.sin(ph) + .42 * np.sin(2 * ph + .4) * np.exp(-t / dec) + .2 * np.sin(3 * ph + 1) * np.exp(-t / dec / .7)
    y = np.tanh(1.7 * y * e) + .22 * sos(noise(d, seed + 5, 1), 'low', 240) * e
    # overtones + felt knock so that the beat also reads on small speakers that cannot move below 150 Hz
    h = sos(np.tanh(5 * np.sin(ph + .3) * e) + .5 * np.tanh(4 * np.sin(2 * ph) * e), 'band', [150, 700], 2); kn = sos(noise(d, seed + 9, .8), 'band', [170, 520], 2) * np.exp(-t / (.022 if kind != 'deep' else .14)) * np.minimum(1, t / a)
    y = y + .85 * h * np.exp(-t / (dec * 1.4)) + 1.1 * kn
    return st(y * k * .55)

def field_note(m, dur, seed=0, bright=.5, beatrate=.9, chirp=0., att=.7, rel=1.4, glide=None, pulses=0.):
    """'Singer' voice: standing electric field made audible - near-sinusoidal carriers of several animals beating against
    each other, soft odd/even harmonic drift, formant-like conduction resonances. Not a whale: no vocal tract sweep."""
    r = R(seed); n = int((dur + rel) * SR); t = np.arange(n) / SR; f = hz(m) * np.ones(n)
    if glide is not None: f = f * 2 ** ((glide - m) / 12 * np.exp(-t / .28))
    if chirp:
        for c in r.uniform(.3, max(.4, dur - .3), max(1, int(dur / 3))): f = f * 2 ** (chirp / 12 * np.exp(-((t - c) / .06) ** 2) * (t > 0))
    f = f * 2 ** (.05 / 12 * lfo(n, .4, seed + 1)); out = np.zeros((n, 2)); nv = 4
    for v in range(nv):
        det = (v - (nv - 1) / 2) * beatrate / hz(m) * 1.0; ph = 2 * np.pi * np.cumsum(f * (1 + det)) / SR + r.uniform(0, 7); y = np.zeros(n); am = .75 + .25 * lfo(n, .23, seed + v * 7)
        for h in range(1, 11):
            fh = hz(m) * h
            if fh > 9000: break
            form = 1 + 1.4 * np.exp(-((np.log2(fh / 430)) * 1.6) ** 2) + .9 * np.exp(-((np.log2(fh / 1250)) * 2.1) ** 2)
            y += np.sin(h * ph + r.uniform(0, 7)) * form * h ** (-2.35 + 1.1 * bright) * (1 + .5 * lfo(n, .5, seed + 31 * h + v))
        p = .5 + .38 * (v / (nv - 1) * 2 - 1); out[:, 0] += y * am * np.cos(p * np.pi / 2); out[:, 1] += y * am * np.sin(p * np.pi / 2)
    if pulses:
        pr = 23 * 2 ** (.6 * lfo(n, .3, seed + 9)); pm = (.5 + .5 * np.cos(2 * np.pi * np.cumsum(pr) / SR)) ** 6; out *= (1 - pulses + pulses * 2.2 * pm)[:, None]
    e = np.minimum(1, t / att) ** 1.3 * np.where(t > dur, np.cos(np.clip((t - dur) / rel, 0, 1) * np.pi / 2) ** 2, 1); out *= e[:, None]
    return (out / 6).astype('f4')

def breath(n, period=4.8, seed=0, lo=250, hi=1600):
    """slow breath-like noise swells, periodic in n samples (in, out, rest)"""
    k = max(1, round(n / SR / period)); u = (np.arange(n) / n * k) % 1; e = np.where(u < .3, np.sin(u / .3 * np.pi / 2) ** 2, np.where(u < .72, np.cos((u - .3) / .42 * np.pi / 2) ** 2, 0))
    x = noise(n / SR, seed, .6, 2); a = fftfilt_circ(x.astype('f4'), eq(('hp', lo, 2), ('lp', hi, 2), ('pk', 620, 7, 2.4))); b = fftfilt_circ(x.astype('f4'), eq(('hp', lo * 1.6, 2), ('lp', hi * 1.9, 2), ('pk', 1150, 7, 2.6)))
    w = np.clip(1 - u / .5, 0, 1)[:, None]; return ((a * (1 - w) + b * w) * e[:, None]).astype('f4')

def tuned(x, notes, q=60, mix=.8):
    """pull an inharmonic source (bowed metal, tam-tam) towards given pitches by circular comb-like resonances"""
    n = len(x); X = np.fft.rfft(x, axis=0); f = np.fft.rfftfreq(n, 1 / SR); H = np.zeros_like(f)
    for m in notes:
        for h in range(1, 9):
            c = hz(m) * h
            if c < 12000: bw = max(1.2, c / q); H += h ** -.35 / (1 + ((f - c) / bw) ** 2)
    H /= H.max(); return np.fft.irfft(X * (mix * H + (1 - mix) * .25)[:, None], n, axis=0).astype('f4')
def perc(name):
    x = load(f'{BASE}/perc/{name}'); k = 72; x[:k] *= np.linspace(0, 1, k)[:, None]; return x   # 1.5 ms: some samples start on a step
