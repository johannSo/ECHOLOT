"""Icy / rocky satellites without a global stereo DEM: photoclinometry + void synthesis. Also Enceladus (true DEM) and Titan (Cassini)."""
from common import *
J = '_Voyager_GalileoSSI_global_mosaic_'

def flat_void(L, px=6):
    """mosaics mark gaps with constant grey: detect zero local variance"""
    v = np.isfinite(L); a = np.where(v, L, 0).astype(F); m = cv2.blur(a, (px*2+1, px*2+1)); s = cv2.blur(a*a, (px*2+1, px*2+1)) - m*m
    bad = (s < .15) | ~v; bad = cv2.dilate(bad.astype(np.uint8), np.ones((px*2+3, px*2+3), np.uint8)) > 0
    return ~bad

def relief(h, rms, deg=9., power=.65, clip=4.):
    v = np.sqrt(np.maximum(sph_blur(h*h, deg), 0)); h = h * (v.mean() / np.maximum(v, v.mean()*.12))**power; h = h / h.std(); h = clip*np.tanh(h/clip); return (h / h.std() * rms).astype(F)

def up(a, W, H):
    f = W//a.shape[1]; return cv2.resize(wrap(a, 2), ((a.shape[1]+4)*f, (a.shape[0]+4)*f), interpolation=cv2.INTER_CUBIC)[2*f:-2*f, 2*f:-2*f]
def longwave(W, H, seed, rms, deg=45, oct=5, gain=.55): return up(sph_noise(512, 256, deg, seed, oct, gain), W, H) * rms

def seam_norm(L, deg=20, keep=.75):
    """flatten frame-to-frame brightness offsets at very long wavelengths"""
    b = sph_blur(L, deg); m = np.nanmean(b); return L * (m / b)**(1 - keep)

def poisson_deseam(l, ok, thr=.035, win=11, grow=1, clipg=.12):
    """remove hard frame borders: one-pixel steps that stand out from the median gradient of their neighbourhood are deleted, then the field is re-integrated (periodic in lon)"""
    from scipy.fft import dctn, idctn, fft, ifft, dct, idct
    H, W = l.shape; a = np.where(ok, l, 0).astype(F); gx = np.roll(a, -1, 1)-a; gy = np.zeros_like(a); gy[:-1] = a[1:]-a[:-1]; okx = ok & np.roll(ok, -1, 1); oky = np.zeros_like(ok); oky[:-1] = ok[1:] & ok[:-1]
    gx[~okx] = 0; gy[~oky] = 0
    for g, ax in ((gx, 1), (gy, 0)):
        md = nd.median_filter(g, size=(1, win) if ax else (win, 1), mode='wrap' if ax else 'nearest'); bad = np.abs(g-md) > thr
        # a frame border is long: keep only elongated detections across the gradient direction
        q = cv2.blur(bad.astype(F), (1, 9) if ax else (9, 1))+cv2.blur(cv2.dilate(bad.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(F), (9, 9))*.4; bad &= q > .30
        if grow: bad = cv2.dilate(bad.astype(np.uint8), np.ones((1, 2*grow+1) if ax else (2*grow+1, 1), np.uint8)) > 0
        g[bad] = np.clip(md[bad], -.01, .01); np.clip(g, -clipg, clipg, out=g)
    div = gx-np.roll(gx, 1, 1); div[0] += gy[0]; div[1:] += gy[1:]-gy[:-1]
    f = fft(dct(div, 2, axis=0, norm='ortho'), axis=1); ky = (2*np.cos(np.pi*np.arange(H)/H)-2)[:, None]; kx = (2*np.cos(2*np.pi*np.arange(W)/W)-2)[None]; k = ky+kx-1e-7; k[0, 0] = -1; f /= k; f[0, 0] = 0
    u = idct(np.real(ifft(f, axis=1)), 2, axis=0, norm='ortho').astype(F); return u-u[ok].mean()+a[ok].mean()

def crater_sphere(h, R, n, dmin, dmax, seed, depth=.12, alb=None, mask=None, ray=.0):
    """stamp n craters (diameter km) on an equirect height map (and optional bright rims/ejecta on alb)."""
    rng = np.random.default_rng(seed); H, W = h.shape; lon, lat = grid(W, H); u = rng.random(n); D = (dmin**-1.9*(1-u) + dmax**-1.9*u)**(-1/1.9)*1000
    la = np.arcsin(rng.uniform(-1, 1, n))*R2D; lo = rng.uniform(-180, 180, n)
    for d, a0, o0 in sorted(zip(D, la, lo), reverse=True):
        i, j = int((90-a0)/180*H), int((o0+180)/360*W) % W
        if mask is not None and not mask[i, j]: continue
        ang = d/2/R*R2D; e = ang*3; r0, r1 = max(0, int((90-a0-e)/180*H)), min(H, int((90-a0+e)/180*H)+2); cl = np.cos(min(89.5, abs(a0)+e)*D2R); sp = min(180, e/cl)
        cc = np.arange(int((o0-sp+180)/360*W), int((o0+sp+180)/360*W)+2)[:W]; ix = np.ix_(np.arange(r0, r1), cc % W); LO, LA = np.meshgrid((cc+.5)/W*360-180-o0, lat[r0:r1])
        c = np.sin(a0*D2R)*np.sin(LA*D2R)+np.cos(a0*D2R)*np.cos(LA*D2R)*np.cos(LO*D2R); q = np.arccos(np.clip(c, -1, 1))*R2D/ang; fr = rng.uniform(.25, 1)
        dep = depth*d*fr*min(1, (15000/d)**.55); rim = .25*dep; cp = .35*dep*np.exp(-(q/.18)**2)*(d > 25000)
        z = np.where(q < 1, -dep+(dep+rim)*np.maximum(q, .55)**3, rim*np.maximum(q, 1)**-3.5) + cp; h[ix] += z*np.clip((3-q), 0, 1)
        if alb is not None: alb[ix] *= 1 + ray*fr*np.exp(-np.maximum(q-.9, 0)*2.2)*(.6+.4*(q > .8))
    return h

def fill_voids(L, h, v, half=12, n=1600, seed=1, feather=2.):
    v = v & np.isfinite(L); 
    if v.all(): return L, h
    l = np.where(v, np.log(np.maximum(np.nan_to_num(L, nan=1), 1e-3)), np.nan); a, b = synth_fill([l.astype(F), np.where(v, h, np.nan)], v, half_deg=half, n=n, seed=seed, feather=feather)
    return np.exp(a).astype(F), b.astype(F)

def resharpen(L, h, seed, half=8, hd=1.0, thr=.42, n=3000, cap=1.35, ray=.45, coarse=.55):
    """equalise mosaics made of sharp and blurry frames. Blurry frames (weak energy at the finest scales) get patches of real sharp terrain below hd degrees, everything
    coarser stays as observed; over-contrasty low-sun frames are damped; relief that photoclinometry made out of bright rays is reduced."""
    H, W = L.shape; l = np.log(np.maximum(L, 1e-3)).astype(F); _, lat = grid(W, H); belt = np.abs(lat) < 70
    d = l-sph_blur(l, .16); e = np.sqrt(np.maximum(sph_blur(d*d, 1.6), 0)); ref = np.percentile(e[belt][:, ::4], 80); hi = sph_blur((e > thr*ref).astype(F), 1.2) > .5; print('  sharp fraction', round(float(hi[belt].mean()), 3), flush=True); del d
    f = l-sph_blur(l, 1.2); e2 = np.sqrt(np.maximum(sph_blur(np.clip(f, -.5, .25)**2, 1.5), 0)); r2 = np.median(e2[belt]); l = l-f*(1-np.minimum(1, cap*r2/np.maximum(e2, 1e-6))); del f, e2
    br = np.clip((l-sph_blur(l, 12)-.18)/.25, 0, 1); hl = sph_blur(h, 1.); w = sph_blur(hi.astype(F), .8); h = h-hl*(1-(1-ray*br)*(coarse+(1-coarse)*w)); del br, hl
    if hi.mean() > .97 or hi.mean() < .05: return np.exp(l), h
    a, b = synth_fill([l, h.astype(F)], hi, half_deg=half, n=n, seed=seed, feather=1.5, hp=hd, lowmask=np.ones_like(hi)); return np.exp(a).astype(F), b.astype(F)

def basin(h, R, la0, lo0, D, depth, peak=.35, rim=.18):
    H, W = h.shape; lon, lat = grid(W, H); LO, LA = np.meshgrid(lon, lat); c = np.sin(la0*D2R)*np.sin(LA*D2R)+np.cos(la0*D2R)*np.cos(LA*D2R)*np.cos((LO-lo0)*D2R); q = np.arccos(np.clip(c, -1, 1))*R/(D*500.)
    z = np.where(q < 1, -1+(1+rim)*np.clip((q-.55)/.45, 0, 1)**1.6, rim*np.maximum(q, 1)**-3.2)+peak*np.exp(-(q/.13)**2); return h+(depth*z*np.clip(4-q, 0, 1)).astype(F)

def finish(bid, R, rgb, h, HW, scale, src, notes, sites=(), hs=None, **kw):
    """write colour + height; pole rows averaged to avoid pinching"""
    for sl in (slice(0, 6), slice(-6, None)): q = rgb[sl]; rgb[sl] = q*.4 + q.mean((0, 1))*.6
    col = save_color(bid, rgb, scale=scale); hh = cv2.resize(h, (HW, HW//2), interpolation=cv2.INTER_AREA)
    hm = dict(file=f'{bid}/height.bin', source=src, **save_height(f'{OUT}/{bid}/height.bin', hh, scale=hs)); entry(bid, R, col, hm, sites, notes, **kw)

def callisto():
    R = 2410300.; L = read_eq(SRC+'/Callisto'+J+'1km.tif', 4096, 2048, left=0); v = flat_void(L); L[~v] = np.nan
    h, s = pclin_globe(L, R, bg=4, sgn_smooth=4); h = relief(h, 260); L2 = L/(1 + .7*s); L2 = seam_norm(L2, 14, .55); L2, h = fill_voids(L2, h, v, 11); L2, h = resharpen(L2, h, 13, thr=.68, hd=1.4)
    h += longwave(4096, 2048, 3, 350); t = np.log(L2/np.median(L2)); print(np.percentile(t, [1, 50, 99])); a = .15*np.exp(np.clip(t, -1.0, 1.0)*1.5)
    rgb = ramp(a, [(.05, (.056, .047, .036)), (.12, (.139, .117, .088)), (.2, (.225, .197, .157)), (.4, (.42, .395, .345)), (.7, (.72, .70, .65))])
    finish('callisto', R, rgb, h, 2048, .75, 'photoclinometry from Voyager/Galileo mosaic (rms 260 m) + synthetic long wavelengths', 'No published global DEM is freely available. Polar gaps synthesised from neighbouring terrain.', hs=1.)

def ganymede():
    R = 2632345.; g = read_eq(SRC+'/Ganymede'+J+'1km.tif', 4096, 2048, left=0); c = read_eq(SRC+'/Ganymede_Voyager_GalileoSSI_Global_ClrMosaic_1435m.tif', 4096, 2048, left=0); v = flat_void(g); L = np.where(v, g, np.nan)
    h, s = pclin_globe(L, R, bg=4, sgn_smooth=4); h = relief(h, 230); L2 = seam_norm(L/(1 + .75*s), 16, .8); L2, h = fill_voids(L2, h, v, 11, seed=2); L2, h = resharpen(L2, h, 14); h += longwave(4096, 2048, 4, 300)
    t = np.log(L2/np.median(L2)); print(np.percentile(t, [1, 50, 99])); t = np.where(t < 0, -1.1*np.tanh(-t/1.1), .75*np.tanh(np.maximum(t, 0)/.75)); a = .36*np.exp(t*1.7)
    rgb = ramp(a, [(.12, (.150, .112, .080)), (.25, (.285, .238, .182)), (.4, (.425, .388, .325)), (.6, (.61, .585, .53)), (.85, (.86, .85, .81))])
    # regional hue from the colour mosaic at long wavelengths only (its frame seams are strong)
    cc = srgb2lin(c/255.); r = np.log(np.maximum(cc[..., 0], .01)/np.maximum(cc[..., 2], .01)); r[~np.isfinite(r) | (np.nanmin(c, -1) < 8)] = np.nan; r = sph_blur(r, 5); r = np.clip(r - np.nanmedian(r), -.4, .4)*.25; rgb[..., 0] *= np.exp(r*.5); rgb[..., 2] *= np.exp(-r*.5)
    finish('ganymede', R, rgb, h, 2048, 1., 'photoclinometry from Voyager/Galileo mosaic (rms 230 m) + synthetic long wavelengths', 'No free global DEM. Polar gaps synthesised.', hs=1.)

def io():
    R = 1821460.; g = read_eq(SRC+'/Io_Galileo_SSI_Global_Mosaic_1km.tif', 4096, 2048); c = read_eq(SRC+'/Io_GalileoSSI-Voyager_Global_Mosaic_ClrMerge_1km.tif', 4096, 2048); c = np.where(np.isfinite(c), c, sph_blur(c, 2)); c = np.maximum(c, 3)
    L = c @ np.array([.35, .5, .15], F); gg = np.where(np.isfinite(g), g, L); h, s = pclin_globe(gg.astype(F), R, bg=3, sign_mode='ridges', sgn_smooth=5); h = relief(h, 160, power=.4, clip=5)
    lon, lat = grid(4096, 2048); LO, LA = np.meshgrid(lon, lat); N = up(sph_noise(2048, 1024, 5, 5, 5, .6), 4096, 2048)
    # tallest catalogued mountains (Schenk et al. 2001; White et al. 2014): lat, lonE, height m, radius km, elongation, strike
    M = [(-9.7, 89.5, 16500, 75, 1.6, 20), (8.4, 123.6, 12000, 60, 1.8, 70), (-46.3, 20.1, 10500, 95, 1.4, 40), (-69.6, -46.8, 9500, 80, 1.5, 100), (-28.6, -161.3, 9000, 95, 1.3, 30), (16.4, -88.3, 8000, 90, 1.5, 60), (-38.0, 58, 7800, 60, 1.7, 10), (-10.6, 81.0, 8000, 70, 2., 150), (61.5, -121, 7000, 80, 1.6, 80), (-34.2, -153.5, 7500, 50, 1.5, 120), (47.7, 152.6, 6500, 70, 1.8, 30), (-2.5, 88, 6000, 60, 1.8, 170), (21.7, -145, 6000, 55, 1.6, 45), (30, 27, 5500, 60, 1.6, 0), (-22, 48.6, 6500, 60, 1.4, 60)]
    mt = np.zeros_like(h)
    for a0, o0, ht, r, el, st in M:
        c0 = np.sin(a0*D2R)*np.sin(LA*D2R)+np.cos(a0*D2R)*np.cos(LA*D2R)*np.cos((LO-o0)*D2R); m = c0 > np.cos(8*D2R)
        x = (np.cos(LA[m]*D2R)*np.sin((LO[m]-o0)*D2R))*R/1000; y = (np.cos(a0*D2R)*np.sin(LA[m]*D2R)-np.sin(a0*D2R)*np.cos(LA[m]*D2R)*np.cos((LO[m]-o0)*D2R))*R/1000
        cs, sn = np.cos(st*D2R), np.sin(st*D2R); u, w = (x*sn+y*cs)/el, x*cs-y*sn; q = np.hypot(u, w)/r*(1+.16*N[m]); z = np.clip(1-q, 0, 1); asym = 1+.35*np.clip(w/r, -1, 1); mt[m] = np.maximum(mt[m], ht*z**.75*asym*(.8+.2*np.clip(N[m], -1, 1)))
    h = h + mt + longwave(4096, 2048, 6, 350, 60)
    d = L/(1+.55*s); c = c*(d/L)[..., None]; q = srgb2lin(np.clip(c, 0, 255)/255.); Y = q @ np.array([.2126, .7152, .0722], F); print('io src', np.percentile(q.reshape(-1, 3), 50, 0))
    # USGS merge uses NIR/green/violet: compress chroma towards the true-colour ratio (HST/Galileo true-colour discs: pale yellow, R:G:B ~ 1.06:1:.53)
    ra = np.log(np.maximum(q, 1e-3)/np.maximum(Y, 1e-3)[..., None]); med = np.median(ra.reshape(-1, 3), 0); ra = (ra-med)*np.array([.55, .5, .5], F)
    A = .56*np.exp(.72*np.clip(np.log(np.maximum(Y, 1e-3)/np.median(Y)), -2.2, .75)); pc = np.clip((np.abs(LA)-38)/38, 0, 1)[..., None]*np.array([.0, -.16, -.34], F)*(.7+.3*np.clip(N, -1, 1))[..., None]; tint = np.log(np.array([1.14, .97, .47], F)); rgb = A[..., None]*np.exp(ra+tint+pc)*(1-.14*np.clip((np.abs(LA)-38)/38, 0, 1)[..., None])
    rgb = .97*np.tanh(rgb/.97*1.02)
    finish('io', R, rgb, h, 2048, 1., 'photoclinometry (rms 160 m) + 15 tallest mountains modelled from the published catalogue (position, height)', 'USGS colour merge re-balanced to true colour. The stereo DEM of White et al. is not freely downloadable.', hs=2.)

def europa():
    R = 1560800.; L = read_eq(SRC+'/Europa'+J+'500m.tif', 4096, 2048, left=0); v = flat_void(L); L = np.where(v, L, np.nan); print('void', 1-v.mean())
    h, s = pclin_globe(L, R, bg=3, sign_mode='ridges', sgn_smooth=5); h = relief(h, 60, power=.75, clip=4); L2 = seam_norm(L/(1+.85*s), 12, .8); L2, h = fill_voids(L2, h, v, 9, seed=4); L2, h = resharpen(L2, h, 15, cap=2.4)
    h += longwave(4096, 2048, 7, 110, 30); lon, lat = grid(4096, 2048); LO, LA = np.meshgrid(lon, lat)
    t = np.log(L2/np.median(L2)); print(np.percentile(t, [1, 50, 99]))
    # trailing hemisphere (270W = 90E) is darker and redder (sulphur implantation)
    tr = np.clip(np.cos(LA*D2R)*np.cos((LO-90)*D2R), -1, 1); t = t-.045*tr; t = np.where(t < 0, -.55*np.tanh(-t/.55), .30*np.tanh(np.maximum(t, 0)/.30)); a = .62*np.exp(t*2.5-.08*tr)
    rgb = ramp(a, [(.18, (.255, .165, .100)), (.32, (.395, .295, .200)), (.45, (.515, .435, .335)), (.6, (.655, .595, .500)), (.75, (.775, .745, .680)), (.95, (.90, .885, .845))])
    r = .10*tr[..., None]*np.array([.4, 0, -1.2], F); rgb = rgb*np.exp(r); np.save(WORK+'/europa_h4.npy', h)
    finish('europa', R, rgb, h, 2048, 1., 'photoclinometry (ridges, rms 60 m) + long-wavelength swells rms 110 m', 'Relief amplitude follows published stereo work (few hundred metres). Pole caps synthesised.', sites=load_sites('europa'), hs=.25)

def load_sites(b):
    import glob; return [json.load(open(p)) for p in sorted(glob.glob(f'{WORK}/site_{b}_*.json'))]

if __name__ == '__main__':
    for n in sys.argv[1:]: globals()[n]()
