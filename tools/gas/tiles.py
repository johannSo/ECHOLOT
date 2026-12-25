"""Kachelbare Strukturtexturen fuer Wolken und Gasriesen (public/assets/gas).
turb.webp   RGB: R,G = zwei passive Tracer einer 2D-Turbulenzsimulation (Navier-Stokes, spektral), B = Wirbelstaerke
clouds.webp Graubild 1024x3072, untereinander: R = Cumulus-Zellen, G = Cirrus-Fasern, B = Schichtwolken-Rauschen
noise128.bin.gz: 128^3 uint8 Perlin-Worley (periodisch)
Aufruf: tiles.py <projekt> <vorschauordner> [turb|clouds|noise ...]"""
import sys, os, gzip, numpy as np, cv2
from scipy import fft as F
P, LOOK = sys.argv[1:3]; what = sys.argv[3:] or ['turb', 'clouds', 'noise']; O = P + '/public/assets/gas/'; os.makedirs(O, exist_ok=True); os.makedirs(LOOK, exist_ok=True)
rng = np.random.default_rng(7)
def eq(x):  # Histogramm angleichen (weich): Rang -> [0,1], dann leicht zur Glocke
    r = np.empty(x.size, 'f4'); r[np.argsort(x, axis=None)] = np.linspace(0, 1, x.size, dtype='f4'); return r.reshape(x.shape)
def u8(x): return np.clip(np.round(x * 255 + rng.random(x.shape) - .5), 0, 255).astype('u1')
def spec(n, f0, f1, beta, ax=1., ay=1.):
    h = F.rfft2(rng.standard_normal((n, n)).astype('f4')); fy = np.fft.fftfreq(n) * n; fx = np.fft.rfftfreq(n) * n; f = np.hypot(fy[:, None] * ay, fx[None] * ax) + 1e-6
    a = f ** (-beta / 2) * np.exp(-(f0 / f) ** 4) * np.exp(-(f / f1) ** 4); a[0, 0] = 0; o = F.irfft2(h * a, s=(n, n)).astype('f4'); return (o - o.mean()) / o.std()

if 'turb' in what:
    # Wirbelfeld: Navier-Stokes 256^2 (pseudospektral, RK2); Tracer: semi-Lagrange auf 1024^2 mit kubischer Interpolation
    n, N = 256, 1024; ky = (np.fft.fftfreq(n) * n).astype('f4')[:, None]; kx = (np.fft.rfftfreq(n) * n).astype('f4')[None]; k2 = kx * kx + ky * ky; k2i = np.where(k2 > 0, 1 / np.maximum(k2, 1), 0).astype('f4'); kk = np.sqrt(k2); dea = np.maximum(abs(kx), abs(ky)) < n / 3; fil = (np.exp(-36 * (kk / (n * .47)) ** 12) * dea).astype('f4')
    ifft = lambda a: F.irfft2(a, s=(n, n)); y, x = np.mgrid[0:n, 0:n].astype('f4') / n; v = spec(n, 3, 10, 1.) * 1.0
    for i in range(26):
        cx, cy = rng.random(2); r = rng.uniform(.012, .038); dx = (x - cx + .5) % 1 - .5; dy = (y - cy + .5) % 1 - .5; v += rng.choice([-1, 1]) * 5 * np.exp(-(dx * dx + dy * dy) / (r * r))
    w = F.rfft2((v - v.mean()).astype('f4')); f0 = F.rfft2(spec(n, 8, 13, .5)); base = [spec(N, 2, 8, 1.4), spec(N, 4, 16, 1.0)]; T = [b.copy() for b in base]; Y, X = np.mgrid[0:N, 0:N].astype('f4')
    def vel(w): p = -w * k2i; return ifft(-1j * ky * p), ifft(1j * kx * p)
    def rhs(w): u, vv = vel(w); return -F.rfft2(u * ifft(1j * kx * w) + vv * ifft(1j * ky * w)) * dea, u, vv
    E0 = None; steps = int(os.environ.get('STEPS', 1500)); t = 0; PAD = 24
    wrapim = lambda a: np.pad(a, PAD, mode='wrap')
    for s in range(steps):
        d, u, vv = rhs(w); um = max(abs(u).max(), abs(vv).max()); dt = .45 * 2 * np.pi / n / um; d2, u2, v2 = rhs(w + dt * .5 * d); w = (w + dt * d2) * fil; t += dt
        up = lambda a: cv2.resize(np.pad(a, 4, mode='wrap'), None, fx=N // n, fy=N // n, interpolation=cv2.INTER_CUBIC)[4 * N // n:-4 * N // n, 4 * N // n:-4 * N // n]
        k = dt * N / (2 * np.pi); mx, my = (X - up(u2) * k + PAD).astype('f4'), (Y - up(v2) * k + PAD).astype('f4')
        for i in range(2): q = wrapim(T[i]); q = q + .17 * (cv2.GaussianBlur(q, (3, 3), .85) - q); T[i] = cv2.remap(q, mx, my, cv2.INTER_CUBIC); T[i] += (base[i] - T[i]) * dt * .055
        if s % 10 == 0: e = float((abs(w) ** 2 * k2i).sum()); E0 = E0 or e; w = w * (E0 / e) ** .25 + f0 * .02 * (abs(w).std() / abs(f0).std())
        if s % 250 == 249 or s == steps - 1:
            print(s, round(t, 2), um, flush=True); z = cv2.resize(ifft(w), (N, N), interpolation=cv2.INTER_CUBIC); q = []
            for a in T: a = a + .6 * (a - cv2.GaussianBlur(a, (0, 0), 1.2, borderType=cv2.BORDER_WRAP if False else cv2.BORDER_REFLECT)); q.append(.6 * eq(a) + .4 * np.clip(.5 + .2 * (a - a.mean()) / a.std(), 0, 1))
            im = u8(np.dstack([*q, np.clip(.5 + .13 * z / z.std(), 0, 1)])); cv2.imwrite(O + 'turb.webp', im[..., ::-1], [cv2.IMWRITE_WEBP_QUALITY, 90]); cv2.imwrite(LOOK + f'/turb{s + 1}.jpg', np.hstack([im[..., 0], im[..., 1]]))
    print('turb', os.path.getsize(O + 'turb.webp') // 1024, 'KB')

if 'clouds' in what:
    N = 1024; wx, wy = spec(N, 3, 60, 2.6), spec(N, 3, 60, 2.6)
    def worley(n, cells, seed, k=0):  # k: Verzerrung in Bildpunkten, direkt in den Koordinaten (Nachabtastung ergaebe Moire-Ringe)
        r = np.random.default_rng(seed); p = r.random((cells, cells, 2)); y, x = np.mgrid[0:n, 0:n].astype('f4'); x, y = (x + wx * k) / n * cells, (y + wy * k) / n * cells; ix, iy = np.floor(x).astype(int), np.floor(y).astype(int); d = np.full((n, n), 9., 'f4')
        for j in (-1, 0, 1):
            for i in (-1, 0, 1):
                q = p[(iy + j) % cells, (ix + i) % cells]; d = np.minimum(d, np.hypot(ix + i + q[..., 0] - x, iy + j + q[..., 1] - y))
        return np.clip(d, 0, 1)
    c = 1 - worley(N, 18, 1, 9); c2 = 1 - worley(N, 41, 2, 5); c3 = 1 - worley(N, 97, 3, 3); c4 = 1 - worley(N, 210, 4); m = eq(spec(N, 2, 12, 1.8))
    cum = .40 * c ** 1.4 + .27 * c2 ** 1.4 + .19 * c3 ** 1.3 + .10 * c4 + .42 * (m - .5) + .012 * spec(N, 60, 400, 1.5)
    M = 2 * N; Y, X = np.mgrid[0:M, 0:M].astype('f4'); sx, sy = spec(M, 2, 7, 2.5), spec(M, 2, 7, 2.5)
    sw = lambda a, k: cv2.resize(cv2.remap(np.pad(a, 128, mode='wrap').astype('f4'), (X + sx * k + 128).astype('f4'), (Y + sy * k + 128).astype('f4'), cv2.INTER_CUBIC), (N, N), interpolation=cv2.INTER_AREA)
    ci = sw(spec(M, 3, 160, 1.7, ax=7), 36) + .55 * sw(spec(M, 14, 400, 1.3, ax=9), 36) + .5 * spec(N, 2, 9, 1.6)
    st = spec(N, 5, 420, 2.1); rid = 1 - abs(spec(N, 6, 200, 2.2)) * .8; st = st + .5 * rid
    im = u8(np.dstack([eq(cum), eq(ci), eq(st)])); cv2.imwrite(O + 'clouds.webp', np.vstack([im[..., i] for i in range(3)]), [cv2.IMWRITE_WEBP_QUALITY, 84]);  # Kanaele untereinander als Graubild: Farbunterabtastung wuerde sie vermischen
    cv2.imwrite(LOOK + '/clouds.jpg', np.hstack([im[..., i] for i in range(3)])); print('clouds', os.path.getsize(O + 'clouds.webp') // 1024, 'KB')

if 'noise' in what:
    N = 128; g = np.arange(N, dtype='f4') / N
    def wor3(c, seed):
        r = np.random.default_rng(seed); p = r.random((c, c, c, 3)).astype('f4'); z, y, x = np.meshgrid(g * c, g * c, g * c, indexing='ij'); iz, iy, ix = z.astype(int), y.astype(int), x.astype(int); d = np.full((N,) * 3, 9., 'f4')
        for k in (-1, 0, 1):
            for j in (-1, 0, 1):
                for i in (-1, 0, 1):
                    q = p[(iz + k) % c, (iy + j) % c, (ix + i) % c]; d = np.minimum(d, (ix + i + q[..., 0] - x) ** 2 + (iy + j + q[..., 1] - y) ** 2 + (iz + k + q[..., 2] - z) ** 2)
        return 1 - np.clip(np.sqrt(d), 0, 1)
    h = F.rfftn(rng.standard_normal((N,) * 3).astype('f4')); f = np.fft.fftfreq(N) * N; fr = np.fft.rfftfreq(N) * N; r = np.sqrt(f[:, None, None] ** 2 + f[None, :, None] ** 2 + fr[None, None] ** 2) + 1e-6
    a = r ** (-1.9) * np.exp(-(2.2 / r) ** 4) * np.exp(-(r / 50) ** 4); a[0, 0, 0] = 0; pf = F.irfftn(h * a, s=(N,) * 3).astype('f4'); pf /= pf.std()
    wf = .6 * wor3(5, 1) + .28 * wor3(11, 2) + .12 * wor3(23, 3); n = eq(pf * .17 + 1.15 * wf); open(O + 'noise128.bin.gz', 'wb').write(gzip.compress(u8(n).tobytes(), 9)); cv2.imwrite(LOOK + '/noise.jpg', np.hstack([u8(n[0]), u8(n[64])])); print('noise', os.path.getsize(O + 'noise128.bin.gz') // 1024, 'KB')
