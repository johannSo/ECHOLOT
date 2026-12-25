"""Tileable living-tissue detail maps. Usage: python bake_detail.py <outdir>
flesh_detail.webp : R canal network, G granules (nerve cells / pigment grains), B crossing fibres
flesh_normal.webp : RG tangent normal, B low frequency blotches
"""
import sys, numpy as np, cv2
from scipy.spatial import cKDTree
from scipy.ndimage import gaussian_filter
from PIL import Image
out = sys.argv[1]; N = 2048; M = 1024
rs = np.random.default_rng(11)

def periodic_noise(n, beta, seed, lo=2):
    r = np.random.default_rng(seed)
    f = np.fft.fft2(r.standard_normal((n, n)))
    k = np.hypot(np.fft.fftfreq(n)[:, None] * n, np.fft.fftfreq(n)[None] * n); k[0, 0] = 1
    amp = k ** (-beta); amp[k < lo] = 0
    a = np.real(np.fft.ifft2(f * amp)); return (a - a.mean()) / a.std()

def voronoi_edges(npts, warp, seed, n=N):
    r = np.random.default_rng(seed); p = r.random((npts, 2))
    for _ in range(3):  # a few Lloyd steps: even, organic cells
        q = np.concatenate([p + [i, j] for i in (-1, 0, 1) for j in (-1, 0, 1)]); s = r.random((npts * 60, 2))
        k = cKDTree(q).query(s)[1]; own = k % npts; off = q[k] - p[own]; w = s - off
        c = np.maximum(np.bincount(own, minlength=npts), 1); p = (np.stack([np.bincount(own, w[:, a], npts) for a in (0, 1)], -1) / c[:, None]) * .8 + p * .2; p %= 1
    q = np.concatenate([p + [i, j] for i in (-1, 0, 1) for j in (-1, 0, 1)])
    t = cKDTree(q); g = (np.mgrid[0:n, 0:n].transpose(1, 2, 0) + .5) / n
    g = g + warp * np.stack([periodic_noise(n, 2.4, seed + 1, 3), periodic_noise(n, 2.4, seed + 2, 3)], -1)
    d, _ = t.query(g.reshape(-1, 2), k=2)
    d = (d[:, 1] - d[:, 0]).reshape(n, n) * np.sqrt(npts); return d

def strokes(count, lmin, lmax, width, angle_fn, wob, seed, gain=(.3, 1)):
    r = np.random.default_rng(seed); acc = np.zeros((N, N), np.float32)
    for _ in range(count):
        L = r.uniform(lmin, lmax) * N; a = angle_fn(r); n = 26
        th = a + np.cumsum(r.normal(0, wob, n)); step = L / n
        pts = np.cumsum(np.stack([np.cos(th), np.sin(th)], -1) * step, 0) + r.random(2) * N
        g = r.uniform(*gain); lo = np.floor(pts.min(0) / N).astype(int); hi = np.floor(pts.max(0) / N).astype(int)
        for ix in range(lo[0], hi[0] + 1):
            for iy in range(lo[1], hi[1] + 1):
                q = pts - [ix * N, iy * N]
                x0, y0 = np.maximum(np.floor(q.min(0)) - 6, 0).astype(int); x1, y1 = np.minimum(np.ceil(q.max(0)) + 6, N).astype(int)
                if x1 - x0 < 2 or y1 - y0 < 2: continue
                t = np.zeros((y1 - y0, x1 - x0), np.uint8)
                cv2.polylines(t, [np.round((q - [x0, y0]) * 16).astype(np.int32)], False, 255, width, cv2.LINE_AA, 4)
                acc[y0:y1, x0:x1] += t.astype(np.float32) / 255 * g
    return acc

e1 = voronoi_edges(26, .018, 3); e2 = voronoi_edges(190, .008, 7); e3 = voronoi_edges(1100, .003, 9)
canal = np.exp(-(e1 / .035) ** 2) * (.45 + .55 * (periodic_noise(N, 2, 20) > -.7)) + .5 * np.exp(-(e2 / .07) ** 2) * (.4 + .6 * (periodic_noise(N, 1.5, 21) > -.4)) + .22 * np.exp(-(e3 / .13) ** 2)
canal = np.clip(gaussian_filter(canal, 1.6, mode='wrap'), 0, 1)

gran = np.zeros((N, N), np.float32); yy, xx = np.mgrid[-14:15, -14:15]
dens = periodic_noise(N, 1.6, 31)
for i in range(5200):
    x, y = rs.integers(0, N, 2)
    if dens[y, x] < rs.normal(-.2, .8): continue
    s = rs.lognormal(.55, .45); s = min(s, 5.5); b = rs.uniform(.35, 1)
    k = b * np.exp(-((xx ** 2 + yy ** 2) / (2 * s * s)) ** 1.6)
    iy = (np.arange(-14, 15) + y) % N; ix = (np.arange(-14, 15) + x) % N
    gran[np.ix_(iy, ix)] = np.maximum(gran[np.ix_(iy, ix)], k)

fib = strokes(1500, .25, .9, 1, lambda r: (.52 if r.random() < .5 else -.52) + r.normal(0, .12), .03, 41, (.15, .6))
fib += strokes(260, .5, 1.4, 2, lambda r: r.normal(0, .1), .025, 42, (.25, .8))
fib = 1 - np.exp(-fib * .9)

height = -.8 * gaussian_filter(canal, 3, mode='wrap') + .9 * gaussian_filter(gran, 1.5, mode='wrap') + .35 * gaussian_filter(fib, 1.2, mode='wrap') + .10 * periodic_noise(N, 1.5, 51, 6)
gy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 3.2; gx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 3.2
n = 1 / np.sqrt(gx ** 2 + gy ** 2 + 1); nx, ny = -gx * n, -gy * n
bl = periodic_noise(N, 1.9, 61); bl = np.clip(.5 + bl * .19, 0, 1)

def save(chs, name, q):
    im = np.stack([cv2.resize(c.astype(np.float32), (M, M), interpolation=cv2.INTER_AREA) for c in chs], -1)
    Image.fromarray((np.clip(im, 0, 1) * 255 + .5).astype(np.uint8)).save(f'{out}/{name}.webp', quality=q, method=6)
save([canal, gran, fib], 'flesh_detail', 88); save([nx * .5 + .5, ny * .5 + .5, bl], 'flesh_normal', 90)
