"""Kachelbare Reliefdetails (Strukturen 3..28 Texel), die der Shader auf jeder Entfernung in passender Größe wiederverwendet.
R,G = Steigung d h/dx, d h/dy (tan, 0.5 +- 0.5), B = Helligkeitsabweichung (0.5 neutral).  python relief.py -> public/assets/terrain/relief_*.webp"""
import numpy as np, cv2, os
N = 1024; OUT = os.path.join(os.path.dirname(__file__), '../../public/assets/terrain'); F = 'f4'
fy = np.fft.fftfreq(N)[:, None]; fx = np.fft.rfftfreq(N)[None]; fr = np.hypot(fx, fy) + 1e-9
def band(seed, lo, hi, beta=2.6, aniso=None):
    """bandbegrenztes Rauschen, Wellenlängen lo..hi Texel, Amplitudenspektrum ~ f^-beta/2"""
    r = np.random.default_rng(seed); f = np.fft.rfft2(r.standard_normal((N, N))); w = fr ** (-beta / 2) * (1 / (1 + (1 / (hi * fr)) ** 6)) * np.exp(-(fr * lo) ** 4 * .5)
    if aniso: a, k = aniso; u = fx * np.cos(a) + fy * np.sin(a); v = -fx * np.sin(a) + fy * np.cos(a); w = w * np.exp(-(v * k) ** 2)
    x = np.fft.irfft2(f * w, (N, N)); return (x / x.std()).astype(F)
def hipass(h, l): f = np.fft.rfft2(h); return np.fft.irfft2(f * (1 - np.exp(-(fr * l) ** 2)), (N, N)).astype(F)
def craters(h, alb, n, dmin, dmax, dD, seed, fresh=2.4, blk=0.):
    """Einschläge mit Potenzgesetz N(>D) ~ D^-2, Rand unregelmäßig, Alter steuert Tiefe und Rundung"""
    r = np.random.default_rng(seed); u = r.random(n); D = (dmin ** -2 * (1 - u) + dmax ** -2 * u) ** -.5
    for d in np.sort(D)[::-1]:
        c = r.random(2) * N; R = d / 2; e = int(R * 2.6) + 2; ix = np.arange(int(c[0]) - e, int(c[0]) + e + 1); iy = np.arange(int(c[1]) - e, int(c[1]) + e + 1); X, Y = np.meshgrid(ix - c[0], iy - c[1]); th = np.arctan2(Y, X); p = r.random(3) * 6.28
        q = np.hypot(X, Y) / R / (1 + .07 * np.sin(2 * th + p[0]) + .06 * np.sin(3 * th + p[1]) + .035 * np.sin(5 * th + p[2])); f = r.random() ** fresh; dep = d * dD * (.12 + .88 * f); rim = dep * (.1 + .16 * f); k = (dep + rim) * (.12 + .9 * (1 - f) ** 2)
        a = -dep + (dep + rim) * q * q; b = rim * np.clip((2.4 - q) / 1.4, 0, 1) ** 2 / np.maximum(q, .4) ** 3; g = np.maximum(k - abs(a - b), 0); z = np.minimum(a, b) - g * g / (4 * k); z[q > 2.4] = 0
        J = np.ix_(iy % N, ix % N); h[J] += z; alb[J] += f ** 3 * np.where(q < 1, .55, .5 * np.clip((2.4 - q) / 1.4, 0, 1) ** 2) - .08 * (1 - f) * (q < .8)
def save(name, h, alb, rms):
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / 2; gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / 2; s = np.sqrt((gx * gx + gy * gy).mean()); k = rms / s; gx *= k; gy *= k
    c = np.clip((h - cv2.GaussianBlur(np.tile(h, (3, 3)), (0, 0), 5)[N:2*N, N:2*N]) * k * .12, -.35, .35)   # Kuppen heller, Mulden dunkler
    a = np.clip(alb - alb.mean(), -1, 1) * .5 + c * .35; img = np.stack([gx * .5 + .5, gy * .5 + .5, a * .5 + .5], -1); img = np.clip(img * 255 + np.random.default_rng(0).uniform(0, 1, (N, N, 1)), 0, 255).astype('u1')
    p = f'{OUT}/relief_{name}.webp'; cv2.imwrite(p, img[..., ::-1], [cv2.IMWRITE_WEBP_QUALITY, 93]); print(name, 'k', round(float(k), 2), 'max', round(float(np.percentile(np.hypot(gx, gy), 99.5)), 2), os.path.getsize(p) // 1024, 'KB')
    S = np.array([-.75, .2, .42]); S /= np.linalg.norm(S); n = 1 / np.sqrt(1 + gx * gx + gy * gy); nl = np.maximum((-gx * S[0] - gy * S[1] + S[2]) * n, 0); cv2.imwrite(os.environ.get('PREV', '/tmp') + f'/relief_{name}.png', np.clip((nl * (1 + a) * 1.3) ** .45 * 200, 0, 255).astype('u1'))
os.makedirs(OUT, exist_ok=True)
def clods(h, a, n, dmin, dmax, seed, alb=.25):
    """Krümel und halb vergrabene Steinchen: einzelne Buckel statt Rauschen (flaches Rauschen zerläuft im Schrägblick zu Schlieren)"""
    r = np.random.default_rng(seed); u = r.random(n); D = (dmin ** -2.4 * (1 - u) + dmax ** -2.4 * u) ** (-1 / 2.4)
    for d in D:
        c = r.random(2) * N; R = d / 2; e = int(R * 1.4) + 2; ix = np.arange(int(c[0]) - e, int(c[0]) + e + 1); iy = np.arange(int(c[1]) - e, int(c[1]) + e + 1); X, Y = np.meshgrid(ix - c[0], iy - c[1]); t = r.random() * 3.14; q = r.uniform(.65, 1); x = X * np.cos(t) + Y * np.sin(t); y = (Y * np.cos(t) - X * np.sin(t)) / q
        g = np.clip(1.25 - np.maximum(np.hypot(x, y), .8 * (abs(x) + abs(y)) * .95) / R, 0, 1); g = np.minimum(g * 1.7, 1); J = np.ix_(iy % N, ix % N); h[J] = np.maximum(h[J], h[J] + g * d * r.uniform(.16, .34)); a[J] += g * r.uniform(-.6, 1) * alb
# Regolith: Gleichgewicht kleiner Einschläge, Krümel; nur wenig weiche Wellen
h = band(1, 8, 60, 3.4) * .30; a = band(2, 10, 60, 2.4) * .05; craters(h, a, 17000, 3.4, 40, .15, 3, fresh=3.2); craters(h, a, 60, 7, 18, .2, 4, fresh=.25); clods(h, a, 5200, 2.6, 9, 5); save('crater', hipass(h, 60), a, .20)
# Eis: feine Rücken und Klüfte in mehreren Richtungen, körnige Buckel
h = band(11, 4, 30, 3.) * .5; a = band(12, 6, 60, 2.2) * .08
for i, (ang, s) in enumerate([(.3, 1.), (1.4, .8), (2.5, .9), (.9, .6), (2.0, .5)]):
    v = band(20 + i, 6, 34, 2.4, (ang, 110)); w = np.clip(band(40 + i, 40, 200, 2.) + .2, 0, 1.2); cr = np.exp(-(v / .13) ** 2); sh = np.exp(-((abs(v) - .38) / .2) ** 2); h += s * w * (1.3 * sh - 1.5 * cr); a += w * (.12 * sh - .3 * cr) * s
b = band(60, 4, 16, 2.); h += np.clip(b - .9, 0, 1.5) * 1.6; a += np.clip(b - .9, 0, 1) * .25; save('ice', hipass(h, 46), a, .22)
# Gestein/Sand: Blöcke und Platten zwischen glatteren Decken; keine Rippeln, denn die Kachel gilt für alle Maßstäbe
h = band(71, 4, 34, 2.8) * .5; a = band(72, 6, 60, 2.2) * .09; m = 1 / (1 + np.exp(-(band(73, 30, 160, 2.4)) * 4))
b = band(74, 3.6, 14, 1.8); bl = np.clip((b - .75) / .25, 0, 1); bl = bl * bl * (3 - 2 * bl); h += m * bl * (1.1 + .5 * b); a += m * bl * band(75, 8, 30, 1.5) * .28; p = band(76, 7, 26, 2.); pl = np.clip((p - .1) / .12, 0, 1); h += m * pl * .9; a += m * pl * .12
h += (1 - m) * (.3 * band(77, 4, 14, 2.2) + .35 * np.clip(band(79, 10, 34, 2.6) - .5, 0, 2)); craters(h, a, 700, 4, 22, .13, 78); save('rock', hipass(h, 46), a, .19)
