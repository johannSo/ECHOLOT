"""Smaller bodies, 2048x1024 colour, 1024x512 heights."""
from b_outer import *
W, H = 2048, 1024

def saturnian(bid, R, usgs, pia, alb, tint, rms, seed, k=.28, left=0, contrast=1., basins=(), lw=500., tail=None, clat=.7):
    L = read_eq(f'{SRC}/{usgs}', W, H, left=left) if usgs else read_img_eq(f'{IMG}/PIA17214.jpg', W, H, -180, True); v = flat_void(L, 3); L = np.where(v, L, np.nan)
    h, s = pclin_globe(L, R, bg=5, T=96, sgn_smooth=4); h = relief(np.where(v, h, 0), rms, power=.4)
    # regional albedo comes from the calibrated colour map, detail from the clear-filter mosaic
    P = srgb2lin(read_img_eq(f'{IMG}/{pia}.jpg', W, H, 0)/255.).astype(F); Y = sph_blur(P.mean(-1), .5); D = modulation(L, 1.6, .8); A = Y*(1+.9*D)/(1+clat*s); A, h = fill_voids(A, h, v, 9, 1500, seed)
    t = np.log(np.maximum(A, 1e-3)/np.median(A)); print(bid, np.percentile(t, [1, 50, 99])); a = alb*np.exp(contrast*np.clip(t, -3, .8)); a = .97*np.tanh(a/.97)
    h = h+longwave(W, H, seed, lw, 60)
    for b in basins: h = basin(h, R, *b)
    if tail: h = tail(h)
    c = np.log(damped_chroma(f'{IMG}/{pia}.jpg', W, H, k, deg=1.)); w = np.clip((c[..., 0]-c[..., 2])*.5, -.04, .22); rgb = a[..., None]*np.exp(np.stack([w*.8, np.zeros_like(w), -w*1.2], -1))*np.array(tint, F)     # IR/G/UV composite: only the red-blue slope is kept
    finish(bid, R, np.minimum(rgb, .98), h, 1024, 1., 'photoclinometry on Cassini/Voyager mosaic; large basins modelled from published diameters/depths', 'Cassini ISS mosaics; the SPC shape models are behind a browser check and were not used.', hs=.5)

def mimas(): saturnian('mimas', 198200., None, 'PIA18437', .80, (1.01, 1., .97), 420, 51, basins=[(-1.4, -111.8, 139, 8500, .55, .16)], contrast=.7, lw=900)
def tethys():
    def ith(h):      # Ithaca Chasma: great-circle trough, ~270 deg long, ~90 km wide, 3 km deep
        lon, lat = grid(W, H); LO, LA = np.meshgrid(lon*D2R, lat*D2R); P = np.stack([np.cos(LA)*np.cos(LO), np.cos(LA)*np.sin(LO), np.sin(LA)]); la, lo = 32.8*D2R, -128.9*D2R; p = np.array([np.cos(la)*np.cos(lo), np.cos(la)*np.sin(lo), np.sin(la)]); a = np.arcsin(np.einsum('i,ijk->jk', p, P))*531.; q = a/42; return h+(-2200*np.exp(-q**4)+450*np.exp(-((np.abs(q)-1.25)/.35)**2)).astype(F)*np.clip(1.2-np.cos(LO-(-2.25))*1.4*(np.abs(LA) < 1.2), 0, 1).astype(F)
    saturnian('tethys', 531100., 'Tethys_Cassini_mosaic_global_293m.tif', 'PIA18439', .82, (1.0, 1., .98), 420, 52, left=-180, basins=[(32.8, -128.9, 445, 7500, .3, .12)], tail=ith, contrast=.75, lw=700)
def dione(): saturnian('dione', 561400., 'Dione_Cassini_Voyager_mosaic_global_154m.tif', 'PIA18434', .70, (1.02, 1., .95), 380, 53, left=-180, basins=[(-57, -145, 350, 2800, .2, .12)], contrast=.9, lw=500)
def rhea(): saturnian('rhea', 763500., 'Rhea_Cassini_Voyager_mosaic_global_417m.tif', 'PIA18438', .74, (1.02, 1., .94), 420, 54, basins=[(34.2, -151.7, 360, 4800, .3, .14), (17.4, 176, 480, 3000, .1, .1)], contrast=.8, lw=600)
def iapetus():
    def ridge(h):
        lon, lat = grid(W, H); LO, LA = np.meshgrid(lon, lat); n = up(sph_noise(1024, 512, 5, 91, 5, .6), W, H); x = ((LO+50) % 360); e = np.clip(np.minimum(x-160, 360-x+40)/25, 0, 1)*0+np.clip((np.cos((LO+135)*D2R)+.35)*1.5, 0, 1); y = (LA+.4*np.sin(LO*D2R*3))*D2R*734; return h+(12500*e*np.clip(1+.35*n, .25, 1.4)*np.clip(1-np.abs(y)/13, 0, 1)**1.1).astype(F)
    saturnian('iapetus', 734500., 'Iapetus_Cassini_Voyager_mosaic_global_783m.tif', 'PIA18436', .50, (1.10, 1., .86), 800, 55, k=.5, left=-180, basins=[(16.9, 28.4*-1, 580, 5000, .1, .16), (-40.5, 95.3, 504, 6000, .15, .16)], tail=ridge, contrast=1., lw=1500)

def nh(bid, R, base, alb, tint, contrast, left, chroma=None, scale=1., hs=.5, extra=None):
    """Pluto / Charon: New Horizons mosaic + stereo DEM; far south never seen"""
    L = read_eq(f'{SRC}/{base}_Global_Mosaic_300m_Jul2017_8bit.tif', W, H, left=left); h = read_eq(f'{SRC}/{base}_Global_DEM_300m_Jul2017_16bit.tif', W, H, left=left); v = flat_void(L, 3); L = np.where(v, L, np.nan); hv = np.isfinite(h)
    _, sd = deshade(L, np.where(hv, h, np.nanmedian(h)), R, deg=4); L = np.where(v, L/(1+.8*sd), np.nan); print(bid, 'image', v.mean(), 'dem', hv.mean())
    h1 = np.where(hv, h, 0); hb = sph_blur(h, 6); both = v & hv; l = np.log(np.maximum(np.nan_to_num(L, nan=1), 1)); nv = sph_blur(v.astype(F), 5)
    hx = np.where(hv, h, hb).astype(F); a, b = synth_fill([np.where(v, l, 0).astype(F), hx], v & hv, half_deg=9, n=3000, seed=61, feather=2., hp=3., lowmask=v); far = 1-np.clip(nv*1.7-.35, 0, 1)
    a = a+far*.14*up(sph_noise(512, 256, 28, 62, 4, .6), W, H); b = b+longwave(W, H, 63, 600)*(1-np.clip(sph_blur(hv.astype(F), 5)*1.7-.35, 0, 1))
    t = a-np.median(a); print(np.percentile(t, [1, 50, 99])); A = alb*np.exp(contrast*np.clip(t, -2.5, .9)); A = .95*np.tanh(A/.95); rgb = A[..., None]*np.array(tint, F)
    if extra: rgb = extra(rgb, A, t, v)
    finish(bid, R, np.minimum(rgb, .97), b.astype(F), 1024, scale, 'New Horizons stereo DEM (USGS/Schenk 2018); gaps synthesised', 'South of about 38S was in polar night during the 2015 flyby: synthetic.', hs=hs)

def pluto():
    def col(rgb, A, t, v):       # natural colour (MVIC): tan-cream plains, red-brown equatorial maculae
        d = np.clip(-t/1.3, 0, 1)[..., None]; w = np.array([1.17, 1., .80], F)*(1-d)+np.array([1.45, 1., .66], F)*d; return A[..., None]*w
    nh('pluto', 1188300., 'Pluto_NewHorizons', .56, (1, 1, 1), 1.0, 0, extra=col)
def charon():
    def col(rgb, A, t, v):       # Mordor Macula: reddish north polar stain
        lon, lat = grid(W, H); m = 1/(1+np.exp((68-lat[:, None]-4*up(sph_noise(512, 256, 12, 64, 3, .6), W, H))/4))[:, :]; m = m[..., None]; return A[..., None]*(np.array([1.03, 1., .95], F)*(1-m)+np.array([1.24, .96, .74], F)*m)*(1-.18*m)
    nh('charon', 606000., 'Charon_NewHorizons', .36, (1, 1, 1), .9, -180, extra=col, scale=.8)

def ceres():
    R = 470000.; L = read_eq(SRC+'/Ceres_Dawn_FC_DLR_global_20ppd_Oct2015.tif', W, H, left=0); h = read_eq(SRC+'/Ceres_Dawn_FC_HAMO_DTM_DLR_Global_60ppd_Oct2016.tif', W, H, left=0); print('ceres nan', np.isnan(L).mean(), np.isnan(h).mean(), np.nanpercentile(h, [0, 50, 100])); h = np.where(np.isfinite(h), h, sph_blur(h, 2)); L = np.where(np.isfinite(L), L, sph_blur(L, 3)); L1, s = deshade(L, h, R, deg=3)
    t = np.log(np.maximum(L1, 2)/np.median(L1)); print(np.percentile(t, [1, 50, 99])); a = .092*np.exp(np.clip(t, -1, 2)*.9); lon, lat = grid(W, H); LO, LA = np.meshgrid(lon, lat)
    f = .30*np.exp(-(np.hypot((LO+120.7)*np.cos(19.8*D2R), LA-19.7)/.22)**2)+.10*np.exp(-(np.hypot((LO+117.4)*np.cos(20*D2R)/1.8, LA-20.2)/.45)**2); a = np.maximum(a, .092+f)   # Cerealia / Vinalia Faculae
    finish('ceres', R, (a[..., None]*np.array([1.03, 1., .95], F)).astype(F), h, 1024, .30, 'Dawn FC HAMO stereo DTM (DLR), relative to a 470 km sphere (contains the oblate shape: equator +12 km, poles -24 km)', 'Dawn clear-filter mosaic, deshaded with the DTM.', hs=1.)

def phobos():
    R = 11100.; L = read_eq(SRC+'/Phobos_Viking_Mosaic_40ppd_DLRcontrol.tif', W, H); L = np.where(np.isfinite(L), L, sph_blur(L, 1.)); h = read_eq(SRC+'/Phobos_ME_HRSC_DEM_Global_2ppd.tif', W, H); h = sph_blur(h, .4); L1, s = deshade(L, h, R, deg=6); d, s2 = pclin_globe(L1, R, bg=4, T=96, sgn_smooth=5); d = relief(d, 22, power=.3); h = h+d-sph_blur(d, 3)
    t = np.log(np.maximum(L1/(1+.7*s2), 5)/np.median(L1)); a = .071*np.exp(np.clip(t, -.8, .8)*.45); lon, lat = grid(W, H); LO, LA = np.meshgrid(lon, lat); blue = np.exp(-(np.hypot((LO+38), LA-3)/26)**2)[..., None]
    rgb = a[..., None]*(np.array([1.14, 1., .84], F)*(1-blue)+np.array([1.04, 1., .93], F)*blue); finish('phobos', R, rgb.astype(F), h, 1024, .20, 'Mars Express HRSC DEM (DLR) + photoclinometry; includes the full non-spherical shape', 'Heights are relative to an 11.1 km sphere and contain the ellipsoidal shape (+-2.9 km).', hs=.1)

def deimos():
    R = 6200.; lon, lat = grid(W, H); LO, LA = np.meshgrid(lon*D2R, lat*D2R); x, y, z = np.cos(LA)*np.cos(LO), np.cos(LA)*np.sin(LO), np.sin(LA); r = 1/np.sqrt((x/7800)**2+(y/6000)**2+(z/5100)**2)
    sad = np.exp(-(np.arccos(np.clip(-z*.94+x*.0-y*.34, -1, 1))/.62)**2); r = r-900*sad; n = up(sph_noise(1024, 512, 50, 71, 5, .5), W, H); h = (r-R+130*n).astype(F); alb = np.ones((H, W), F)
    h = crater_sphere(h, R, 420, .12, 1.9, 72, depth=.10, alb=alb, ray=.05); h = h*.5+sph_blur(h, 1.2)*.5; g = h-sph_blur(h, 9); st = up(sph_noise(1024, 512, 14, 73, 5, .55), W, H)
    b = np.clip(.5+g/110+.35*st, 0, 1); a = .066*(1+.22*(b-.5))*alb; rgb = a[..., None]*(np.array([1.18, 1., .82], F)*(1-b[..., None])+np.array([1.08, 1., .90], F)*b[..., None]); finish('deimos', R, rgb.astype(F), h, 1024, .20, 'synthetic: triaxial ellipsoid 15.6x12x10.2 km with south polar saddle, regolith-smoothed craters', 'No openly downloadable Deimos map/DEM was found; look matched to HiRISE PIA11826.', hs=.1)

if __name__ == '__main__':
    for n in sys.argv[1:]: globals()[n](); print('done', n, flush=True)
