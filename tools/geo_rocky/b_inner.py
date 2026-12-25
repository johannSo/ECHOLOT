"""Moon, Mercury, Mars: true DEMs + calibrated albedo."""
from common import *
S3 = '/vsicurl/https://asc-pds-services.s3.us-west-2.amazonaws.com/mosaic/'

def ldem():
    a = np.fromfile(SRC + '/ldem_16.img', '<i2').reshape(2880, 5760).astype(F) * .5     # LOLA GDR: metres above 1737.4 km, lon 0..360
    return np.roll(a, 2880, 1)

def moon():
    R = 1737400.; h0 = ldem(); h4 = cv2.resize(h0, (4096, 2048), interpolation=cv2.INTER_AREA)
    w3 = np.array([.2126, .7152, .0722], F); a = read_eq(SRC + '/lroc_color_poles_8k.tif', 8192, 4096); a /= 255; L = srgb2lin(a).astype(F) @ w3; del a; lon, lat = grid(8192, 4096)
    n = read_eq(SRC + '/lroc_color_16bit_srgb_8k.tif', 4096, 2048); n = srgb2lin(n / 65535.).astype(F)
    # shading only survives in the polar parts of the WAC mosaic -> regress it out against LOLA there
    l4 = cv2.resize(L, (4096, 2048), interpolation=cv2.INTER_AREA); _, sh = deshade(l4, h4, R, deg=2.5)
    pw = np.clip((np.abs(lat) - 55) / 10, 0, 1)[:, None].astype(F); L = L / (1 + cv2.resize(sh, (8192, 4096), interpolation=cv2.INTER_LINEAR) * (.35 + .65 * pw))
    g = (.118 * (L / np.median(L[::8, ::8])) ** .92).astype(F); del L                   # normal albedo: highlands ~0.13, maria ~0.06 (LOLA/ROLO)
    c = n / np.maximum(n @ w3, 1e-3)[..., None]; c = np.clip(c / np.median(c.reshape(-1, 3)[::50], 0), .7, 1.4) ** .8
    c *= np.array([1.13, 1., .83], F)                     # mean lunar spectral slope 650/550/450 nm
    rgb = cv2.resize(c.astype(F), (8192, 4096), interpolation=cv2.INTER_LINEAR); rgb *= g[..., None]; print('moon alb', np.percentile(g[::8, ::8], [1, 50, 99])); del g, c, n
    col = save_color('moon', rgb, scale=.36)
    hh = dict(file='moon/height.bin', source='LOLA GDR LDEM_16 (LRO), resampled to 4096x2048', **save_height(OUT + '/moon/height.bin', h4, scale=2.))
    # inset Daedalus: SLDEM2015 (LOLA + Kaguya TC) 512 ppd window
    la0, lo0, size, res = -5.9, 179.4, 30720., 1024
    lo, la, x, y = site_grid(la0, lo0, size, res, R)
    with rasterio.open(S3 + 'LolaKaguya_Topo/Lunar_LRO_LOLAKaguya_DEMmerge_60N60S_512ppd.tif') as d:
        T = d.transform; k = R * D2R; cx, ry = ((lo0 % 360 + 180) % 360 - 180) * k, la0 * k; px = int((cx - T.c) / T.a); py = int((ry - T.f) / T.e)
        x0 = min(px - 330, d.width - 660); w = d.read(1, window=Window(x0, py - 330, 660, 660)).astype(F) * .5
        mx = ((lo * k - T.c) / T.a - x0 - .5).astype(F); my = ((la * k - T.f) / T.e - (py - 330) - .5).astype(F)
    h = mapc(w, mx, my); print('daedalus', w.min(), w.max(), np.isfinite(h).all())
    np.save(WORK + '/daedalus_raw.npy', h)
    h = craters(h, size / res, dens=1.5, dmin=3, dmax=9, seed=3, depth=.16, fresh=(.15, .8)); h += fbm(res, 2.4, 256, seed=2) * .5
    entry('moon', R, col, hh, [], 'LRO WAC albedo, natural lunar colour slope.')

def mercury():
    R = 2439400.; h = read_eq(SRC + '/Mercury_Messenger_USGS_DEM_Global_665m_v2.tif', 4096, 2048, left=0) * .5
    m = read_eq(SRC + '/Mercury_MESSENGER_MDIS_Basemap_MD3Color_Mosaic_Global_665m.tif', 4096, 2048); m = np.where(m.min(-1, keepdims=True) < 3, np.nan, m)
    print('void', np.isnan(m).any(-1).mean(), np.isnan(h).mean()); h = np.where(np.isfinite(h), h, sph_blur(h, 2.)); L = np.nanmean(m, -1)
    for r in (0, 2048):
        _, s = deshade(L, np.roll(h, r, 1), R); print('roll', r, 'explained', float(np.nanstd(s)))
    L, sh = deshade(L, h, R, deg=2.); ch = np.clip(m / np.nanmean(m, -1, keepdims=True), .6, 1.6); ch[~np.isfinite(L)] = np.nan
    v = np.isfinite(L); L = np.clip(L, 0, 260)
    if not v.all():
        L, c0, c1, c2 = synth_fill([L, ch[..., 0], ch[..., 1], ch[..., 2]], v, half_deg=6, n=2500, feather=1.); ch = np.stack([c0, c1, c2], -1)
    g = .035 + .10 * np.clip(L, 5, None) / 93.; ch = np.clip(ch, .7, 1.4) ** .16      # MD3 colour is 1000/750/430 nm, hugely stretched
    rgb = g[..., None] * ch * np.array([1.12, 1., .85], F); col = save_color('mercury', rgb, scale=.42)
    h2 = cv2.resize(h, (2048, 1024), interpolation=cv2.INTER_AREA)
    hh = dict(file='mercury/height.bin', source='MESSENGER USGS stereo DEM 665 m v2', **save_height(OUT + '/mercury/height.bin', h2, scale=2.))
    la0, lo0, size, res = 27.05, 118.3, 40960., 1024; lo, la, x, y = site_grid(la0, lo0, size, res, R)
    with rasterio.open(SRC + '/Mercury_Messenger_USGS_DEM_Global_665m_v2.tif') as d:
        k = R * D2R; px = int(lo0 / 360 * d.width); py = int((90 - la0) / 180 * d.height); q = 60; w = d.read(1, window=Window(px - q, py - q, 2*q, 2*q)).astype(F) * .5
        mx = (lo / 360 * d.width - (px - q) - .5).astype(F); my = ((90 - la) / 180 * d.height - (py - q) - .5).astype(F)
    w = nd.gaussian_filter(np.where(w < -15000, np.median(w), w), .8); b = mapc(w, mx, my)
    with rasterio.open(S3 + 'Mercury_MESSENGER_MDIS_Basemap_BDR_Mosaic_Global_166m.tif') as d:
        kx, ky = d.width / 360, d.height / 180; px = int((lo0 + 180) * kx); py = int((90 - la0) * ky); q = 200; im = d.read(1, window=Window(px - q, py - q, 2*q, 2*q)).astype(F)
        mx = ((lo + 180) * kx - (px - q) - .5).astype(F); my = ((90 - la) * ky - (py - q) - .5).astype(F)
    I = mapc(im, mx, my); np.save(WORK + '/raditladi_img.npy', I); I = np.tanh((I / cv2.GaussianBlur(I, (0, 0), 90) - 1) / .5) * .5
    d1, _ = pclin_flat(I.astype(F), np.full(res, size/res), size/res, T=256, wrapx=False, hp=.01, axis_smooth=9, sgn_smooth=9)
    hp = d1 * 1.0; h = b + (hp - cv2.GaussianBlur(hp, (0, 0), 28)) * edge_w(res); print('raditladi', b.min(), b.max(), hp.std())
    h = craters(h, size/res, dens=1.4, dmin=3, dmax=16, seed=5, depth=.18); h += fbm(res, 2.4, 200, seed=6) * .8; np.save(WORK + '/site_raditladi.npy', h)
    s = dict(name='raditladi', lat=la0, lon=lo0, sizeMeters=size, file='mercury/site_raditladi.bin', source='USGS stereo DEM 665 m + photoclinometry on MDIS BDR 166 m; craters < 600 m statistical', **save_height(OUT + '/mercury/site_raditladi.bin', h, scale=.1))
    entry('mercury', R, col, hh, [s], 'MESSENGER MDIS; enhanced colour reduced to natural grey-brown.')

def mola():
    a = np.fromfile(SRC + '/megt90n000eb.img', '>i2').reshape(2880, 5760).astype(F); return np.roll(a, 2880, 1)

def mars():
    R = 3396190.; h = cv2.resize(mola(), (4096, 2048), interpolation=cv2.INTER_AREA); W, H = 8192, 4096
    v = read_eq(SRC + '/Mars_Viking_ClrMosaic_global_925m.tif', W, H); L = v.mean(-1); L = np.where(L < 4, np.nan, L)
    l4 = cv2.resize(np.nan_to_num(L, nan=np.nanmean(L)), (4096, 2048), interpolation=cv2.INTER_AREA); _, sh = deshade(l4, h, R, deg=2.); print('mars shading std', sh.std())
    L = L / (1 + .9 * cv2.resize(sh, (W, H), interpolation=cv2.INTER_LINEAR)); lon, lat = grid(W, H)
    t = read_eq(SRC + '/Mars_MGS_TES_Albedo_mosaic_global_7410m.tif', 2880, 1440); t[(t < .04) | (t > .7)] = np.nan
    t = np.where(np.isfinite(t), t, sph_blur(t, 1.5)); t = nd.median_filter(t, 5); t = cv2.resize(sph_blur(t, .35), (W, H), interpolation=cv2.INTER_CUBIC)
    m = modulation(L, 2.6, clip=.6); a = t * (1 + 1.15 * m)
    # polar caps from Viking itself (permanent caps, colour ratio B/R high & bright)
    br = v[..., 2] / np.maximum(v[..., 0], 1); capn = np.clip((lat - 76) / 4, 0, 1)[:, None]; caps_ = np.clip((-lat - 78) / 5, 0, 1)[:, None]
    vv = v.mean(-1); cap = np.clip((br - .62) / .2, 0, 1) * np.clip((vv - 105) / 60, 0, 1) * np.maximum(capn, caps_)
    pol = np.clip((np.abs(lat) - 74) / 6, 0, 1)[:, None]; ap = .20 * np.nan_to_num(L, nan=np.nanmean(L)) / np.nanmedian(L[np.abs(lat) < 60]); a = a * (1 - pol) + np.clip(ap, .1, .26) * pol
    # natural colour: reflectance at 650/550/450 nm for dark basaltic sand ... bright dust (telescopic + Rosetta/EMM/HST visual colour)
    rgb = ramp(a, [(.06, (.064, .047, .036)), (.11, (.118, .078, .051)), (.16, (.182, .108, .060)), (.22, (.265, .148, .072)), (.28, (.340, .192, .092)), (.34, (.405, .246, .128)), (.45, (.49, .35, .22))])
    # keep a little real colour variety from Viking (ratio), strongly damped
    vb = np.nan_to_num(np.log(np.maximum(v[..., 2], 4) / np.maximum(v[..., 0], 4))); vb = np.clip(vb - sph_blur(vb.astype(F), 12), -.5, .5) * .18; rgb[..., 2] *= np.exp(vb); rgb[..., 0] *= np.exp(-.3 * vb)
    ice = np.array([.74, .69, .62], F) * np.clip(vv / 200, .6, 1.1)[..., None]; rgb = rgb * (1 - cap[..., None]) + ice * cap[..., None]; print('mars', rgb.reshape(-1, 3).mean(0))
    # pole singularity: average the outermost rows
    for sl in (slice(0, 24), slice(-24, None)): q = rgb[sl]; rgb[sl] = q * .3 + q.mean((0, 1)) * .7
    col = save_color('mars', rgb, scale=.8)
    hh = dict(file='mars/height.bin', source='MGS MOLA MEGDR 1/16 deg, resampled to 4096x2048', **save_height(OUT + '/mars/height.bin', h, scale=4.))
    entry('mars', R, col, hh, [], 'TES bolometric albedo + deshaded Viking MDIM detail, recoloured to natural colour.')

if __name__ == '__main__':
    for n in sys.argv[1:]: globals()[n]()
