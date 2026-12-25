"""Karten von Europa, Enceladus und Miranda für den Blick aus der Umlaufbahn tonen (Liniennetz, Tigerstreifen, Coronae).
python3 tools/geo_rocky/karten_ton.py <körper> <color.ktx2 vorher> <color_lo.webp vorher> <arbeitsordner> [--nur-lo]
Immer vom ungetonten Stand ausgehen: git show 1a5cb41:public/assets/bodies/<körper>/color.ktx2 > …"""
import gzip, os, subprocess, sys
import numpy as np
from PIL import Image
KTX = '/opt/geo_rocky/ktx/bin/'; bid, src, lo, W = sys.argv[1:5]; OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../public/assets/bodies', bid, '')
env = dict(os.environ, LD_LIBRARY_PATH='/opt/geo_rocky/ktx/lib')
lin = lambda s: np.where(s <= .04045, s / 12.92, ((s + .055) / 1.055) ** 2.4)
srgb = lambda l: np.where(l <= .0031308, l * 12.92, 1.055 * np.maximum(l, 1e-9) ** (1 / 2.4) - .055)
ss = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
mix = lambda a, b, t: a + (b - a) * t
def blur(a, s):  # Gauß über FFT, Länge läuft um, Breite gespiegelt
    p = np.concatenate([a, a[::-1]]); fy = np.fft.fftfreq(p.shape[0])[:, None]; fx = np.fft.rfftfreq(p.shape[1])[None]
    return np.fft.irfft2(np.fft.rfft2(p) * np.exp(-2 * (np.pi * s) ** 2 * (fx ** 2 + fy ** 2)), p.shape)[:a.shape[0]]
def grid(h, w): la = (.5 - (np.arange(h) + .5) / h) * np.pi; lo_ = ((np.arange(w) + .5) / w - .5) * 2 * np.pi; return la[:, None], lo_[None]
def wmean(a, la): return (a * np.cos(la)).sum() / (np.cos(la).sum() * a.shape[1])
def keep(new, old, la, lo_, lat, lon, km, R):  # am Schauplatz bleibt die alte Farbe: der Boden dort ist auf sie abgestimmt
    la0, lo0 = np.radians([lat, lon]); d = np.arccos(np.clip(np.sin(la) * np.sin(la0) + np.cos(la) * np.cos(la0) * np.cos(lo_ - lo0), -1, 1)) * R; return mix(old, new, ss(km * .5, km, d)[..., None])
def noise(la, lo_, f, seed, octs=4):  # weiches 3D-Rauschen auf der Kugel (Summe gedrehter Wellen), rund -1…1
    r = np.random.default_rng(seed); x, y, z = np.cos(la) * np.cos(lo_), np.cos(la) * np.sin(lo_), np.sin(la) * np.ones_like(lo_); o = 0
    for i in range(octs):
        for _ in range(7): v = r.normal(size=3); v *= f * 2 ** i / np.linalg.norm(v); o = o + np.sin(v[0] * x + v[1] * y + v[2] * z + r.uniform(0, 6.3) + 1.3 * np.sin((v[1] * x - v[0] * y) * .6)) * .5 ** i / 3.2
    return o
def miranda(a):
    h, w = a.shape[:2]; k = w / 4096; la, _ = grid(h, w); L = a.mean(2); m = wmean(L, la); g = np.log(L / m); big, mid = blur(g, 90 * k), blur(g, 7 * k)
    s = 1.6 * big + 2.4 * (mid - big) + 3.2 * (g - mid); q = np.exp(1.35 * np.tanh(s / 1.35)); q /= wmean(q, la); return a * (q * m / L)[..., None]
def europa(a):
    h, w = a.shape[:2]; k = w / 4096; la, lo_ = grid(h, w); L = a @ [.3, .5, .2]; g = np.log(np.maximum(L, .05)); big, mid = blur(g, 110 * k), blur(g, 14 * k)
    s = 1.0 * (big - wmean(big, la)) + 1.9 * (mid - big) + 1.7 * (g - mid); t = np.clip((.10 - s) / 1.15, 0, 1.6); t = 1 - np.exp(-1.5 * t ** 1.25) # 0 reines Eis, 1 Salz
    # Lineae: Bögen von Großkreisen, breit mit hellem Mittelstreifen bis haarfein; wo die Vorlage nichts hergibt (Voyager-Seite), tragen sie das Bild allein
    r = np.random.default_rng(12); cl = np.cos(la); X, Y, Z = cl * np.cos(lo_), cl * np.sin(lo_), np.sin(la) * np.ones_like(lo_); wob = noise(la, lo_, 9, 21, 4); br = noise(la, lo_, 34, 8, 3); LN = np.zeros((h, w)); HI = np.zeros((h, w)); R = 1560.8
    for i in range(430):
        u = r.normal(size=3); u /= np.linalg.norm(u); n = np.cross(u, r.normal(size=3)); n /= np.linalg.norm(n); e = np.cross(n, u); al = np.arctan2(X * e[0] + Y * e[1] + Z * e[2], X * u[0] + Y * u[1] + Z * u[2]); cv = r.uniform(-.16, .16)
        q = (np.arcsin(np.clip(X * n[0] + Y * n[1] + Z * n[2], -1, 1)) + cv * al * al + .010 * wob + .006 * np.sin(al * r.uniform(9, 26))) * R; big_ = i < 40; ln = r.uniform(.5, 1.25) if big_ else r.uniform(.12, .55); wd = r.uniform(4, 8.5) if big_ else r.uniform(2.2, 4.4); k_ = r.uniform(.65, 1.) if big_ else r.uniform(.35, .8)
        e_ = ss(ln, ln * .6, np.abs(al)); LN = np.maximum(LN, k_ * e_ * np.exp(-(q / wd) ** 2) * (.78 + .3 * br)); 
        if big_: HI = np.maximum(HI, .55 * e_ * np.exp(-(q / (wd * .22)) ** 2))
    t = 1 - (1 - np.clip(t, 0, 1)) * (1 - np.clip(LN - HI * .6, 0, .95))
    ice = mix(np.array([.70, .74, .78]), np.array([.80, .79, .76]), ss(-.3, .3, noise(la, lo_, 2.2, 5, 2))[..., None]); mid_c = np.array([.54, .375, .255]); dark = np.array([.34, .185, .105]); T = t[..., None]
    o = np.where(T < .5, mix(ice, mid_c, T * 2), mix(mid_c, dark, T * 2 - 1)) * np.exp(np.clip(.8 * (g - mid), -.3, .12))[..., None]; return keep(o, a, la, lo_, 9.22, 86.6, 14, 1560.8)
def enceladus(a):
    h, w = a.shape[:2]; k = w / 4096; la, lo_ = grid(h, w); R = 252.1; cl = np.cos(la)
    z = np.frombuffer(gzip.decompress(open(OUT + 'height.bin', 'rb').read()), '<i2').reshape(1024, 2048) * 2. - 226; z = np.asarray(Image.fromarray(z.astype(np.float32)).resize((w, h), Image.BICUBIC), float); z = blur(z, 1.1 * k)
    px = np.pi * R * 1e3 / h; dy = np.gradient(z, axis=0) / px; dx = (np.roll(z, -1, 1) - np.roll(z, 1, 1)) / 2 / (px * np.maximum(cl, .06)); slope = np.hypot(dx, dy); cav = np.clip((blur(z, 7 * k) - z) / 140, -1, 1.6) * np.minimum(1, cl / .06)
    L = a.mean(2); g = np.log(L); d = np.clip((g - blur(g, 12 * k)) * 9, -.32, .16) * np.minimum(1, cl / .12)
    f = np.exp(d - .95 * ss(.04, .36, slope) - .30 * np.maximum(cav, 0) + .05 * np.minimum(cav, 0)); teal = .55 * np.clip(cav, 0, 1) * ss(.1, -.7, la)
    wob = noise(la, lo_, 26, 3, 3); south = ss(-.55, -.95, la)
    r = np.random.default_rng(4); X, Y, Z = cl * np.cos(lo_), cl * np.sin(lo_), np.sin(la) * np.ones_like(lo_)
    for i in range(95):  # Brüche: gewellte Bögen von Großkreisen, im Süden dicht
        u = r.normal(size=3); u /= np.linalg.norm(u)
        if i < 70: u[2] = -abs(u[2]) - .55; u /= np.linalg.norm(u)
        n = np.cross(u, r.normal(size=3)); n /= np.linalg.norm(n); t = np.cross(n, u); al = np.arctan2(X * t[0] + Y * t[1] + Z * t[2], X * u[0] + Y * u[1] + Z * u[2]) * R; q = np.arcsin(X * n[0] + Y * n[1] + Z * n[2]) * R + 3.2 * wob + 6 * np.sin(al / 41 + i)
        ln = r.uniform(18, 75); wd = r.uniform(.5, 1.1); c = np.exp(-(q / wd) ** 2) * ss(ln, ln * .45, np.abs(al)); f *= 1 - .24 * c + .08 * np.exp(-((q - 2.2 * wd) / wd) ** 2) * ss(ln, ln * .45, np.abs(al)); teal = np.maximum(teal, .5 * c * (.3 + .7 * south))
    x, y = R * cl * np.cos(lo_), R * cl * np.sin(lo_); S, P = (-.79, .613), (.613, .79); sl, cr = x * S[0] + y * S[1], x * P[0] + y * P[1]  # Verlauf wie STRIPES in src/render/plumes.ts
    for off, s0, s1 in ((40.2, -58, 74), (3, -76, 74), (-34.7, -68, 62), (-69.5, -24, 88)):
        e = ss(s0 - 6, s0 + 10, sl) * ss(s1 + 6, s1 - 10, sl) * (la < 0); q = np.abs(cr - off + .0 + 2.4 * wob); core = np.exp(-(q / 1.5) ** 2) * e; halo = np.exp(-(q / 6.5) ** 2) * e * (.75 + .3 * wob); f *= 1 - .34 * core - .10 * halo + .10 * np.exp(-((q - 3.2) / 1.0) ** 2) * e; teal = np.maximum(teal, np.clip(core + .42 * halo, 0, 1))
    o = .84 * f[..., None] * mix(np.array([1., 1.0, 1.005]), np.array([.56, .86, .92]), np.clip(teal, 0, 1)[..., None]); return keep(o, a, la, lo_, -80.6, 74.1, 2.4, R)
def grade(im): return srgb(np.clip({'miranda': miranda, 'europa': europa, 'enceladus': enceladus}[bid](lin(np.asarray(im.convert('RGB'), np.float64) / 255)), 0, 1))
def save(l, p, **k): Image.fromarray((l * 255 + .5).astype(np.uint8)).save(p, **k)
if '--nur-lo' in sys.argv: save(grade(Image.open(lo)), W + f'/{bid}_lo.png'); sys.exit()
subprocess.run([KTX + 'ktx', 'extract', src, W + '/in.png'], check=True, env=env); o = grade(Image.open(W + '/in.png')); fs = []; cur = lin(o); n = 0
save(srgb(cur.reshape(cur.shape[0] // 4, 4, cur.shape[1] // 4, 4, 3).mean((1, 3))), OUT + 'color_lo.webp', quality=90, method=6)
while True:
    f = f'{W}/m{n}.png'; save(srgb(cur), f); fs.append(f); h, w = cur.shape[:2]; n += 1
    if h == 1: break
    cur = cur.reshape(h // 2, 2, w // 2, 2, 3).mean((1, 3))
for cut in range(4):  # kleinste Stufen dürfen nicht größer packen als die davor (KTX2-Regel): sonst Kette kürzen
    c = fs[:len(fs) - cut]; subprocess.run([KTX + 'toktx', '--t2', '--encode', 'etc1s', '--clevel', '2', '--qlevel', '190', '--threads', '3', '--mipmap', '--levels', str(len(c)), '--assign_oetf', 'srgb', '--assign_primaries', 'srgb', W + '/out.ktx2', *c], check=True, env=env)
    if subprocess.run([KTX + 'ktx', 'validate', W + '/out.ktx2'], env=env, capture_output=True).returncode == 0: break
else: sys.exit('KTX2 ungültig')
os.replace(W + '/out.ktx2', OUT + 'color.ktx2'); print(bid, os.path.getsize(OUT + 'color.ktx2'))
