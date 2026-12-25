"""Enceladus (Schenk 2024 DEM), Titan (Cassini ISS/SAR, RADAR GTDR topography), Triton (Voyager 2)."""
from b_icy import *

def damped_chroma(p, W, H, k, left=0, deg=.6):
    c = srgb2lin(read_img_eq(p, W, H, left)/255.).astype(F); c = np.stack([sph_blur(c[..., i], deg) for i in range(3)], -1); Y = c.mean(-1, keepdims=True); r = np.log(np.maximum(c, 1e-3)/np.maximum(Y, 1e-3)); r -= np.median(r.reshape(-1, 3)[::17], 0); return np.exp(np.clip(r, -1, 1)*k).astype(F)

def enceladus():
    R = 252100.; h = read_eq(SRC+'/Enceladus_Cassini_DEM_global_200m_schenk2024.tif', 4096, 2048, left=0)*1000; L = read_eq(SRC+'/Enceladus_Cassini_mosaic_global_100m_schenk2024.tif', 4096, 2048, left=0); lon, lat = grid(4096, 2048)
    h = np.where(np.isfinite(h), h, sph_blur(h, 2)); L = np.where(np.isfinite(L), L, sph_blur(L, 2))
    # stereo noise dominates the DEM poleward of ~65 deg: low-pass it there and let photoclinometry carry the detail
    lo_ = sph_blur(h, .28); d = h-lo_; T = 1.5*np.sqrt(np.maximum(sph_blur(np.minimum(np.abs(d), 60)**2, 3), 0)); h = lo_+np.sign(d)*np.maximum(np.abs(d)-T, 0)     # soft-threshold stereo grain
    hs = sph_blur(h, .9); pc, s = pclin_globe(L, R, bg=3, sgn_smooth=4); w = np.clip((np.abs(lat)-58)/12, 0, 1)[:, None]; pc = relief(pc, 75, power=.3)
    h2 = h*(1-w)+hs*w+(pc-sph_blur(pc, .9))*(.25+.75*w); L1, sh = deshade(L, h, R, deg=2.); L = L1*(1-w)+L/(1+.8*s)*w
    t = np.log(np.maximum(L, 100)/np.median(L)); a = .90*np.exp(np.clip(t, -.6, .25)*.9); a = 1-.5*np.exp(-np.maximum(a-.5, 0)*3.2)-np.maximum(.5-a, 0)
    c = damped_chroma(IMG+'/PIA18435.jpg', 4096, 2048, .30); rgb = a[..., None]*c*np.array([.985, 1., 1.005], F); print('enc', rgb.reshape(-1, 3).mean(0))
    finish('enceladus', R, np.minimum(rgb, .99), h2, 2048, 1., 'Schenk (2024) Cassini stereo DEM, USGS Astrogeology; polar noise replaced by photoclinometry', 'Heights relative to the triaxial/spherical reference of the DEM, applied to a 252.1 km sphere.', sites=load_sites('enceladus'), hs=.25)

SEA = -950.
def gtdr():
    """Interpolated GTDR tiles; longitude is positive WEST there, so tile N090 is -180..0 E and tile N270 is 0..180 E."""
    import zipfile, gzip
    with zipfile.ZipFile(SRC+'/gtdr/gtdr.zip') as z:
        t = [np.frombuffer(gzip.decompress(z.read(f'gtdr-data/GTIEB00N{n}_T077_V01.IMG.gz')), '<f4')[-129600:].reshape(360, 360) for n in ('090', '270')]
    return np.hstack(t).astype(F)

def titan():
    R = 2575000.; W, H = 4096, 2048; L = read_eq(SRC+'/Titan_ISS_P19658_Mosaic_Global_4km.tif', W, H, left=0); v = flat_void(L, 5); L = np.where(v, L, np.nan); lon, lat = grid(W, H); LO, LA = np.meshgrid(lon, lat)
    # --- polar seas from Cassini SAR
    d = rasterio.open(SRC+'/Titan_SAR_HiSAR_MosaicThru_T104p_Jan2015_clon0_128ppd.tif'); n = int(35*d.height/180); s = d.read(1, window=Window(0, 0, d.width, n), out_shape=(int(35/180*H), W), resampling=rasterio.enums.Resampling.average).astype(F)
    sar = np.zeros((H, W), F); sar[:s.shape[0]] = s; have = np.zeros((H, W), bool); have[:s.shape[0]] = (s > 0); np.save(WORK+'/titan_sar.npy', sar)
    sb = sph_blur(np.where(have, sar, np.nan), .11); dark = (sb < 40) & have; isd = np.nan_to_num(sph_blur(L, .25), nan=200) < 62
    # seas: connected dark regions around the known maria (Kraken 68N 50E, Ligeia 79N 112E, Punga 85N 20E, Jingpo ~73N 24E) + Ontario Lacus
    box = ((LA > 57) & (LO > 18) & (LO < 82) & (LA < 81)) | ((LA > 74.5) & (LA < 82.5) & (LO > 90) & (LO < 133)) | ((LA > 82) & (LA < 88) & (LO > -10) & (LO < 60))
    m = box & (dark | (~have & isd)); ong = (np.hypot((LO-177)*np.cos(72*D2R), LA+72) < 3.4) & (np.nan_to_num(sph_blur(L, .3), nan=200) < np.nanpercentile(L[(LA < -65) & (LA > -78)], 12)); m |= ong
    core = sph_blur(m.astype(F), .45) > .5; mf = (sph_blur(m.astype(F), .10) > .5) & (sph_blur(core.astype(F), .5) > .04); lab, k = nd.label(mf); sz = np.bincount(lab.ravel(), np.cos(LA*D2R).ravel()); keep = np.where(sz > 900)[0]; keep = keep[keep > 0]; mf = np.isin(lab, keep) | (mf & ong); mf = (sph_blur(nd.binary_closing(mf, iterations=3).astype(F), .07) > .5) | mf; isl, _ = nd.label(~mf); zs = np.bincount(isl.ravel()); mf |= (zs < 160)[isl]; print('sea fraction', (mf*np.cos(LA*D2R)).sum()/np.cos(LA*D2R).sum())
    sea = np.clip((sph_blur(mf.astype(F), .07)-.5)*1.8+.5, 0, 1); os.makedirs(OUT+'/titan', exist_ok=True); cv2.imwrite(OUT+'/titan/sea.webp', (sea*255).astype(np.uint8), [cv2.IMWRITE_WEBP_QUALITY, 92]); np.save(WORK+'/titan_sea.npy', sea)
    # --- albedo: 938 nm ISS map, seams flattened, gaps synthesised
    big = nd.binary_opening(~v, iterations=9); big = nd.binary_dilation(big, iterations=12) & ~v; v = ~big; l = poisson_deseam(np.log(np.maximum(np.nan_to_num(L, nan=130), 20)), v); l = l-low_fill(l, v & ~mf, 38)*.85; wb = np.clip(np.minimum((LO+2)/14, (112-LO)/22), 0, 1)*np.clip(np.minimum((LA-46)/8, (84-LA)/4), 0, 1); l = l*(1-wb)+wb*.13*np.tanh(l/.13); Lm = np.exp(np.where(mf, np.nan, l))*130;     # one very noisy high-gain frame damped
    L2 = Lm; vv = np.isfinite(L2) & v & ~nd.binary_dilation(mf, iterations=5); h0 = np.zeros_like(L2); L2, _ = fill_voids(L2, h0, vv, 9, seed=6, n=2200); t = norm01(L2, .7, 99.5); t = np.where(t > .85, .85+.3*np.tanh((t-.85)/.3), t); t = np.clip(t, -.1, 1.15)
    del Lm, vv, isd, dark, sb, sar, have, h0, box, ong, m; rgb = ramp(t, [(-.1, (.068, .050, .034)), (.15, (.098, .073, .050)), (.5, (.165, .128, .090)), (.8, (.225, .182, .135)), (1.15, (.29, .245, .19))]); liq = np.array([.020, .018, .015], F); rgb = rgb*(1-sea[..., None])+liq*sea[..., None]
    # --- topography: Cassini RADAR GTDR (PDS, spline-interpolated altimetry + SARTopo, T77, 2 px/deg), low-passed (track artefacts), seas at one equipotential level
    h = cv2.resize(gtdr(), (1440, 720), interpolation=cv2.INTER_CUBIC); print('topo at seas', np.percentile(cv2.resize(h, (W, H))[mf], [10, 50, 90])); h = up(cv2.resize(sph_blur(h, 1.6), (1024, 512), interpolation=cv2.INTER_AREA), W, H)
    n1 = up(sph_noise(2048, 1024, 4, 8, 5, .6), W, H); h = h+28*n1; ds = sph_blur(mf.astype(F), 1.2); shore = np.clip(ds*1.6, 0, 1); land = np.maximum(SEA+18+45*np.clip(1-ds*2, 0, 1)+12*n1, SEA+4); h = h*(1-shore)+np.minimum(h, land)*shore; h = np.where(mf, SEA-20, np.maximum(h, SEA+4)); h = h.astype(F)     # sea floor 20 m below the liquid level so that a sphere at seaLevel never z-fights
    np.save(WORK+'/titan_h4.npy', h); finish('titan', R, rgb, h, 2048, .5, 'Cassini RADAR GTDR (PDS, T77, interpolated, 2 px/deg), low-passed; synthetic 30 m hills; polar seas flat', 'Albedo from Cassini ISS 938 nm (haze-corrected), tinted after Huygens DISR surface spectra. Atmosphere colour must come from the engine.', sites=load_sites('titan'), hs=.5, sea=dict(file='titan/sea.webp', w=W, h=H, seaLevel=SEA, note='255 = liquid methane/ethane; sRGB-free data texture, same equirect mapping'))

def triton():
    R = 1353400.; W, H = 4096, 2048; c = read_eq(SRC+'/Triton_Voyager2_ClrMosaic_GlobalFill_600m.tif', W, H); v = np.isfinite(c).all(-1) & (np.nan_to_num(c).max(-1) > 14); v = nd.binary_erosion(nd.binary_fill_holes(v), iterations=6); L = np.where(v, c.mean(-1), np.nan); lon, lat = grid(W, H); LO, LA = np.meshgrid(lon, lat)
    h, s = pclin_globe(L, R, bg=3, sgn_smooth=4); h = relief(np.where(v, h, 0), 95, power=.4); L2 = np.where(v, L/(1+.75*s), np.nan)
    # detail of the blurred outer longitudes comes from the sharp sub-spacecraft hemisphere, large scale stays real
    l = np.log(np.maximum(np.nan_to_num(L2, nan=1), 1)); sharp = v & (sph_blur(((LO > -62) & (LO < 78) & (LA < 38)).astype(F), 1.) > .5) & (LA > -75)
    a, b = synth_fill([np.where(v, l, 0).astype(F), h], sharp, half_deg=9, n=3000, seed=21, feather=2., hp=2.2, lowmask=v)
    # unmapped north: slow brightness variation on top of the global-mean extrapolation (never seen by any spacecraft)
    lw = np.clip(sph_blur(v.astype(F), 5)*1.6-.3, 0, 1); a = a+(1-lw)*(.10*up(sph_noise(1024, 512, 30, 5, 4, .6), W, H)-.05+.10*np.clip((LA-55)/30, 0, 1)); L2 = np.exp(a)
    h = b+longwave(W, H, 9, 130, 40); t = np.log(L2/np.median(L2)); print('triton', np.percentile(t, [1, 50, 99])); t = np.where(t < 0, -1.1*np.tanh(-t/1.1), t); A = .66*np.exp(np.minimum(t, .6)*1.15); A = np.where(A > .6, .6+.32*np.tanh((A-.6)/.32), A)
    cc = srgb2lin(np.nan_to_num(c, nan=1)/255.).astype(F); r = np.stack([np.where(v, np.log(np.maximum(cc[..., i], .01)/np.maximum(cc.mean(-1), .01)), np.nan) for i in range(3)], -1); r = np.stack([sph_blur(r[..., i], 5) for i in range(3)], -1); r = (r-np.median(r[v], 0))*lw[..., None]*np.array([.14, 0., .14], F)
    cap = 1/(1+np.exp((LA+12+6*up(sph_noise(1024, 512, 25, 6, 4, .6), W, H))/4)); tint = np.log(np.stack([1.075+.02*cap, .985+.0*cap, .93-.03*cap], -1)); rgb = A[..., None]*np.exp(r+tint)
    np.save(WORK+'/triton_h4.npy', h); finish('triton', R, np.minimum(rgb, .97).astype(F), h, 2048, 1., 'photoclinometry on Voyager 2 mosaic (rms 95 m) + synthetic long wavelengths', 'North of ~20-45N and fine detail outside 60W-80E synthesised (Voyager 2 saw 40 %). The Schenk 2021 DEM sits behind a browser check and was not used.', sites=load_sites('triton'), hs=.25)

if __name__ == '__main__':
    for n in sys.argv[1:]: globals()[n]()
