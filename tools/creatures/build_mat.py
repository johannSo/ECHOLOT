"""Rostschleier (mars_mat): tileable growth textures from a reaction diffusion system.
Usage: python build_mat.py <tex_out_dir>. mars_mat.webp 1024^2: R wrinkle height, G vein network, B growth threshold (large scale)."""
import sys, numpy as np, cv2
from PIL import Image
N = 512; r = np.random.default_rng(12)
KL = np.array([[1, 4, 1], [4, -20, 4], [1, 4, 1]], 'f4') / 20; cv2.setNumThreads(1)
def lap(a): b = np.empty((N + 2, N + 2), 'f4'); b[1:-1, 1:-1] = a; b[0, 1:-1] = a[-1]; b[-1, 1:-1] = a[0]; b[:, 0] = b[:, -2]; b[:, -1] = b[:, 1]; return cv2.filter2D(b, -1, KL)[1:-1, 1:-1]
def noise(beta, seed, lo=1, hi=1e9):
    q = np.random.default_rng(seed); f = np.fft.fft2(q.standard_normal((N, N))); k = np.hypot(*np.meshgrid(np.fft.fftfreq(N) * N, np.fft.fftfreq(N) * N)); k[0, 0] = 1; a = np.where((k >= lo) & (k <= hi), k ** -beta, 0); x = np.fft.ifft2(f * a).real; return (x - x.mean()) / x.std()
def norm(a, p=1): lo, hi = np.percentile(a, [p, 100 - p]); return np.clip((a - lo) / (hi - lo), 0, 1)
var = norm(noise(1.6, 4)); F = .030 + .014 * var; K = .0575 + .0035 * norm(noise(1.6, 5))     # local parameters: folds here, pits there
u = np.ones((N, N), 'f4'); v = np.zeros((N, N), 'f4'); s = r.random((N, N)) > .985; s = cv2.dilate(s.astype('f4'), np.ones((5, 5))); u -= .5 * s; v += .3 * s; F = F.astype('f4'); K = K.astype('f4')
for i in range(5200): uvv = u * v * v; u += .21 * 1.5 * lap(u) - uvv + F * (1 - u); v += .105 * 1.5 * lap(v) + uvv - (F + K) * v
# bend everything with a flow field so that no lattice direction survives
yy, xx = np.mgrid[0:N, 0:N].astype('f4'); wx, wy = (sum(a * noise(1.4, q + s, lo, hi) for a, lo, hi, q in ((15, 1, 6, 0), (3.2, 6, 22, 100))).astype('f4') for s in (41, 42))
def bend(a): P = 80; return cv2.remap(np.pad(a.astype('f4'), P, mode='wrap'), xx + wx + P, yy + wy + P, cv2.INTER_CUBIC)
v = bend(v)
up = lambda a: cv2.resize(np.pad(a, 8, mode='wrap').astype('f4'), None, fx=2, fy=2, interpolation=cv2.INTER_CUBIC)[16:-16, 16:-16]
wr = up(norm(v)); w2 = up(np.roll(norm(v), (131, 77), (0, 1)).T)                              # second octave: same folds, transposed and halved
half = np.tile(cv2.resize(w2, (N, N), interpolation=cv2.INTER_AREA), (2, 2)); fine = up(norm(noise(1.1, 9, 14))); h = .62 * cv2.GaussianBlur(np.pad(wr, 16, mode='wrap'), (0, 0), 2.0)[16:-16, 16:-16] + .22 * half + .16 * fine
# veins: ridged noise warped twice
def ridged(seed, lo, hi): a = noise(.9, seed, lo, hi); return np.exp(-(a / .16) ** 2)
ve = up(np.maximum(ridged(21, 3, 14), .6 * ridged(22, 8, 40)))
th = up(norm(noise(1.9, 31, 1, 60)))
im = (np.clip(np.stack([norm(h, .2), ve, th], -1), 0, 1) * 255 + .5).astype(np.uint8); Image.fromarray(im).save(sys.argv[1] + '/mars_mat.webp', quality=88, method=6)
if len(sys.argv) > 2: Image.fromarray(im).save(sys.argv[2])
