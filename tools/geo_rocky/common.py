"""Shared helpers for the ECHOLOT solid-body pipeline (equirect maps, photoclinometry, void synthesis, export).

Grid convention everywhere: equirect, pixel-centred, row 0 = north, column 0 = -180 deg, east = right.
"""
import os, json, gzip, subprocess, sys
os.environ.setdefault('OPENCV_IO_MAX_IMAGE_PIXELS', str(2**40))
os.environ.setdefault('GDAL_DISABLE_READDIR_ON_OPEN', 'EMPTY_DIR')
import numpy as np, cv2, rasterio
from scipy import ndimage as nd, fft as sfft
from rasterio.windows import Window
cv2.setNumThreads(2)

WORK = os.environ.get('GEO_WORK', '/tmp/echolot_geo_rocky')
SRC, IMG, NOM, EUR = [os.path.join(WORK, d) for d in ('src', 'img', 'nom', 'eur')]
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT = os.path.join(ROOT, 'public', 'assets', 'bodies')
KTX = '/opt/geo_rocky/ktx'
R2D, D2R = 180/np.pi, np.pi/180
F = np.float32

# ------------------------------------------------------------------ io
def read_eq(path, W, H, left=-180, nodata=None, dtype=F):
    """Area-resample a full-globe equirect raster to W x H, rolling so that column 0 = -180. Returns HxW(xC), NaN = void."""
    with rasterio.open(path) as d:
        n = d.count; sw, sh = d.width, d.height
        nds = d.nodata if nodata is None else nodata
        fac = max(1, sw // W); out = np.zeros((H, W, n), F); wsum = np.zeros((H, W, n), F)
        # process in row strips aligned to output rows
        step = max(1, 256 // max(1, sh // H))
        for r0 in range(0, H, step):
            r1 = min(H, r0 + step)
            y0, y1 = r0 * sh / H, r1 * sh / H
            iy0, iy1 = int(np.floor(y0)), int(np.ceil(y1))
            iy0, iy1 = max(0, iy0 - 2), min(sh, iy1 + 2)
            a = d.read(window=Window(0, iy0, sw, iy1 - iy0)).astype(F)
            m = np.isfinite(a) & (a > -1e30)
            if nds is not None: m &= (a != nds)
            a[~m] = 0
            for b in range(n):
                sx = sw / W; sy = sh / H
                M = np.array([[1/sx, 0, 0.5/sx - 0.5], [0, 1/sy, (iy0 + 0.5)/sy - 0.5 - r0]], F)
                if sx >= 1.0 or sy >= 1.0:
                    # prefilter with box then sample
                    k = (max(1, int(round(sx))), max(1, int(round(sy))))
                    pa = cv2.blur(a[b], k, borderType=cv2.BORDER_REPLICATE); pm = cv2.blur(m[b].astype(F), k, borderType=cv2.BORDER_REPLICATE)
                    it = cv2.INTER_LINEAR
                else: pa, pm, it = a[b], m[b].astype(F), cv2.INTER_CUBIC if m.all() else cv2.INTER_LINEAR
                out[r0:r1, :, b] = cv2.warpAffine(pa, M, (W, r1 - r0), flags=it, borderMode=cv2.BORDER_REPLICATE)
                wsum[r0:r1, :, b] = cv2.warpAffine(pm, M, (W, r1 - r0), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        with np.errstate(all='ignore'): out = np.where(wsum > 0.5, out / wsum, np.nan)
    if left == 0: out = np.roll(out, W // 2, axis=1)
    out = out.astype(F)
    return out[..., 0] if n == 1 else out

def read_img_eq(path, W, H, left=-180, gray=False):
    a = cv2.imread(path, cv2.IMREAD_GRAYSCALE if gray else cv2.IMREAD_COLOR)
    if a.ndim == 3: a = a[..., ::-1]
    a = cv2.resize(a, (W, H), interpolation=cv2.INTER_AREA).astype(F)
    return np.roll(a, W // 2, axis=1) if left == 0 else a

def grid(W, H):
    lon = ((np.arange(W) + .5) / W * 360 - 180); lat = 90 - (np.arange(H) + .5) / H * 180
    return lon.astype(F), lat.astype(F)

def wrap(a, p):  # pad for longitudinal wrap + pole crossing
    W = a.shape[1]
    t = np.concatenate([a[:, -p:], a, a[:, :p]], 1)
    n = np.roll(a, W // 2, 1); n = np.concatenate([n[:, -p:], n, n[:, :p]], 1)
    return np.concatenate([n[:p][::-1], t, n[-p:][::-1]], 0)

def sample(a, lon, lat, interp=cv2.INTER_CUBIC):
    """Sample equirect map at lon/lat (deg)."""
    H, W = a.shape[:2]; p = 4; b = wrap(a.astype(F), p)
    lon = (np.asarray(lon) + 180) % 360 - 180
    x = ((lon + 180) / 360 * W - .5 + p).astype(F); y = ((90 - np.asarray(lat)) / 180 * H - .5 + p).astype(F)
    sh = x.shape
    if x.ndim == 1: x = x[None]; y = y[None]
    # remap limit 32767
    r = cv2.remap(b, x, y, interp, borderMode=cv2.BORDER_REPLICATE)
    return r.reshape(sh + r.shape[2:]) if len(sh) == 1 else r

def sph_blur(a, deg):
    """Gaussian blur on the sphere (sigma in degrees), approximately isotropic; NaN aware."""
    H, W = a.shape[:2]
    f = max(1, int(deg * W / 360 / 4)) if deg * W / 360 > 6 else 1
    while (W // f) * f != W or (H // f) * f != H: f -= 1
    m = np.isfinite(a).astype(F); v = np.where(np.isfinite(a), a, 0).astype(F)
    sm = lambda q: cv2.resize(q, (W // f, H // f), interpolation=cv2.INTER_AREA) if f > 1 else q
    v, m = sm(v), sm(m); h, w = v.shape[:2]; s = deg * w / 360
    lat = 90 - (np.arange(h) + .5) / h * 180
    def bl(q):
        pad = int(min(h - 1, 4 * s + 1)); t = wrap(q, pad) if pad < w else q
        t = nd.gaussian_filter1d(t, s, axis=0, truncate=3, mode='nearest')[pad:-pad, pad:-pad]
        ft = sfft.rfft(t, axis=1); k = np.arange(ft.shape[1], dtype=F)[None]
        sg = np.minimum(s / np.maximum(np.cos(lat * D2R), 1e-3), w)[:, None].astype(F) * F(2 * np.pi / w)
        g = k * sg; g *= g; g *= F(-.5); np.exp(g, out=g)
        if q.ndim == 3: g = g[..., None]
        ft *= g; return sfft.irfft(ft, n=w, axis=1, overwrite_x=True).astype(F)
    if v.ndim == 3: num = np.stack([bl(v[..., i]) for i in range(v.shape[2])], -1); den = np.stack([bl(m[..., i]) for i in range(v.shape[2])], -1)
    else: num, den = bl(v), bl(m)
    r = num / np.maximum(den, 1e-6)
    if f > 1:
        p = 2; rr = wrap(r, p); r = cv2.resize(rr, ((w + 2*p) * f, (h + 2*p) * f), interpolation=cv2.INTER_CUBIC)[p*f:-p*f, p*f:-p*f]
    return r.astype(F)

def mapc(a, mx, my):
    """exact cubic-spline lookup (cv2.remap quantises coordinates to 1/32 px, which ripples when upsampling DEMs)"""
    return nd.map_coordinates(a.astype(np.float64), [my, mx], order=3, mode='nearest').astype(F)

# ------------------------------------------------------------------ polar stereographic patches
def pol_grid(N, latlim, south):
    """N x N stereographic grid reaching latlim at the edge centre. returns lon,lat of pixels."""
    rm = np.tan((90 - latlim) / 2 * D2R); g = ((np.arange(N) + .5) / N * 2 - 1) * rm
    x, y = np.meshgrid(g, g); r = np.hypot(x, y); la = 90 - 2 * np.arctan(r) * R2D
    lo = np.arctan2(x, y) * R2D       # lon 0 = down for north view (east counter-clockwise)
    if south: lo = np.arctan2(x, -y) * R2D; la = -la
    return lo.astype(F), la.astype(F), rm

def from_pol(p, W, H, latlim, south, rows):
    N = p.shape[0]; rm = np.tan((90 - latlim) / 2 * D2R); lon, lat = grid(W, H); lat = lat[rows]
    lo, la = np.meshgrid(lon, lat); r = np.tan((90 - np.abs(la)) / 2 * D2R)
    x = r * np.sin(lo * D2R); y = r * np.cos(lo * D2R) * (-1 if south else 1)
    return cv2.remap(p, ((x / rm + 1) / 2 * N - .5).astype(F), ((y / rm + 1) / 2 * N - .5).astype(F), cv2.INTER_CUBIC, borderMode=cv2.BORDER_REPLICATE)

# ------------------------------------------------------------------ photoclinometry (linear, locally estimated sun azimuth)
def _tiles(n, T, S):
    v = list(range(-(T - S), n, S)); return v

def pclin_flat(I, dxrow, dy, T=128, sign_mode='pits', fixed_az=None, eps=0.15, hp=0.035, wrapx=True, axis_smooth=2.0, sgn_smooth=2.5, prior=0.0):
    """Linear shape-from-shading on a map patch.
    I: relative brightness modulation (I/Imean - 1), zero mean, NaN-free.  dxrow: metres per pixel in x for every row, dy likewise.
    Illumination azimuth is taken per tile from the gradient structure tensor, sign from the skewness of the relief
    ('pits': craters -> negative skew, 'ridges': positive) or fixed. Returns height (m), shading part of I."""
    H, W = I.shape; S = T // 2
    ys = _tiles(H, T, S); xs = list(range(0, W, S)) if wrapx else _tiles(W, T, S)
    pad = T; J = np.pad(I, ((pad, pad), (0, 0)), 'reflect')
    J = np.pad(J, ((0, 0), (pad, pad)), 'wrap' if wrapx else 'reflect')
    win = np.outer(np.hanning(T + 1)[:-1], np.hanning(T + 1)[:-1]).astype(F)
    fy = np.fft.fftfreq(T)[:, None]; fx = np.fft.rfftfreq(T)[None]
    Jxx = np.zeros((len(ys), len(xs))); Jyy = Jxx.copy(); Jxy = Jxx.copy()
    G1 = cv2.GaussianBlur(J, (0, 0), 1.2) - cv2.GaussianBlur(J, (0, 0), 6)
    def dxat(y): return dxrow[int(np.clip(y + S, 0, H - 1))]
    if fixed_az is None:
        gx = cv2.Sobel(G1, cv2.CV_32F, 1, 0) ; gy = cv2.Sobel(G1, cv2.CV_32F, 0, 1)
        for i, y in enumerate(ys):
            ax = dy / dxat(y)
            for j, x in enumerate(xs):
                a = gx[y+pad:y+pad+T, x+pad:x+pad+T] * ax; b = gy[y+pad:y+pad+T, x+pad:x+pad+T]
                Jxx[i, j] = (a*a*win).sum(); Jyy[i, j] = (b*b*win).sum(); Jxy[i, j] = (a*b*win).sum()
        md = ('nearest', 'wrap' if wrapx else 'nearest')
        e = Jxx + Jyy + 1e-9; Jxx, Jyy, Jxy = [nd.gaussian_filter(q / e, axis_smooth, mode=md) for q in (Jxx, Jyy, Jxy)]
        th = .5 * np.arctan2(2 * Jxy, Jxx - Jyy)     # axis in image coords (x right, y down)
        # make axis field continuous modulo sign: choose x-component >=0
        sx, sy = np.cos(th), np.sin(th)
    else:
        if callable(fixed_az):
            q = [[fixed_az(y + S, x + S) for x in xs] for y in ys]; sx = np.array([[c[0] for c in r] for r in q]); sy = np.array([[c[1] for c in r] for r in q])
        else: a = np.asarray(fixed_az, float)  # sun azimuth: deg clockwise from north, scalar or func(row,col)
        if not callable(fixed_az): sx = np.full(Jxx.shape, np.sin(a * D2R)); sy = np.full(Jxx.shape, -np.cos(a * D2R))
    def solve(i, j, y, x):
        t = J[y+pad:y+pad+T, x+pad:x+pad+T] * win
        ft = np.fft.rfft2(t); kx = 2*np.pi*fx/dxat(y); ky = 2*np.pi*fy/dy
        D = -1j * (kx * sx[i, j] + ky * sy[i, j])      # I' = -(grad h . s)
        k0 = 2*np.pi/ (dy)
        kk = np.sqrt(kx**2 + ky**2); lo = hp * k0
        reg = (eps * kk) ** 2 + (lo ** 2 if hp > 0 else 0) + 1e-20
        Hh = np.conj(D) * ft / (np.abs(D)**2 + reg); Hh[0, 0] = 0
        return Hh, D
    sg = np.ones(Jxx.shape)
    if fixed_az is None:
        sk = np.zeros(Jxx.shape)
        kk = np.sqrt(fx**2 + fy**2); bp = np.exp(-(kk*T/28.)**2) * (1 - np.exp(-(kk*T/3.)**2))
        for i, y in enumerate(ys):
            for j, x in enumerate(xs):
                Hh, D = solve(i, j, y, x); h = np.fft.irfft2(Hh * bp, s=(T, T))
                # deviation from expected symmetric: weight by window
                w = win; m = (h*w).sum()/w.sum(); v = ((h-m)**2*w).sum()/w.sum(); s3 = ((h-m)**3*w).sum()/w.sum()
                sk[i, j] = s3 / (v**1.5 + 1e-30)
        if sign_mode == 'ridges': sk = -sk
        # propagate sign with axis continuity: work on vector field skew*axis
        vx, vy = -sk * sx, -sk * sy
        md = ('nearest', 'wrap' if wrapx else 'nearest')
        vx, vy = nd.gaussian_filter(vx, sgn_smooth, mode=md), nd.gaussian_filter(vy, sgn_smooth, mode=md)
        sg = np.sign(vx * sx + vy * sy + prior * sx); sg[sg == 0] = 1
    sx, sy = sx * sg, sy * sg
    hh = np.zeros(J.shape, F); ss = np.zeros(J.shape, F); ww = np.zeros(J.shape, F)
    w2 = win * win
    for i, y in enumerate(ys):
        for j, x in enumerate(xs):
            Hh, D = solve(i, j, y, x)
            h = np.fft.irfft2(Hh, s=(T, T)); q = np.fft.irfft2(Hh * D, s=(T, T))
            sl = (slice(y+pad, y+pad+T), slice(x+pad, x+pad+T))
            hh[sl] += h * win; ss[sl] += q * win; ww[sl] += w2
    if wrapx:   # fold wrap padding
        for q in (hh, ss, ww): q[:, pad:2*pad] += q[:, W+pad:W+2*pad]; 
    ww = np.maximum(ww, .02)
    s = (slice(pad, pad + H), slice(pad, pad + W)); r = hh[s] / ww[s], ss[s] / ww[s]
    pclin_flat.last = (sx, sy)
    return r

def modulation(L, deg, clip=.6):
    """relative brightness modulation against a local mean; void -> 0"""
    b = sph_blur(L, deg); I = np.where(np.isfinite(L), L / np.maximum(b, 1e-4) - 1, 0)
    return (clip * np.tanh(I / clip)).astype(F)

def az_to(lo, la, slo, sla):
    a, b, d = la*D2R, sla*D2R, (slo - lo)*D2R; return np.arctan2(np.sin(d)*np.cos(b), np.cos(a)*np.sin(b) - np.sin(a)*np.cos(b)*np.cos(d))

def pclin_globe(L, R, T=128, bg=6., clip=.6, sun=None, **kw):
    """Photoclinometry over the globe: equirect belt + two stereographic caps, blended at 50..60 deg."""
    H, W = L.shape; lon, lat = grid(W, H); I = modulation(L, bg, clip)
    dy = R * np.pi / H; dxr = np.maximum(R * 2 * np.pi / W * np.cos(lat * D2R), dy * .2)
    r0, r1 = int(H * 20/180), int(H * 160/180)
    h = np.zeros_like(I); s = np.zeros_like(I)
    if sun is not None:       # known subsolar point (lon, lat)
        def fz(y, x): t = az_to(lon[x % W], lat[min(H-1, max(0, r0 + y))], *sun); return np.sin(t), -np.cos(t)
        kw['fixed_az'] = fz
    a, b = pclin_flat(I[r0:r1], dxr[r0:r1], dy, T=T, **kw); h[r0:r1], s[r0:r1] = a, b
    wt = np.clip((np.abs(lat) - 48) / 12, 0, 1); wt = wt * wt * (3 - 2 * wt)
    N = int(H * .5); lim = 40
    for south in (False, True):
        lo, la, rm = pol_grid(N, lim, south); p = sample(I, lo, la, cv2.INTER_LINEAR)
        # stereographic scale: ground metres per pixel = R*2*rm/N * 2/(1+r^2)... use mean
        r = np.tan((90 - np.abs(la)) / 2 * D2R); px = 2 * rm / N * R * 2 / (1 + r * r)
        if sun is not None:
            def fz(y, x, lo=lo, la=la, south=south, N=N):
                y, x = min(N-1, max(0, y)), min(N-1, max(0, x)); t = az_to(lo[y, x], la[y, x], *sun); e, n = np.sin(t), np.cos(t); l = lo[y, x]*D2R
                # east / north unit vectors in the patch (x right, y down)
                E = (np.cos(l), -np.sin(l)) if not south else (np.cos(l), np.sin(l)); Nn = (-np.sin(l), -np.cos(l)) if not south else (np.sin(l), -np.cos(l))
                return e*E[0] + n*Nn[0], e*E[1] + n*Nn[1]
            kw['fixed_az'] = fz
        a, b = pclin_flat(p, np.full(N, px.mean()), px.mean(), T=T, wrapx=False, **kw); a = a * px / px.mean()
        rows = np.where((lat < -lim - 2) if south else (lat > lim + 2))[0]
        w = wt[rows][:, None]
        for dst, q in ((h, a), (s, b)): dst[rows] = dst[rows] * (1 - w) + from_pol(q.astype(F), W, H, lim, south, rows) * w
    return h, s

def deshade(L, h, R, deg=3., strength=1.):
    """Remove topographic shading from mosaic L using a true DEM h: local regression of the brightness modulation on slopes."""
    H, W = L.shape; lon, lat = grid(W, H)
    hh = wrap(h, 1); dy = R * np.pi / H; dx = R * 2 * np.pi / W * np.maximum(np.cos(lat * D2R), .05)[:, None]
    gx = (hh[1:-1, 2:] - hh[1:-1, :-2]) / 2 / dx; gy = (hh[:-2, 1:-1] - hh[2:, 1:-1]) / 2 / dy
    lim = 3 * np.std(gx) + 1e-6; gx = lim * np.tanh(gx / lim); gy = lim * np.tanh(gy / lim)
    gx = gx - sph_blur(gx, deg); gy = gy - sph_blur(gy, deg)
    I = modulation(L, deg)
    B = lambda q: sph_blur(q.astype(F), deg)
    xx, yy, xy, xi, yi = B(gx*gx), B(gy*gy), B(gx*gy), B(gx*I), B(gy*I)
    e = (xx + yy) * .02 + 1e-12; xx += e; yy += e; det = xx*yy - xy*xy
    a = (yy*xi - xy*yi) / det; b = (xx*yi - xy*xi) / det
    sh = np.clip(a*gx + b*gy, -.5, .5)
    return np.where(np.isfinite(L), L / (1 + strength * sh), np.nan).astype(F), sh

# ------------------------------------------------------------------ void synthesis: rotated patch scattering on the sphere
def tangent(lon0, lat0, rot, N, half, R=1.):
    """N x N lon/lat of a gnomonic patch (half-size in tan units) centred lon0/lat0, rotated by rot (deg)."""
    g = ((np.arange(N) + .5) / N * 2 - 1) * half; x, y = np.meshgrid(g, -g)
    c, s = np.cos(rot * D2R), np.sin(rot * D2R); x, y = c*x - s*y, s*x + c*y
    return tan2ll(lon0, lat0, x, y)

def tan2ll(lon0, lat0, x, y):
    a, p = lon0 * D2R, lat0 * D2R
    u = np.array([np.cos(p)*np.cos(a), np.cos(p)*np.sin(a), np.sin(p)]); e = np.array([-np.sin(a), np.cos(a), 0]); n = np.cross(u, e)
    d = u[:, None, None] + e[:, None, None]*x + n[:, None, None]*y; d /= np.linalg.norm(d, axis=0)
    return (np.arctan2(d[1], d[0]) * R2D).astype(F), (np.arcsin(np.clip(d[2], -1, 1)) * R2D).astype(F)

from numba import njit

@njit(cache=True, fastmath=True)
def _paint(acc, cov, vv, det, valid, la0, lo0, half, half_deg, feather, slo0, sla0, rot, fl, p1, p2, p3, r0, r1, c0, c1):
    M, H, W = det.shape; d2r = np.pi/180; a = lo0*d2r; sp, cp = np.sin(la0*d2r), np.cos(la0*d2r); ss, cs = np.sin(sla0*d2r), np.cos(sla0*d2r); cr, sr = np.cos(rot), np.sin(rot); wx = np.empty(4); wy = np.empty(4)
    for i in range(r0, r1):
        f = (90-(i+.5)/H*180)*d2r; sf, cf = np.sin(f), np.cos(f)
        for jj in range(c0, c1):
            j = jj % W
            if not vv[i, j]: continue
            l = ((jj+.5)/W*360-180)*d2r-a; cl = np.cos(l); c = sp*sf+cp*cf*cl
            if c < .2: continue
            x = cf*np.sin(l)/c/half; y = (cp*sf-sp*cf*cl)/c/half; r = np.sqrt(x*x+y*y)
            if r >= 1.02: continue
            an = np.arctan2(y, x); w = (.80+.10*np.sin(an*3+p1)+.07*np.sin(an*7+p2)+.04*np.sin(an*13+p3)-r)*half_deg/feather
            if w <= 0: continue
            w = min(w, 1.); X = fl*(cr*x-sr*y)*half; Y = (sr*x+cr*y)*half; n = np.sqrt(1+X*X+Y*Y); vx = cs-Y*ss; vz = ss+Y*cs   # inverse gnomonic
            la = np.arcsin(vz/n); lo = slo0*d2r+np.arctan2(X, vx); u = (lo/np.pi*.5+.5)*W-.5; v = (.5-la/np.pi)*H-.5; iu, iv = int(np.floor(u)), int(np.floor(v)); fu, fv = u-iu, v-iv
            pv = 0.
            for q in range(4):
                y_, x_ = min(max(iv+(q >> 1), 0), H-1), (iu+(q & 1)) % W; pv += valid[y_, x_]*((fv if q >> 1 else 1-fv)*(fu if q & 1 else 1-fu))
            w *= min(max((pv-.5)*2, 0.), 1.)
            if w <= 0: continue
            w = w*w*(3-2*w)
            for k, t in ((0, fu), (1, fv)):
                o = wx if k == 0 else wy; o[0] = -.5*t+t*t-.5*t**3; o[1] = 1-2.5*t*t+1.5*t**3; o[2] = .5*t+2*t*t-1.5*t**3; o[3] = -.5*t*t+.5*t**3
            nr = np.sqrt((1-w)**2+w*w) if cov[i, j] > .5 else 1.
            for m in range(M):
                z = 0.
                for q in range(4):
                    y_ = iv-1+q; sh = 0
                    if y_ < 0: y_ = -1-y_; sh = W//2
                    elif y_ >= H: y_ = 2*H-1-y_; sh = W//2
                    z += wy[q]*(wx[0]*det[m, y_, (iu-1+sh) % W]+wx[1]*det[m, y_, (iu+sh) % W]+wx[2]*det[m, y_, (iu+1+sh) % W]+wx[3]*det[m, y_, (iu+2+sh) % W])
                acc[m, i, j] = (acc[m, i, j]*(1-w)+z*w)/nr
            if w > cov[i, j]: cov[i, j] = w

def low_fill(m, ok, deg):
    """low-pass that relaxes to ever wider means where there is no data (instead of smearing the nearest pixels or dropping to zero)"""
    a = np.where(ok, m, F(np.nan)); lat = grid(*a.shape[::-1])[1]; w = np.cos(lat*D2R)[:, None]*ok; o = np.full(a.shape, F((np.nan_to_num(a)*w).sum()/max(w.sum(), 1e-6)), F); okf = ok.astype(F)
    for d in (55, 30, 16, deg):
        if d < deg: continue
        c = np.clip(sph_blur(okf, d)*2.2-.1, 0, 1); r = sph_blur(a, d); o = o+(np.nan_to_num(r)-o)*c*c*(3-2*c)
    return o.astype(F)

def synth_fill(maps, valid, half_deg=14., n=900, seed=1, src_ok=None, feather=2.5, hp=None, lowmask=None):
    """Fill invalid areas of several co-registered equirect maps with rotated patches taken from the valid area.
    maps: list of HxW arrays (NaN in void allowed). Every patch is used for all maps together, so albedo and relief stay consistent.
    Patches are composited like overlapping scales: ragged, noise-shaped borders with a short feather -> no repetition grid, no blur."""
    rng = np.random.default_rng(seed); H, W = valid.shape; hd = hp or half_deg*.8; lm = valid if lowmask is None else lowmask; valid = np.asarray(valid, bool); low, det = [], np.zeros((len(maps), H, W), F)
    for i, m in enumerate(maps): lo = low_fill(m, np.asarray(lm, bool), hd); low.append(lo); det[i] = np.where(valid, np.nan_to_num(m)-lo, 0)
    vf = valid.astype(F); va = (sph_blur(vf, half_deg*.45) > .97) if src_ok is None else src_ok
    if va.mean() < .002: va = sph_blur(vf, half_deg*.2) > .9
    acc = np.zeros((len(maps), H, W), F); cov = np.zeros((H, W), F); vv = sph_blur(1-vf, max(1., feather*.6)) > .003
    i = np.arange(n)+.5; clat = 90-np.arccos(1-2*i/n)*R2D; clon = (np.pi*(1+5**.5)*i*R2D+180) % 360-180; half = np.tan(half_deg*D2R)   # fibonacci sphere
    for q in rng.permutation(n):
        la0 = float(np.clip(clat[q]+rng.normal()*half_deg*.15, -89.9, 89.9)); lo0 = float(clon[q]+rng.normal()*half_deg*.15); r0, r1 = max(0, int((90-la0-half_deg*1.05)/180*H)), min(H, int((90-la0+half_deg*1.05)/180*H)+1)
        cl = np.cos(min(90, abs(la0)+half_deg*1.05)*D2R); sp = 180 if cl < .2 else min(180, half_deg*1.1/cl); c0, c1 = int((lo0-sp+180)/360*W), int((lo0+sp+180)/360*W); c1 = min(c1, c0+W)
        for _ in range(4000):          # area-uniform source centre inside the valid region
            sla, slo = np.degrees(np.arcsin(rng.uniform(-1, 1))), rng.uniform(-180, 180)
            if va[min(H-1, int((90-sla)/180*H)), min(W-1, int((slo+180)/360*W))]: break
        _paint(acc, cov, vv, det, vf, la0, lo0, half, half_deg, feather, slo, sla, rng.uniform(0, 2*np.pi), float(rng.choice([-1, 1])), rng.uniform(0, 6), rng.uniform(0, 6), rng.uniform(0, 6), r0, r1, c0, c1)
    vb = np.clip((sph_blur(vf, feather*.5)-.5)*2, 0, 1)*vf; vb = vb*vb*(3-2*vb); return [(low[m]+det[m]*vb+acc[m]*(1-vb)).astype(F) for m in range(len(maps))]

@njit(cache=True)
def _lem_step(z, fixed, px, K, dt, U, m):
    H, W = z.shape; n = H*W; rec = np.arange(n); dist = np.ones(n)
    for i in range(H):
        for j in range(W):
            if fixed[i, j]: continue
            b = 0.; k = i*W+j
            for di in (-1, 0, 1):
                for dj in (-1, 0, 1):
                    if di == 0 and dj == 0: continue
                    a, c = i+di, j+dj
                    if a < 0 or c < 0 or a >= H or c >= W: continue
                    d = px*np.sqrt(di*di+dj*dj); s = (z[i, j]-z[a, c])/d
                    if s > b: b = s; rec[k] = a*W+c; dist[k] = d
    nd_ = np.zeros(n, np.int64)
    for k in range(n):
        if rec[k] != k: nd_[rec[k]] += 1
    # topological order from the ridges down
    st = np.empty(n, np.int64); q = 0; e = 0
    for k in range(n):
        if nd_[k] == 0: st[e] = k; e += 1
    while q < e:
        k = st[q]; q += 1; r = rec[k]
        if r != k:
            nd_[r] -= 1
            if nd_[r] == 0: st[e] = r; e += 1
    A = np.full(n, px*px); f = z.ravel()
    for q in range(n):
        k = st[q]
        if rec[k] != k: A[rec[k]] += A[k]
    for q in range(n-1, -1, -1):
        k = st[q]; r = rec[k]
        if fixed.ravel()[k]: continue
        h = f[k]+U.ravel()[k]*dt
        if r != k: c = K*dt*A[k]**m/dist[k]; h = (h+c*f[r])/(1+c)
        f[k] = h
    return A.reshape(H, W)

def landscape(U, fixed, base, px, steps=(300, 140, 60), m=.45, kd=.06, seed=0):
    """stream-power landscape evolution (Braun & Willett 2013), coarse to fine: U relative uplift map, fixed = base-level cells with height base"""
    rng = np.random.default_rng(seed); K = 1.6*px/(px*px*60)**m; z = None; n = len(steps)
    for l, st in enumerate(steps):
        f = 2**(n-1-l); sz = (U.shape[1]//f, U.shape[0]//f); u = cv2.resize(U.astype(np.float64), sz, interpolation=cv2.INTER_AREA); fx = cv2.resize(fixed.astype(F), sz, interpolation=cv2.INTER_AREA) >= .5; bs = cv2.resize(base.astype(np.float64), sz, interpolation=cv2.INTER_AREA)
        fx[0] = fx[-1] = True; fx[:, 0] = fx[:, -1] = True; z = bs+rng.random(u.shape)*2 if z is None else cv2.resize(z, sz, interpolation=cv2.INTER_LINEAR)+rng.random(u.shape)*.6; z = np.where(fx, bs, z)
        for i in range(st):
            A = _lem_step(z, fx, px*f, K, 1., u, m); z += np.where(fx, 0, kd/f*nd.laplace(z, mode='nearest'))
            if i % 6 == 0 and i < st-12: g = nd.grey_closing(z, size=(5, 5)); z = np.where(fx, z, .3*z+.7*g)
    return z.astype(F), A.astype(F)

# ------------------------------------------------------------------ noise on the sphere
def sph_noise(W, H, deg, seed, octaves=4, gain=.5):
    """isotropic fractal noise on the sphere (3-D lattice sampled), base wavelength in degrees. unit variance."""
    rng = np.random.default_rng(seed); lon, lat = grid(W, H); lo, la = np.meshgrid(lon*D2R, lat*D2R)
    X = np.stack([np.cos(la)*np.cos(lo), np.cos(la)*np.sin(lo), np.sin(la)]).astype(F); out = np.zeros((H, W), F); amp = 1.; f = 57.3 / deg
    for o in range(octaves):
        G = rng.normal(size=(64, 64, 64)).astype(F); n3 = nd.map_coordinates(G, [(X[i]*f + 7.3*o + 32) for i in range(3)], order=1 if o > 2 else 3, mode='grid-wrap', prefilter=True)
        out += amp * n3; amp *= gain; f *= 2.03
    return (out / out.std()).astype(F)

# ------------------------------------------------------------------ colour
def lin2srgb(x): x = np.clip(x, 0, 1); return np.where(x <= .0031308, 12.92*x, 1.055*np.maximum(x, 1e-9)**(1/2.4) - .055)
def srgb2lin(x): return np.where(x <= .04045, x/12.92, ((x + .055)/1.055)**2.4)

def norm01(L, lo=1, hi=99):
    v = L[np.isfinite(L)]; a, b = np.percentile(v[::37], [lo, hi]); return (L - a) / (b - a)

def ramp(t, stops):
    """piecewise linear colour ramp; stops: list of (t, (r,g,b)) in linear reflectance."""
    ts = [s[0] for s in stops]; o = np.empty(t.shape + (3,), F)
    for r in range(0, len(t), 64):
        for c in range(3): o[r:r+64, ..., c] = np.interp(t[r:r+64], ts, [s[1][c] for s in stops])
    return o

# ------------------------------------------------------------------ export
def save_color(bid, rgb_lin, scale=1., quality=255, clevel=3):
    """rgb_lin: HxWx3 linear reflectance. stored = sRGB(rgb/scale). Writes the mip chain; encode.py turns it into KTX2 (ETC1S)."""
    d = os.path.join(OUT, bid); os.makedirs(d, exist_ok=True); rng = np.random.default_rng(0); files = []; m = (rgb_lin / scale).astype(F); out = os.path.join(d, 'color.ktx2'); lv = 0
    while True:      # own mip chain: averaged in linear light, wrap-safe at the antimeridian (toktx --wmode wrap is broken)
        t = np.empty(m.shape, np.uint8)
        for r in range(0, m.shape[0], 256): u = lin2srgb(m[r:r+256])*255; t[r:r+256] = np.clip(u + (rng.random(u.shape[:2], F)[..., None] - F(.5))*(lv == 0) + .5, 0, 255)
        p = os.path.join(WORK, f'{bid}_m{lv}.png'); cv2.imwrite(p, t[..., ::-1]); files.append(p)
        if lv == 0: q = t
        if max(m.shape[:2]) == 1: break
        m = cv2.resize(m, (max(1, m.shape[1] // 2), max(1, m.shape[0] // 2)), interpolation=cv2.INTER_AREA); lv += 1
    json.dump(dict(out=out, files=files, q=quality, c=clevel), open(os.path.join(WORK, f'{bid}.enc.json'), 'w')); np.save(os.path.join(WORK, f'{bid}_prev.npy'), cv2.resize(rgb_lin, (min(4096, rgb_lin.shape[1]), min(2048, rgb_lin.shape[0])), interpolation=cv2.INTER_AREA).astype(np.float16))
    h, w = q.shape[:2]; mean = [round(float(rgb_lin[..., i].mean()), 4) for i in range(3)]
    return dict(file=f'{bid}/color.ktx2', w=w, h=h, albedoScale=round(float(scale), 4), meanAlbedo=mean)

def save_height(path, h, scale=None, levels=9000):
    np.save(os.path.join(WORK, os.path.basename(os.path.dirname(path)) + '_' + os.path.basename(path)[:-4] + '.npy'), h.astype(F))
    lo, hi = float(h.min()), float(h.max()); off = round((lo + hi) / 2, 1)
    if scale is None: scale = max((hi - lo) / levels, .01); scale = float(f'{scale:.2g}')
    v = np.round((h - off) / scale).astype('<i2'); assert abs((h - off) / scale).max() < 32760
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'wb') as f: f.write(gzip.compress(v.tobytes(), 9, mtime=0))
    return dict(w=h.shape[1], h=h.shape[0], scale=scale, offset=off, min=round(lo, 1), max=round(hi, 1))

def entry(bid, radius, color, height, sites=(), notes='', **kw):
    p = os.path.join(OUT, 'manifest.d'); p = os.path.join(WORK, 'manifest.d'); os.makedirs(p, exist_ok=True)
    e = dict(radius=radius, color=color, height=height, sites=list(sites), notes=notes, **kw)
    import resource; print('peak MB', resource.getrusage(resource.RUSAGE_SELF).ru_maxrss//1000)
    json.dump(e, open(os.path.join(p, bid + '.json'), 'w'), indent=1); print(bid, 'ok', height.get('min'), height.get('max'), flush=True)

# ------------------------------------------------------------------ local insets
def site_grid(lat0, lon0, size, res, R):
    """gnomonic local tangent plane. returns lon,lat (deg), x east, y north (m)."""
    g = ((np.arange(res) + .5) / res - .5) * size; x, y = np.meshgrid(g, -g); lo, la = tan2ll(lon0, lat0, x / R, y / R); return lo, la, x.astype(F), y.astype(F)

def edge_w(res, frac=.15):
    """0 at the border, 1 inside frac"""
    g = (np.arange(res) + .5) / res; d = np.minimum(g, 1 - g); w = np.clip(np.minimum.outer(d, d) / frac, 0, 1); return (w*w*(3 - 2*w)).astype(F)

def fbm(res, beta=2.2, lo=2, hi=None, seed=0):
    """spectral fractal noise tile, unit variance, wavelengths between res/lo and res/hi pixels."""
    rng = np.random.default_rng(seed); f = np.hypot(np.fft.fftfreq(res)[:, None], np.fft.rfftfreq(res)[None]) * res; hi = hi or res / 2
    a = np.where((f >= lo) & (f <= hi), np.maximum(f, 1)**(-beta / 2 - .5), 0); s = np.fft.irfft2(a * np.exp(2j*np.pi*rng.random(f.shape)), s=(res, res)); return (s / s.std()).astype(F)

def craters(h, px, dens=1., dmin=4, dmax=60, seed=0, depth=.2, mask=None, fresh=(.3, 1.)):
    """Stamp simple bowl craters (power-law sizes) onto a height tile. px = metres per pixel, diameters in pixels."""
    rng = np.random.default_rng(seed); H, W = h.shape; n = int(dens * H * W / 900.)
    u = rng.random(n); D = (dmin**-2 * (1 - u) + dmax**-2 * u)**-.5; o = h.copy()
    for d in np.sort(D)[::-1]:
        cx, cy = rng.random() * W, rng.random() * H
        if mask is not None and mask[int(cy), int(cx)] < rng.random(): continue
        r = d / 2; e = int(r * 2.6) + 2; x0, x1, y0, y1 = max(0, int(cx) - e), min(W, int(cx) + e), max(0, int(cy) - e), min(H, int(cy) + e)
        if x1 <= x0 or y1 <= y0: continue
        X, Y = np.meshgrid(np.arange(x0, x1) - cx, np.arange(y0, y1) - cy); q = np.hypot(X, Y) / r; q *= 1 + .06*np.sin(3*np.arctan2(Y, X) + rng.random()*6)
        fr = rng.uniform(*fresh); dep = depth * d * px * fr; rim = .22 * dep
        z = np.where(q < 1, -dep + (dep + rim) * q**2.2, rim * np.maximum(q, 1.)**-3.2 * np.clip((2.6 - q) / 1.6, 0, 1))
        k = np.clip((1.05 - q) * 4, 0, 1) * .55 * fr; s = o[y0:y1, x0:x1]; m = float(np.median(s)); o[y0:y1, x0:x1] = s * (1 - k) + m * k + z
    return o.astype(F)

# ------------------------------------------------------------------ inspection
def shade_globe(rgb_lin, h, R, lon0, lat0, sun=(-55, 10), size=460, exag=1., expo=None, lambert=.5, roll=0.):
    """Orthographic render. sun = (azimuth offset east, elevation offset) from sub-observer point in degrees."""
    g = (np.arange(size) + .5) / size * 2.08 - 1.04; x, y = np.meshgrid(g, -g); cr, sr = np.cos(roll*D2R), np.sin(roll*D2R); x, y = cr*x - sr*y, sr*x + cr*y
    r2 = x*x + y*y; z = np.sqrt(np.maximum(1 - r2, 0)); a, p = lon0*D2R, lat0*D2R
    u = np.array([np.cos(p)*np.cos(a), np.cos(p)*np.sin(a), np.sin(p)]); e = np.array([-np.sin(a), np.cos(a), 0]); n = np.cross(u, e)
    d = e[:, None, None]*x + n[:, None, None]*y + u[:, None, None]*z; lo = np.arctan2(d[1], d[0])*R2D; la = np.arcsin(np.clip(d[2], -1, 1))*R2D
    A = sample(rgb_lin, lo, la, cv2.INTER_AREA if False else cv2.INTER_LINEAR); H, W = h.shape; q = 180 / H * .7
    cl = np.maximum(np.cos(la*D2R), .05); sm = lambda o, t: sample(h, o, t, cv2.INTER_LINEAR)
    gx = (sm(lo + q/cl, la) - sm(lo - q/cl, la)) / (2*q*D2R*R); gy = (sm(lo, np.clip(la + q, -90, 90)) - sm(lo, np.clip(la - q, -90, 90))) / (2*q*D2R*R)
    E = np.stack([-np.sin(lo*D2R), np.cos(lo*D2R), 0*lo]); Nn = np.stack([-np.sin(la*D2R)*np.cos(lo*D2R), -np.sin(la*D2R)*np.sin(lo*D2R), np.cos(la*D2R)])
    nn = d - exag*(gx*E + gy*Nn); nn /= np.linalg.norm(nn, axis=0)
    sa, se = sun[0]*D2R, sun[1]*D2R; s = u*np.cos(se)*np.cos(sa) + e*np.cos(se)*np.sin(sa) + n*np.sin(se)
    mu0 = np.einsum('i,ijk->jk', s, nn); m0g = np.einsum('i,ijk->jk', s, d); mu = np.maximum(np.einsum('i,ijk->jk', u, nn), .02); mu0 = np.maximum(mu0, 0) * np.clip(m0g*12 + .6, 0, 1)
    I = (1 - lambert)*2*mu0/(mu0 + mu + 1e-3) + lambert*mu0; c = A*I[..., None]; c[r2 > 1] = 0
    if expo is None: expo = .85 / max(np.percentile(c[r2 < 1].max(-1), 99), 1e-4)
    return (lin2srgb(c*expo)*255).astype(np.uint8)

def hillshade(h, px, az=315, el=35, exag=1.):
    gy, gx = np.gradient(h, px); a, e = az*D2R, el*D2R; s = np.array([np.sin(a)*np.cos(e), np.cos(a)*np.cos(e), np.sin(e)]); nx, ny = -gx*exag, gy*exag
    return (np.clip((nx*s[0] + ny*s[1] + s[2]) / np.sqrt(nx*nx + ny*ny + 1), 0, 1) * 255).astype(np.uint8)

def save_png(name, a):
    p = os.path.join(WORK, name); a = np.asarray(a); a = np.clip(a, 0, 255).astype(np.uint8); cv2.imwrite(p, a[..., ::-1] if a.ndim == 3 else a); return p
