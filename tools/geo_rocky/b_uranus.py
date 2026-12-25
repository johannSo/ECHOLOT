"""Miranda, Ariel, Umbriel, Titania, Oberon: USGS I-1920 controlled photomosaics (polar stereographic scans) + Voyager 2 orthographic mosaic for Miranda.
The northern hemispheres were in polar night in 1986 and have never been seen: they are synthesised from the mapped terrain."""
from b_icy import *
from scipy.optimize import minimize
CIRC = json.load(open(WORK+'/circles.json'))

def sheet(key, W=4096, H=2048):
    """scan -> equirect luminance, NaN outside the photomosaic"""
    f, cx, cy, r = CIRC[key][:4]; g = cv2.imread(f'{NOM}/{f}-000.jpg', 0); c = int(r + 40); x0, y0 = int(cx) - c, int(cy) - c; g = g[y0:y0+2*c, max(0, x0):x0+2*c]; cx, cy = cx - max(0, x0), cy - y0
    h, w = g.shape; Y, X = np.mgrid[:h, :w]; rr = np.hypot(X-cx, Y-cy); th = np.arctan2(X-cx, -(Y-cy))*R2D
    # paper = bright, connected to the border
    paper = cv2.blur((g > 225).astype(F), (9, 9)) > .55; lab, n = nd.label(paper); edge = set(np.unique(np.r_[lab[0], lab[-1], lab[:, 0], lab[:, -1]])) - {0}
    out = np.isin(lab, list(edge)) | (rr > r - 6); valid = cv2.erode((~out).astype(np.uint8), np.ones((3, 3), np.uint8)); lab, n = nd.label(valid); sz = np.bincount(lab.ravel()); sz[0] = 0; valid = cv2.erode((lab == sz.argmax()).astype(np.uint8), np.ones((13, 13), np.uint8)) > 0; valid = nd.binary_fill_holes(valid)
    # remove graticule (meridians every 30 deg, parallels every 30 deg) by inpainting thin dark lines
    lw_ = 3+r/330; line = np.zeros_like(valid); d = np.abs((th + 15) % 30 - 15)*D2R*rr
    for lt in (-30, -60): line |= np.abs(rr - r*np.tan((90+lt)/2*D2R)) < lw_
    line |= (d < lw_) & (rr < r); blk = cv2.morphologyEx(g, cv2.MORPH_BLACKHAT, np.ones((9, 9), np.uint8)); wht = cv2.morphologyEx(g, cv2.MORPH_TOPHAT, np.ones((9, 9), np.uint8))
    g = cv2.inpaint(g, line.astype(np.uint8), 5, cv2.INPAINT_TELEA)
    lon, lat = grid(W, H); LO, LA = np.meshgrid(lon, lat); q = r*np.tan((90+np.minimum(LA, 20))/2*D2R); mx, my = (cx+q*np.sin(LO*D2R)).astype(F), (cy-q*np.cos(LO*D2R)).astype(F)
    L = cv2.remap(g.astype(F), mx, my, cv2.INTER_CUBIC); V = cv2.remap(valid.astype(F), mx, my, cv2.INTER_LINEAR); L[(V < .6) | (LA > 5)] = np.nan; return L

def miranda_ortho(ref):
    """register the public Voyager 2 mosaic PIA01490 (orthographic) against the USGS map and reproject it"""
    g = cv2.imread(IMG+'/PIA01490.jpg', 0).astype(F); hh, ww = g.shape; m = cv2.GaussianBlur(g, (0, 0), 3) > 14; ys, xs = np.where(m); c0 = [(xs.min()+xs.max())/2, (ys.min()+ys.max())/2, (ys.max()-ys.min())/2]; print('disc', c0, g.shape)
    lon, lat = grid(1024, 512); LO, LA = np.meshgrid(lon, lat); sel = (LA < -28) & (LA > -88); r = cv2.resize(np.nan_to_num(ref, nan=0), (1024, 512), interpolation=cv2.INTER_AREA); rv = cv2.resize(np.isfinite(ref).astype(F), (1024, 512), interpolation=cv2.INTER_AREA) > .99; sel &= rv
    def proj(p, LO, LA):
        cx, cy, R, la0, lo0, rot = p; a, b = la0*D2R, (LO-lo0)*D2R; f = LA*D2R; x = np.cos(f)*np.sin(b); y = np.cos(a)*np.sin(f)-np.sin(a)*np.cos(f)*np.cos(b); z = np.sin(a)*np.sin(f)+np.cos(a)*np.cos(f)*np.cos(b); c, s = np.cos(rot*D2R), np.sin(rot*D2R); return cx+R*(c*x-s*y), cy-R*(s*x+c*y), z
    hp = lambda q, s: q-cv2.GaussianBlur(q, (0, 0), s)
    def score(p, G, Rr): x, y, z = proj(p, LO[sel], LA[sel]); v = nd.map_coordinates(G, [y, x], order=1, mode='nearest'); w = (z > .15)*np.cos(LA[sel]*D2R); a, b = v, Rr[sel]; a = a-(a*w).sum()/w.sum(); b = b-(b*w).sum()/w.sum(); return -(a*b*w).sum()/np.sqrt((a*a*w).sum()*(b*b*w).sum())
    best = (1, None)
    for s in (14, 6, 2.5):
        G = hp(cv2.GaussianBlur(g, (0, 0), s), s*5); k = s*.35; Rr = hp(cv2.GaussianBlur(r, (0, 0), max(k, .6)), k*5+3)
        if best[1] is None:
            for rot in range(-180, 180, 6):
                p = c0+[-88., 0., float(rot)]; v = score(p, G, Rr)
                if v < best[0]: best = (v, p)
        else: best = (score(best[1], G, Rr), best[1])
        S = np.array([best[1]]*7, float)+np.vstack([np.zeros(6), np.diag([8, 8, 8, 4, 0, 4])*max(s/14, .3)]); S[5, 3] += 1.; S[5, 4] += 40
        q = minimize(score, best[1], args=(G, Rr), method='Nelder-Mead', options=dict(initial_simplex=S, maxiter=900, xatol=.02, fatol=1e-5)); best = (q.fun, list(q.x)); print('reg', s, round(q.fun, 3), np.round(q.x, 2))
    lon, lat = grid(4096, 2048); LO, LA = np.meshgrid(lon, lat); x, y, z = proj(best[1], LO, LA); L = cv2.remap(g, x.astype(F), y.astype(F), cv2.INTER_CUBIC); L[z < .2] = np.nan; return L, z, best

def soften(L, v, deg=2.2, lim=.55, k=.62):
    """shadows / sunlit faces -> albedo estimate: compress contrast below deg degrees, keep regional brightness"""
    l = np.log(np.maximum(np.where(v, L, np.nan), 1)); b = sph_blur(l, deg); d = np.where(v, l-b, 0); H, W = L.shape; n = up(sph_noise(W//2, H//2, 2.5, 5, 4, .7), W, H); sh = np.clip((-d-.35)/.5, 0, 1)
    d = lim*np.tanh(k*d/lim); d = d*(1-.45*sh)+.07*sh*n; return np.where(v, np.exp(b+d), np.nan).astype(F)

def match(a, b, deg=10):
    """bring a to the local mean / contrast of b"""
    ma, mb = sph_blur(a, deg), sph_blur(b, deg); sa, sb = np.sqrt(np.maximum(sph_blur((a-ma)**2, deg), 1)), np.sqrt(np.maximum(sph_blur((b-mb)**2, deg), 1)); return (a-ma)/sa*sb+mb

def north(L, h, v, seed, half=16, n=1500): return fill_voids(L, h, v, half, n, seed, 3.)

# IAU gazetteer (lon E, lat, diameter km) + brightness of the ejecta blanket / floor (log albedo) as seen by Voyager 2
NAMED = dict(
    umbriel=[(-86.4, -7.9, 131, .05, .95, 'ring'), (-48.4, -4.7, 98, .05, .1, 'peak'), (-28.3, -1.8, 72, .05, .1, 'peak'), (13.9, -22.9, 164, .04, -.05, ''), (1.8, -30, 208, .03, -.05, ''), (-14.3, -10.8, 86, .04, 0, ''), (27.8, -12.7, 88, .04, 0, '')],
    titania=[(-72.9, -15.8, 326, .06, .04, 'peak'), (45.2, -12.4, 135, .34, .10, ''), (-28.1, -51.2, 75, .22, .05, ''), (-68.6, -42.4, 100, .16, .03, ''), (-57.8, -11.9, 101, .14, .03, ''), (3.9, -20.1, 50, .30, .1, ''), (-26.4, -44.8, 74, .14, 0, '')],
    oberon=[(44.4, -46.1, 206, .42, -.38, 'peak'), (42.9, -66, 114, .40, -.34, ''), (19, -22.1, 124, .36, -.28, ''), (112.5, -58.4, 203, .26, -.18, 'peak'), (89.4, -28.7, 159, .26, -.08, ''), (31.5, -5.4, 126, .24, -.05, ''), (-14.8, -11.4, 120, .24, 0, ''), (61.1, -26.6, 76, .28, 0, '')])

def named_craters(bid, R, L, h):
    H_, W_ = L.shape; lon, lat = grid(W_, H_); LO, LA = np.meshgrid(lon*D2R, lat*D2R); n = sph_noise(W_, H_, 24, 91, 4, .55); g = R*D2R/1000
    for i, (o, a, D, ej, fl, kind) in enumerate(NAMED.get(bid, ())):
        o, a = o*D2R, a*D2R; c = np.sin(a)*np.sin(LA)+np.cos(a)*np.cos(LA)*np.cos(LO-o); d = np.arccos(np.clip(c, -1, 1))*R/1000/(D/2); az = np.arctan2(np.cos(LA)*np.sin(LO-o), np.cos(a)*np.sin(LA)-np.sin(a)*np.cos(LA)*np.cos(LO-o)); d = d*(1+.05*n); m = d < 5
        dep = min(.09*D, 5.5)*1000; z = np.where(d < 1, -dep*(1-np.clip((d-.55)/.45, 0, 1)**2)+dep*.22*np.clip((d-.55)/.45, 0, 1)**2, dep*.22*np.exp(-(d-1)/.28))
        if kind == 'peak': z = z+dep*.75*np.exp(-(d/.16)**2)
        keep = np.clip((1.05-d)/.25, 0, 1)*.7; h = np.where(m, h*(1-keep)+z, h)
        rg = np.random.default_rng(500+i); ph = rg.uniform(0, 6.28, 4); ry = sum(np.cos(k*az+q) for k, q in zip((5, 8, 13, 19), ph))/4; ray = np.exp(-np.maximum(d-1, 0)/.55)*(.75+.5*ry+.35*n)+.5*np.clip(ry*1.6+.3*n-.25, 0, 1)*np.exp(-np.maximum(d-1, 0)/1.5)
        e = ej*np.clip(ray, 0, 1.3)*np.clip((d-.72)/.25, 0, 1)
        f = fl*np.exp(-((d-.42)/.17)**2)*(1+.35*n) if kind == 'ring' else fl*np.clip((.75+.10*n-d)/.12, 0, 1)*(1+.4*n)
        L = np.where(m, L*np.exp(e+f), L)
    return L.astype(F), h.astype(F)

def generic(bid, key, R, alb, col, seed, rms, lim=.6, k=.75, W=2048, scale=1., lw=550., contrast=.7, sun=(-20, -81)):
    L = sheet(key, W, W//2); v = np.isfinite(L); m = np.maximum(sph_blur(L, 12), 20); L = L*(np.nanmean(L)/m)**.85   # scan vignetting + limb darkening
    h, s = pclin_globe(np.where(v, L, np.nan), R, T=96, bg=5, sun=sun); h = relief(np.where(v, h, 0), rms, power=.12); L = soften(L/(1+.5*s), v, deg=6, lim=lim, k=k); L, h = north(L, h, v, seed)
    h = crater_sphere(h, R, 900, 9, 160, seed, depth=.10, alb=L, mask=~v & (sph_blur((~v).astype(F), 1.) > .95), ray=.10); h = crater_sphere(h, R, 1600, 5, 22, seed+1, depth=.10, alb=L, ray=.12)     # below the resolution of the Voyager mosaics
    L, h = named_craters(bid, R, L, h); h += longwave(W, W//2, seed+20, lw, 60)
    t = np.log(np.maximum(L, 1)/np.median(L)); print(bid, np.percentile(t, [1, 50, 99])); a = alb*np.exp(contrast*np.clip(t, -1.2, 1.2)); rgb = a[..., None]*np.array(col, F); rgb = .95*np.tanh(rgb/.95)
    finish(bid, R, rgb, h, 1024, scale, 'photoclinometry on USGS I-1920 photomosaic; unseen north synthetic', 'Only the southern hemisphere was imaged (Voyager 2, 1986). North: patch synthesis + statistical craters.'+(' Named craters (rim, bright ejecta, dark or bright floor) are modelled at the IAU gazetteer positions and diameters.' if bid in NAMED else ''), hs=1.)

def ariel(): generic('ariel', 'a_photo', 578900., .44, (1.03, 1., .95), 31, 420, contrast=1.15)
def umbriel(): generic('umbriel', 'u_photo', 584700., .21, (1.01, 1., .97), 32, 400, scale=.55, contrast=1.5)
def titania(): generic('titania', 't_photo', 788900., .29, (1.06, 1., .93), 33, 480, .42, .55, scale=.8, contrast=1.0)
def oberon(): generic('oberon', 'o_photo', 761400., .25, (1.07, 1., .92), 34, 480, .36, .33, scale=.8, contrast=1.0)

def miranda():
    R = 235800.; A = sheet('m_photo'); O, z, b = miranda_ortho(A); lon, lat = grid(4096, 2048); LO, LA = np.meshgrid(lon, lat)
    m = np.isfinite(O); O2 = match(O, np.where(np.isfinite(A), A, np.nanmean(A)), 9); w = np.where(m, np.clip((z-.24)/.14, 0, 1), 0)*(np.where(m, sph_blur(m.astype(F), 1.5), 0) > .93); w = np.clip(sph_blur(w.astype(F), 1.), 0, 1)*w
    L = np.where(np.isfinite(A), A, 0)*(1-w)+np.nan_to_num(O2)*w; v = (w > .99) | np.isfinite(A); v &= (sph_blur(np.where(v, L, 0), 1.2) > 34) | (sph_blur(v.astype(F), 5) > .97); v = nd.binary_opening(v, iterations=4); L[~v] = np.nan; L = np.maximum(L, 8); save_png('miranda_dbg.png', np.vstack([np.nan_to_num(A), np.nan_to_num(O2), np.nan_to_num(L)])[::2, ::2])
    h, s = pclin_globe(L, R, bg=6, sun=(-20, -84)); h = relief(np.where(v, h, 0), 225, power=.25); mm = np.maximum(sph_blur(L, 14), 20); L = L*(np.nanmean(L)/mm)**.5; L = soften(L/(1+.6*s), v)
    L, h = north(L, h, v, 7, half=15); h = crater_sphere(h, R, 700, 4, 45, 9, depth=.12, alb=L, mask=~v, ray=.05)
    # Verona Rupes: a fault scarp ~116 km long at 18.3S 347.8E, relief ~8-10 km at its highest (Thomas 1988: ~10 km; popular 20 km figure is an upper bound)
    a0, o0 = -18.3, -12.2; k = R*D2R/1000; X, Y = (LO-o0)*np.cos(a0*D2R)*k, (LA-a0)*k; st = 28*D2R; u, q = X*np.sin(st)+Y*np.cos(st), X*np.cos(st)-Y*np.sin(st); nz2 = sph_noise(2048, 1024, 9, 77, 5, .55); np.save(WORK+'/miranda_nz.npy', nz2); nz = up(nz2, 4096, 2048); q = q+nz*2.2+5*np.sin(u/33)
    along = np.exp(-(np.abs(u)/52)**4); near = np.exp(-(np.maximum(np.abs(q), 0)/55)**2); step = .5*(1+np.tanh(q/2.4)); lip = np.where(q > 0, np.exp(-np.maximum(q, 0)/48), 0); foot = np.where(q < 0, np.exp(np.minimum(q, 0)/34), 0); mask = np.hypot(X, Y) < 190
    h += longwave(4096, 2048, 41, 700, 70); ns = cv2.resize(h, (2048, 1024), interpolation=cv2.INTER_AREA); np.save(WORK+'/miranda_noscarp.npy', ns); del ns
    h = h+np.where(mask, along*(5600*step*lip-3400*(1-step)*foot), 0).astype(F); np.save(WORK+'/miranda_h4.npy', h)
    t = np.log(np.maximum(L, 4)/np.median(L)); print('miranda', np.percentile(t, [1, 50, 99])); a = .32*np.exp(1.1*np.clip(t, -1.1, .85)); rgb = a[..., None]*np.array([1.02, 1., .97], F)
    finish('miranda', R, rgb, h, 2048, 1., 'photoclinometry (Voyager 2, subsolar point 84S) + modelled Verona Rupes scarp (9 km); unseen north synthetic', 'Voyager 2 saw only the south. North of the terminator: patch synthesis, albedo and relief consistent.', sites=load_sites('miranda'), hs=.5)

if __name__ == '__main__':
    for n in sys.argv[1:]: globals()[n]()
