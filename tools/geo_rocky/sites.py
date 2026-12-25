"""Local insets (gnomonic tangent plane, row 0 = north). Long wavelengths come from the global height grid so that insets join seamlessly."""
from common import *

RR = dict(moon=1737400., mars=3396190., mercury=2439400., europa=1560800., enceladus=252100., titan=2575000., triton=1353400., miranda=235800.)
def put(b, name, lat, lon, size, h, src, base=None, scale=.05, **kw):
    lo, la, _, _ = site_grid(lat, lon, size, len(h), RR[b]); w = edge_w(len(h), .07); h = (h*w+gheight(b, lo, la)*(1-w)).astype(F); np.save(f'{WORK}/site_{name}.npy', h)     # outermost ring = global grid, no step
    d = dict(name=name, lat=lat, lon=lon, sizeMeters=float(size), file=f'{b}/site_{name}.bin', source=src, **save_height(f'{OUT}/{b}/site_{name}.bin', h, scale=scale), **kw)
    json.dump(d, open(f'{WORK}/site_{b}_{name}.json', 'w'), indent=1); print(b, name, h.shape, round(float(h.min()), 1), round(float(h.max()), 1)); return d

def gheight(b, lo, la, name=None):
    """the shipped global grid, sampled like the engine does (after int16 rounding differences are irrelevant)"""
    a = np.load(f'{WORK}/{name or b+"_height"}.npy'); H, W = a.shape; p = 8; w = wrap(a, p); lo = (lo + 180) % 360 - 180
    x, y = (lo.astype(np.float64)+180)/360*W-.5+p, (90-la.astype(np.float64))/180*H-.5+p; x0, y0 = int(x.min())-3, int(y.min())-3; return mapc(w[max(0, y0):int(y.max())+5, max(0, x0):int(x.max())+5], x-max(0, x0), y-max(0, y0))

def fuse(base, detail, res, sig, edge=.15):
    """base + detail, detail high-passed (sigma px) and faded out at the border"""
    return (base + (detail - cv2.GaussianBlur(detail, (0, 0), sig, borderType=cv2.BORDER_REFLECT)) * edge_w(res, edge)).astype(F)

def src_window(path, lon0, latc, lonc, q):
    """read a (2q x 2q) window of an equirect raster around lat/lon; returns array and mapper lon,lat->px"""
    d = rasterio.open(path); c = d.crs.to_dict() if d.crs else {}
    if c.get('proj') == 'longlat': kx = ky = 1.
    else: kx = ky = c['R'] * D2R
    l0 = c.get('lon_0', 0) if c.get('proj') != 'longlat' else 0; T = d.transform
    f = lambda lo, la: ((((lo - l0 + 180) % 360 - 180) * kx - T.c) / T.a, (la * ky - T.f) / T.e)
    x, y = f(np.float64(lonc), np.float64(latc)); qx, qy = q if isinstance(q, tuple) else (q, q); x0 = int(np.clip(x - qx, 0, max(0, d.width - 2*qx))); y0 = int(np.clip(y - qy, 0, max(0, d.height - 2*qy)))
    a = d.read(1, window=Window(x0, y0, min(2*qx, d.width), min(2*qy, d.height))).astype(F); a[~(a > -1e30)] = np.nan
    if d.nodata is not None: a[a == F(d.nodata)] = np.nan
    def m(lo, la): u, v = f(lo.astype(np.float64), la.astype(np.float64)); return u - x0 - .5, v - y0 - .5
    return a, m

def conamara():
    R, la0, lo0, size, res = 1560800., 9.22, 86.6, 30000., 1024; lo, la, x, y = site_grid(la0, lo0, size, res, R); px = size/res
    a, m = src_window(EUR+'/E6ESBRTPLN01_GalileoSSI_Equi-cog.tif', 180, la0, lo0, 420); a[a <= 0] = np.nan
    v = np.isfinite(a); sm = cv2.inpaint(np.clip(np.nan_to_num(a)/np.nanpercentile(a, 99.9)*255, 0, 255).astype(np.uint8), (~v).astype(np.uint8), 5, cv2.INPAINT_TELEA) if False else None
    a = np.where(v, a, np.nanmedian(a)); I = mapc(a, *m(lo, la)); vv = mapc(v, *m(lo, la)); print('coverage', (vv > .5).mean()); np.save(WORK+'/conamara_img.npy', I)
    M = I/cv2.GaussianBlur(I, (0, 0), 120) - 1; M = np.where(M > 0, .8*np.tanh(M/.8), M).astype(F)
    # sun from ESE (raft cliffs bright on the right, shadows on the left): azimuth ~108 deg, incidence ~ 70-80 deg
    kw = dict(T=256, wrapx=False, fixed_az=108.); h1, _ = pclin_flat(M, np.full(res, px), px, eps=.22, hp=.006, **kw); h2, _ = pclin_flat(M, np.full(res, px), px, eps=.12, hp=.02, **kw); h = .5*h1 + .5*h2
    # suppress along-sun streaks: subtract directional low-pass residual
    az = 108*D2R; L = 121; K = np.zeros((L, L), F); t = np.linspace(-L/2, L/2, L*4); K[np.clip((L/2 - t*np.cos(az)).astype(int), 0, L-1), np.clip((L/2 + t*np.sin(az)).astype(int), 0, L-1)] = 1; K /= K.sum()
    st = cv2.filter2D(h, -1, K, borderType=cv2.BORDER_REFLECT); st -= cv2.GaussianBlur(st, (0, 0), 12); h -= .75*st
    # raft tops: bright textured plates stand above the dark hummocky matrix -> gentle plateau lift from local texture anisotropy
    h = h/h.std()*42; h = np.where(h > 0, 170*np.tanh(h/170), 150*np.tanh(h/150)); mat = np.clip(.5 - cv2.GaussianBlur(h, (0, 0), 14)/60, 0, 1)
    h += (fbm(res, 1.6, 70, 420, seed=11)*7*(.3+.7*mat) + fbm(res, 2., 180, seed=12)*2).astype(F)
    b = gheight('europa', lo, la); h = fuse(b, h, res, 170); np.save(WORK+'/site_conamara.npy', h); print('slope p99', np.percentile(np.hypot(*np.gradient(h, px)), 99))
    i, j, sp = flat_spot(h, px, 150, h > np.percentile(h, 55)); print('landing', la[i, j], lo[i, j], sp)
    put('europa', 'conamara', la0, lo0, size, h, landing=dict(lat=round(float(la[i, j]), 4), lon=round(float(lo[i, j]), 4), height=round(float(h[i, j]), 1)), src='photoclinometry on Galileo SSI E6ESBRTPLN01 (53 m/px, USGS controlled mosaic); fractal detail < 100 m', scale=.02)

def candor():
    R, la0, lo0, size, res = 3396190., -5.78, -69.45, 46080., 1536; lo, la, x, y = site_grid(la0, lo0, size, res, R); px = size/res
    # MOLA MEGDR 1/128 deg (public domain), tile megt00n270hb: lat 0..-44, lon 270..360 E, first 1408 rows.  (The sharper HRSC blend is CC BY-SA and therefore not used.)
    a = np.fromfile(SRC+'/mola128/win.img', '>i2').reshape(-1, 11520).astype(F); mx, my = (lo.astype(np.float64) % 360-270)*128-.5, (0-la.astype(np.float64))*128-.5; x0, y0 = int(mx.min())-12, int(my.min())-12
    a = a[y0:int(my.max())+14, x0:int(mx.max())+14]; b = mapc(a, mx-x0, my-y0); b = cv2.GaussianBlur(b, (0, 0), 7)
    d = rasterio.open(WORK+'/ctx/MurrayLab_CTX_V01_E-072_N-08_Mosaic.tif'); T = d.transform; kk = 1. if abs(T.a) < .01 else R*D2R; c = d.crs.to_dict(); print(d.shape, T[:6], c)
    f = lambda lo_, la_: ((lo_*kk - T.c)/T.a, (la_*kk - T.f)/T.e); x0, y0 = f(lo.min()-.01, la.max()+.01); x1, y1 = f(lo.max()+.01, la.min()-.01); x0, y0, x1, y1 = map(int, (x0, y0, x1, y1)); fac = 4
    im = d.read(1, window=Window(x0, y0, x1-x0, y1-y0), out_shape=((y1-y0)//fac, (x1-x0)//fac), resampling=rasterio.enums.Resampling.average).astype(F); print(im.shape, im.min(), im.max())
    u, v = f(lo.astype(np.float64), la.astype(np.float64)); I = cv2.remap(im, ((u-x0)/fac-.5).astype(F), ((v-y0)/fac-.5).astype(F), cv2.INTER_CUBIC); np.save(WORK+'/candor_img.npy', I)
    M = np.tanh((I/np.maximum(cv2.GaussianBlur(I, (0, 0), 60), 5) - 1)/.45)*.45
    # illumination azimuth from regression of image modulation on the HRSC slopes (CTX: afternoon sun from the west/northwest)
    gy, gx = np.gradient(cv2.GaussianBlur(b, (0, 0), 6), px); m4 = cv2.GaussianBlur(M, (0, 0), 12); A = np.stack([gx.ravel(), -gy.ravel()], 1); w, *_ = np.linalg.lstsq(A, -m4.ravel(), rcond=None); az = np.arctan2(w[0], w[1])*R2D; print('sun az', az, 'gain', np.hypot(*w))
    h, _ = pclin_flat(M.astype(F), np.full(res, px), px, T=192, wrapx=False, fixed_az=az, eps=.2, hp=.018); h = h/.22*.75; print('detail std', h.std())
    h = 160*np.tanh(h/160); out = b + (h - cv2.GaussianBlur(h, (0, 0), 20))*edge_w(res, .1) + fbm(res, 2.2, 260, seed=3)*.35; np.save(WORK+'/site_candor.npy', out)
    # landing spot: flattest 1.2 km patch within 9 km of the wall foot
    s = np.hypot(*np.gradient(cv2.GaussianBlur(out, (0, 0), 2), px)); fl = cv2.blur(s, (41, 41)); wall = cv2.blur((s > .5).astype(F), (61, 61)); dist = nd.distance_transform_edt(wall < .35)*px
    e = edge_w(res, .12) > .99; sc = fl + np.abs(dist - 5000)/9000*.15 + (~e)*9 + (out > np.percentile(out, 45))*9; i, j = np.unravel_index(np.argmin(sc), sc.shape); print('landing', la[i, j], lo[i, j], out[i, j], 'slope', fl[i, j], 'wall dist', dist[i, j], 'relief', out.max()-out[i, j])
    put('mars', 'candor', la0, lo0, size, out, 'MGS MOLA MEGDR 1/128 deg (463 m) + photoclinometry on the CTX global mosaic (30 m)', scale=.2, landing=dict(lat=round(float(la[i, j]), 4), lon=round(float(lo[i, j]), 4), height=round(float(out[i, j]), 1)))

def poly_dist(pts, res):
    """distance (px, signed: + = right of travel direction) and arclength fraction to a smooth polyline"""
    from scipy.interpolate import splprep, splev
    p = np.array(pts, float).T; tck, _ = splprep(p, s=0, k=3); t = np.linspace(0, 1, 1500); x, y = splev(t, tck); dx, dy = splev(t, tck, der=1); Y, X = np.mgrid[:res, :res]
    from scipy.spatial import cKDTree
    d, i = cKDTree(np.c_[x, y]).query(np.c_[X.ravel(), Y.ravel()]); sg = np.sign(np.asarray(dx)[i]*(Y.ravel()-np.asarray(y)[i])-np.asarray(dy)[i]*(X.ravel()-np.asarray(x)[i])); return (d*sg).reshape(res, res).astype(F), t[i].reshape(res, res).astype(F)

def flat_spot(h, px, r_m, ok):
    s = np.hypot(*np.gradient(cv2.GaussianBlur(h, (0, 0), 1.5), px)); k = int(2*r_m/px)|1; f = cv2.blur(s, (k, k))+cv2.GaussianBlur((~ok).astype(F), (0, 0), 4)*9+(edge_w(h.shape[0], .16) < .999)*9; i, j = np.unravel_index(np.argmin(f), f.shape); return i, j, float(f[i, j])

def daedalus():
    R, la0, lo0, size, res = 1737400., -5.9, 179.4, 30720., 1024; lo, la, x, y = site_grid(la0, lo0, size, res, R); px = size/res; h = np.load(WORK+'/daedalus_raw.npy').astype(F)
    for ax in (1, 0):        # LOLA track stripes: thin features that stay coherent over > 1 km along the track
        d = h-nd.gaussian_filter1d(h, 4, axis=ax); st = nd.gaussian_filter1d(np.clip(d, -4, 4), 28, axis=1-ax); st -= nd.gaussian_filter1d(st, 6, axis=ax); h = h-st
    h = craters(h, px, dens=1.3, dmin=2.6, dmax=9, seed=3, depth=.17); h = h+.45*fbm(res, 1.8, 120, 500, 4); b = gheight('moon', lo, la); d = b-cv2.GaussianBlur(h, (0, 0), 24, borderType=cv2.BORDER_REFLECT); print('offset to LDEM', np.median(d), np.std(d)); w = edge_w(res, .1); out = ((h+np.median(d))*w+b*(1-w)).astype(F); np.save(WORK+'/site_daedalus.npy', out)
    i, j, sp = flat_spot(out, px, 120, np.ones_like(out, bool)); print('landing', la[i, j], lo[i, j], sp)
    put('moon', 'daedalus', la0, lo0, size, out, 'SLDEM2015 512 ppd (LRO LOLA + Kaguya TC, 59 m/px), destriped; craters < 250 m added statistically', scale=.1, landing=dict(lat=round(float(la[i, j]), 4), lon=round(float(lo[i, j]), 4), height=round(float(out[i, j]), 1)))

def check():
    """every inset: difference to the global grid along the border must be small, no NaN"""
    import glob
    for f in sorted(glob.glob(WORK+'/site_*_*.json')):
        s = json.load(open(f)); b = s['file'].split('/')[0]; h = np.load(f"{WORK}/site_{s['name']}.npy"); lo, la, x, y = site_grid(s['lat'], s['lon'], s['sizeMeters'], len(h), RR[b]); g = gheight(b, lo, la); e = np.r_[(h-g)[0], (h-g)[-1], (h-g)[:, 0], (h-g)[:, -1]]; print(f"{b:9s} {s['name']:10s} border max {np.abs(e).max():6.1f} m  mean diff {np.mean(h-g):7.1f}  std {np.std(h-g):6.1f} range {h.min():.0f}..{h.max():.0f} landing {s.get('landing')}")

def raditladi():
    b0 = json.load(open(WORK+'/manifest.d/mercury.json'))['sites'][0]; h = np.load(WORK+'/site_raditladi.npy'); R = RR['mercury']; lo, la, x, y = site_grid(b0['lat'], b0['lon'], b0['sizeMeters'], len(h), R); px = b0['sizeMeters']/len(h); i, j, sp = flat_spot(h, px, 150, np.ones_like(h, bool)); print('landing', la[i, j], lo[i, j], sp)
    put('mercury', 'raditladi', b0['lat'], b0['lon'], b0['sizeMeters'], h, b0['source'], scale=.1, landing=dict(lat=round(float(la[i, j]), 4), lon=round(float(lo[i, j]), 4), height=round(float(h[i, j]), 1)))

def damascus():
    R, la0, lo0, size, res = 252100., -80.6, 74.1, 20480., 1024; lo, la, x, y = site_grid(la0, lo0, size, res, R); px = size/res
    a, m = src_window(SRC+'/Enceladus_Cassini_mosaic_global_100m_schenk2024.tif', 0, la0, lo0, (2000, 180)); I = mapc(a, *m(lo, la)); np.save(WORK+'/damascus_img.npy', I)
    M = np.tanh((I/cv2.GaussianBlur(I, (0, 0), 110)-1)/.35)*.35; h, _ = pclin_flat(M.astype(F), np.full(res, px), px, T=256, wrapx=False, fixed_az=350., eps=.25, hp=.007); h = h/h.std()*48; h = 150*np.tanh(h/150)
    n1, n2 = fbm(res, 2., 3, 60, 21), fbm(res, 1.7, 40, 300, 22)
    # main tiger stripe: ~2 km wide, ~500 m deep V with 100 m flank ridges (Spitale & Porco 2007; Schenk DEM elsewhere on the stripe)
    d, t = poly_dist([(-60, 588), (0, 580), (100, 572), (200, 548), (300, 520), (400, 492), (520, 470), (680, 424), (800, 408), (900, 352), (1024, 262), (1090, 210)], res); w = d*px+130*n1+30*n2; q = np.abs(w)
    tr = -430*np.clip(1-q/950, 0, 1)**1.15+105*np.exp(-((q-1250)/520)**2)*(1+.35*n1); crack = -75*np.exp(-(q/45)**2)
    d2, t2 = poly_dist([(215, 612), (330, 625), (480, 660), (600, 696), (800, 770), (1024, 828), (1090, 850)], res); q2 = np.abs(d2*px+60*n1); tr2 = (-130*np.clip(1-q2/420, 0, 1)+40*np.exp(-((q2-560)/260)**2))
    # blocky / ridged frost-covered ice between the fractures
    rough = (1-np.abs(fbm(res, 1.9, 24, 260, 23)))*7*(.35+.65*np.exp(-(q/2600)**2))+fbm(res, 1.6, 90, 500, 24)*1.8
    b = gheight('enceladus', lo, la); D = h*np.clip(q/900, .15, 1)+tr+crack+tr2+rough; out = (b+(D-cv2.GaussianBlur(D.astype(F), (0, 0), 200, borderType=cv2.BORDER_REFLECT))*edge_w(res)).astype(F); np.save(WORK+'/site_damascus.npy', out)
    i, j, sl = flat_spot(out, px, 180, (q > 1300) & (q < 3300)); print('landing', la[i, j], lo[i, j], sl, 'to axis', q[i, j])
    ax = [(200, 548), (520, 470), (800, 408)]; ax = [[round(float(la[v, u]), 4), round(float(lo[v, u]), 4)] for u, v in ax]
    put('enceladus', 'damascus', la0, lo0, size, out, 'photoclinometry on Cassini ISS mosaic (100 m/px, Schenk 2024) + tiger-stripe cross-section from literature', landing=dict(lat=round(float(la[i, j]), 4), lon=round(float(lo[i, j]), 4), height=round(float(out[i, j]), 1)), fissureAxis=ax)

def ligeia():
    from b_outer import SEA
    R, la0, lo0, size, res = 2575000., 76.5, 112.6, 30720., 1024; lo, la, x, y = site_grid(la0, lo0, size, res, R); px = size/res
    d = rasterio.open(SRC+'/Titan_SAR_HiSAR_MosaicThru_T104p_Jan2015_clon0_128ppd.tif'); a = d.read(1, window=Window(0, 0, d.width, 128*22)).astype(F); mx = ((lo.astype(np.float64)+180) % 360)*128-.5; my = (90-la.astype(np.float64))*128-.5; i0 = int(my.min())-40; j0 = int(mx.min())-120; s = mapc(cv2.GaussianBlur(a[i0:int(my.max())+40, j0:int(mx.max())+120], (0, 0), sigmaX=3.2, sigmaY=.8), mx-j0, my-i0); np.save(WORK+'/ligeia_img.npy', s)
    n1 = fbm(res, 2.1, 5, 160, 31); n2 = fbm(res, 1.9, 14, 300, 32); f = cv2.GaussianBlur(s, (0, 0), 9)+4.2*n1+2.2*n2; land = f > 62; lab, k = nd.label(land); sz = np.bincount(lab.ravel()); sz[0] = 0; land = np.isin(lab, np.where(sz > 900)[0]); wl, k = nd.label(~land); sz = np.bincount(wl.ravel()); sz[0] = 0; land = ~np.isin(wl, np.where(sz > 5000)[0]); print('land', land.mean())
    dist = (nd.distance_transform_edt(land)-nd.distance_transform_edt(~land))*px; D = cv2.GaussianBlur(dist.astype(F), (0, 0), 1.6)+14*fbm(res, 1.6, 60, 420, 33)
    # shore: gentle organic beach, then dissected water-ice hills with ria-like valleys towards the sea
    sl = cv2.GaussianBlur(s, (0, 0), 7); hard = np.clip((sl-70)/70, 0, 1); U = (.25+.9*np.clip(.5+.45*fbm(res, 2.2, 2, 14, 36), 0, 1.4)+.5*hard)*np.clip(D/1100, .10, 1); fx = land == 0; fx[0], fx[-1], fx[:, 0], fx[:, -1] = True, True, True, True
    z, A = landscape(U, fx, np.zeros((res, res)), px, seed=37); hill = z*(195/np.percentile(z[land], 99.7)); hill = hill+np.clip(hill/60, 0, 1)*1.6*fbm(res, 1.6, 60, 420, 38); beach = np.clip(D, 0, 180)*.02; print('river area max km2', A.max()/1e6)
    hill = cv2.GaussianBlur(hill, (0, 0), .8)
    h = np.where(D > 0, .15+beach+hill+.5*np.clip(D/60, 0, 1)*fbm(res, 1.5, 120, 500, 35), -np.minimum(.25+np.maximum(-D, 0)*.022, 38+4*n1)); b = gheight('titan', lo, la)-SEA; w = edge_w(res); m = np.where(D > 0, np.maximum(b, 1.5), np.minimum(b, -3)); h = (h*w+m*(1-w)+SEA).astype(F); np.save(WORK+'/site_ligeia.npy', h)
    ok = (D > 90) & (D < 420) & (h > SEA+2); i, j, sp = flat_spot(h, px, 80, ok); print('landing', la[i, j], lo[i, j], sp, h[i, j]-SEA, D[i, j])
    put('titan', 'ligeia', la0, lo0, size, h, 'shoreline from Cassini SAR mosaic (351 m/px) with fractal refinement; hills and sea floor modelled', scale=.02, seaLevel=SEA, landing=dict(lat=round(float(la[i, j]), 4), lon=round(float(lo[i, j]), 4), height=round(float(h[i, j]), 1)))

def southcap():
    R, la0, lo0, size, res = 1353400., -50.0, 1.5, 30720., 1024; lo, la, x, y = site_grid(la0, lo0, size, res, R); px = size/res; b = gheight('triton', lo, la); h4 = np.load(WORK+'/triton_h4.npy')
    rng = np.random.default_rng(41); X, Y = np.meshgrid(np.arange(res), np.arange(res)); wx, wy = 9*fbm(res, 2., 6, 60, 42), 9*fbm(res, 2., 6, 60, 43)
    from scipy.spatial import cKDTree
    def cells(n, seed): p = np.random.default_rng(seed).uniform(-60, res+60, (n, 2)); d, _ = cKDTree(p).query(np.c_[(X+wx).ravel(), (Y+wy).ravel()], k=2); return d[:, 0].reshape(res, res), d[:, 1].reshape(res, res)
    # sublimation scallops in nitrogen ice (two scales), polygonal convection troughs, few buried water-ice hills
    a1, a2 = cells(900, 44); e = np.clip((a2-a1)/14, 0, 1); poly = -9*(1-e)**2; b1, b2 = cells(5200, 45); sc = -(4.5*np.clip(1-(b1/9)**2, 0, 1)); fld = np.clip(.5+.9*fbm(res, 2.4, 2, 12, 46), 0, 1); hills = 85*np.clip(fbm(res, 2.6, 3, 40, 47)-1.35, 0, 2)**.8*(1+.25*fbm(res, 1.8, 20, 200, 48))
    D = poly*(1-.6*fld)+sc*fld+hills+16*fbm(res, 2.8, 2, 40, 49)+1.1*fbm(res, 1.7, 60, 400, 50); g = cv2.GaussianBlur(D.astype(F), (0, 0), 1.); out = (b+(g-g.mean())*edge_w(res)).astype(F); np.save(WORK+'/site_southcap.npy', out)
    i, j, sp = flat_spot(out, px, 150, hills < 1); print('landing', la[i, j], lo[i, j], sp); put('triton', 'southcap', la0, lo0, size, out, 'modelled nitrogen-ice plain (scallops, polygonal troughs, buried hills) on the global photoclinometry; Voyager 2 resolves only ~600 m here', scale=.02, landing=dict(lat=round(float(la[i, j]), 4), lon=round(float(lo[i, j]), 4), height=round(float(out[i, j]), 1)))

def verona():
    R, la0, lo0, size, res = 235800., -18.3, -12.2, 49152., 1024; lo, la, x, y = site_grid(la0, lo0, size, res, R); px = size/res; b = gheight('miranda', lo, la); ns = gheight('miranda', lo, la, 'miranda_noscarp'); nzg = np.load(WORK+'/miranda_nz.npy'); nz = mapc(nzg, (lo.astype(np.float64)+180)/360*2048-.5, (90-la.astype(np.float64))/180*1024-.5)
    k = R*D2R/1000; X, Y = (lo-lo0)*np.cos(la0*D2R)*k, (la-la0)*k; st = 28*D2R; u, q = X*np.sin(st)+Y*np.cos(st), X*np.cos(st)-Y*np.sin(st); q = q+nz*2.2+5*np.sin(u/33); along = np.exp(-(np.abs(u)/52)**4)
    pro = lambda q, w: 5600*.5*(1+np.tanh(q/w))-3400*(1-.5*(1+np.tanh(q/w)))
    # spurs, alcoves and down-slope flutes: warp the scarp position with noise stretched across strike
    r1, r2 = fbm(res, 2.3, 4, 40, 61), fbm(res, 1.9, 24, 240, 62)
    def an(lu, lq, seed, oc=3):       # noise stretched down-slope: lu, lq in km along strike / down the face
        o, amp = np.zeros((res, res), F), 1.
        for k_ in range(oc): G = np.random.default_rng(seed+k_).normal(size=(128, 128)).astype(F); o += amp*nd.map_coordinates(G, [(u+.45*r1+.10*r2)/lu*2**k_+61.3, q/lq*2**k_*.8+63.1], order=3, mode='grid-wrap'); amp *= .52
        return o/o.std()
    face = np.exp(-(q/3.6)**2); spur = an(5.5, 16., 63); chute = -np.abs(an(1.5, 9., 73))
    q2 = q+.75*spur*np.exp(-(q/6)**2)+.30*(chute+.8)*face+.35*r1*np.exp(-(q/8)**2); up2 = .5*(1+np.tanh(q2/2.35)); lip, foot = np.where(q2 > 0, np.exp(-np.maximum(q2, 0)/48), 1), np.where(q2 < 0, np.exp(np.minimum(q2, 0)/34), 1); fine = 5600*up2*lip-3400*(1-up2)*foot; talus = 420*np.exp(-((q2+4.4)/2.6)**2)*(1+.35*an(2.6, 7., 83, 3))
    D = ns+along*(fine+talus)+r1*(38+70*face)+r2*(5+14*face); w = edge_w(res, .10); out = craters((D*w+b*(1-w)).astype(F), px, dens=.55, dmin=4, dmax=60, seed=65, depth=.17, mask=np.clip(1-face*1.6, 0, 1)); w = edge_w(res, .05); out = (out*w+b*(1-w)).astype(F); np.save(WORK+'/site_verona.npy', out)
    i, j, sp = flat_spot(out, px, 300, (q2 < -5) & (q2 > -13)); print('landing', la[i, j], lo[i, j], sp, 'relief', out.max()-out.min(), 'max slope deg', np.degrees(np.arctan(np.percentile(np.hypot(*np.gradient(out, px)), 99.8))))
    put('miranda', 'verona', la0, lo0, size, out, 'modelled fault scarp at the published position of Verona Rupes on global photoclinometry; the real scarp is only known from ~300 m/px limb images', scale=.2, landing=dict(lat=round(float(la[i, j]), 4), lon=round(float(lo[i, j]), 4), height=round(float(out[i, j]), 1)))

if __name__ == '__main__':
    for n in sys.argv[1:]: globals()[n]()
