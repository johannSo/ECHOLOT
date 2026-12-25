"""pre-master -> master: tonal balance, macro dynamics, glue, true-peak limit, loudness target. Stems share one gain curve."""
import sys, numpy as np
from scipy import signal as S
from engine import SR, BAR, db, eq, fftfilt_circ, lows_mono, comp, limit, lufs, truepeak, load, write
from music import TR, OUT
def band(x, a, b): f, P = S.welch(x.mean(1), SR, nperseg=16384); return 10 * np.log10(P[(f >= a) & (f < b)].sum() + 1e-14)
def macro(x, dyn, loop):
    """expand the arrangement's own loudness contour (4-bar smoothing) to a target range, at most +-3 dB"""
    h = SR // 10; q = len(x) // h; e = 10 * np.log10((x[:q * h].mean(1).reshape(q, h) ** 2).mean(1) + 1e-9); w = np.hanning(int(4 * BAR * 10)); w /= w.sum(); p = len(w); ee = np.concatenate([e[-p:], e, e[:p]]) if loop else np.pad(e, p, 'edge'); r = np.convolve(ee, w, 'same')[p:-p]
    d = np.percentile(r, 97) - np.percentile(r, 8); k = np.clip(dyn / max(d, .5) - 1, 0, 1.6); g = np.clip((r - np.percentile(r, 75)) * k, -4, 1.5); t = np.arange(len(x)) / h - .5; return db(np.interp(t, np.arange(-1, q + 1), np.concatenate([g[-1:], g, g[:1]] if loop else [g[:1], g, g[-1:]]))).astype('f4'), d
def master(name):
    d = TR[name]; gain = G = None
    for st_ in d['stems']:
        fn = name if st_ == 'base' else f'{name}_{st_}'; x = load(f'{OUT}/pre/{fn}.wav'); x = fftfilt_circ(x, eq(('hp', 28, 2), ('ls', 120, .5))); x = lows_mono(x)
        r = max(band(x, 160, 315), band(x, 315, 630)); p1, p2 = band(x, 2500, 5000) - r, band(x, 5000, 10000) - r
        a = float(np.clip(-17 - p1, 0, 5)); b = float(np.clip(-29 - p2 - a, 0, 7)); x = fftfilt_circ(x, eq(('hs', 2400, a), ('hs', 6000, b), ('pk', 300, -1.2, .7)))
        if not d['loop']: k = int(.02 * SR); x[:k] *= np.linspace(0, 1, k)[:, None]; k = int(2.0 * SR); x[-k:] *= (np.cos(np.linspace(0, np.pi / 2, k)) ** 2)[:, None]
        if G is None: G, mc = macro(x, 6.5, d['loop']) if len(x) > 40 * SR else (np.ones(len(x), 'f4'), 0)
        x = x * G[:, None]; l = lufs(x); x = comp(x * db(-20 - l), -21, 1.35, loop=d['loop'])
        if gain is None: gain = db(d['lu'] - lufs(x))
        else: gain = db(d['lu'] - 1.5 - lufs(x))
        x = limit((x * gain).astype('f4'), -2.0, loop=d['loop']); write(f'{OUT}/{fn}.wav', x)
        print(f'   {fn}: {lufs(x):.1f} LUFS, TP {truepeak(x):.1f}, corr {np.corrcoef(x[:, 0], x[:, 1])[0, 1]:.2f}, shelf +{a:.1f}/+{b:.1f} dB, contour {mc:.1f} dB', flush=True)
if __name__ == '__main__':
    for n in (sys.argv[1:] or TR): master(n)
