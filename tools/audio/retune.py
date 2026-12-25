"""Pitch-track the solo strings, remove slow intonation drift (keep vibrato), store corrected samples + vibrato stats."""
import json, sys, numpy as np
from scipy import signal as S
from samplelib import CACHE, SR, hz
from engine import cubic
def track(m, f, hop=480):
    P = SR / f; W = int(max(4 * P, .045 * SR)); lo, hi = int(P * .93), int(P * 1.07) + 2
    n = (len(m) - W - hi - 2) // hop; out = np.zeros(max(n, 1)); q = np.zeros(max(n, 1))
    sos = S.butter(2, [f * .7, min(f * 6, 20000)], 'band', fs=SR, output='sos'); m = S.sosfiltfilt(sos, m)
    for i in range(n):
        a = m[i * hop:i * hop + W]; L = np.arange(lo, hi + 1)
        c = np.array([np.dot(a, m[i * hop + l:i * hop + l + W]) / (np.linalg.norm(m[i * hop + l:i * hop + l + W]) + 1e-9) for l in L]) / (np.linalg.norm(a) + 1e-9)
        k = int(np.argmax(c)); 
        d = 0
        if 0 < k < len(c) - 1: y0, y1, y2 = c[k - 1:k + 2]; d = .5 * (y0 - y2) / (y0 - 2 * y1 + y2 - 1e-12)
        out[i] = 1200 * np.log2(P / (L[k] + d)); q[i] = c[k]
    return out, q
def run(sid):
    M = json.load(open(f'{CACHE}/{sid}.json')); Z = np.load(f'{CACHE}/{sid}.npz'); out = {}; keep = []
    for z in M['zones']:
        x = Z[z['k']]; c, q = track(x.mean(1).astype('f8'), hz(z['midi']))
        good = q > .8
        if good.sum() < 30: print('drop', z['name'], z['midi']); continue
        i = np.arange(len(c)); c = np.interp(i, i[good], c[good]); c = S.medfilt(c, 5)
        slow = S.savgol_filter(np.pad(c, 60, 'edge'), 101, 2)[60:-60]; sos = S.butter(2, 1.6, fs=100, output='sos'); slow = S.sosfiltfilt(sos, np.pad(c, 100, 'edge'))[100:-100]
        fast = c - slow; f, P = S.periodogram(fast[20:-20], 100); vb = (f > 4) & (f < 7.5); pk = f[vb][np.argmax(P[vb])]; depth = np.sqrt(2 * P[vb].sum() * f[1])
        cents = np.interp(np.arange(len(x)) / 480, i + 2, slow); rate = 2 ** (-cents / 1200); pos = np.cumsum(rate) - rate[0] + 1; pos = pos[pos < len(x) - 4]
        out[z['k']] = cubic(x, pos, np.zeros((len(pos), 2), 'f4')); z['orig_cents'] = float(np.median(slow)); z['cents'] = 0.; z['vib'] = [float(pk), float(depth)]; z['drift'] = float(slow.max() - slow.min()); keep.append(z)
        c2, q2 = track(out[z['k']].mean(1).astype('f8'), hz(z['midi'])); z['resid'] = float(np.median(c2[q2 > .8]))
    M['zones'] = keep; np.savez(f'{CACHE}/{sid}.npz', **out); json.dump(M, open(f'{CACHE}/{sid}.json', 'w'), indent=0)
    for v in sorted({z['vel'] for z in keep}):
        zz = [z for z in keep if z['vel'] == v]; print(sid, 'vel', v, len(zz), 'vib depth median', round(np.median([z['vib'][1] for z in zz]), 1), 'c @', round(np.median([z['vib'][0] for z in zz]), 1), 'Hz  drift med/max', round(np.median([z['drift'] for z in zz])), round(max(z['drift'] for z in zz)), 'orig cents', round(np.median([z['orig_cents'] for z in zz])), 'resid max', round(max(abs(z['resid']) for z in zz), 1))
for s in sys.argv[1:]: run(s)
