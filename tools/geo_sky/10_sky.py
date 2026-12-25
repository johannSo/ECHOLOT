"""Star catalogue (Hipparcos, HEASARC) + Milky Way (NASA SVS 4851) -> engine ecliptic frame.
Engine axes: three.X = ecl.x, three.Y = ecl.z (north), three.Z = -ecl.y  (J2000 ecliptic)
Map convention identical to planets: dir=(cos b cos l, sin b, -cos b sin l), u=l/360+0.5, v(top)=0.5-b/180
usage: 10_sky.py <scratch> <project>"""
import sys, json, re, numpy as np, cv2, OpenEXR
S, P = sys.argv[1], sys.argv[2]
OUT = P + '/public/assets/sky/'
import os; os.makedirs(OUT, exist_ok=True)
eps = np.radians(23.4392911)
EQ2ENG = np.array([[1,0,0],[0,-np.sin(eps),np.cos(eps)],[0,-np.cos(eps),-np.sin(eps)]])  # eq(J2000)->engine
# galactic -> equatorial J2000 (Hipparcos vol.1 eq. 1.5.11)
AG = np.array([[-0.0548755604,-0.8734370902,-0.4838350155],[0.4941094279,-0.4448296300,0.7469822445],[-0.8676661490,-0.1980763734,0.4559837762]])
GAL2ENG = EQ2ENG @ AG.T
def sph(ra, de):
    return np.stack([np.cos(de)*np.cos(ra), np.cos(de)*np.sin(ra), np.sin(de)], -1)

# ---------------- catalogue
cols, rows = None, []
data = False
for l in open(S+'/dl/heasarc_hipparcos.tdat', encoding='latin1'):
    if l.startswith('line[1]'): cols = l.split('=')[1].split()
    elif l.startswith('<DATA>'): data = True
    elif l.startswith('<END>'): break
    elif data: rows.append(l.rstrip('\n').split('|'))
ix = {c:i for i,c in enumerate(cols)}
def g(r,c,d=np.nan):
    v = r[ix[c]].strip(); return float(v) if v else d
rec = []
for r in rows:
    m = g(r,'vmag')
    if not m < 7.6: continue
    ra, de = np.radians(g(r,'ra')), np.radians(g(r,'dec'))  # ICRS, epoch J1991.25
    dt = 2080.17-1991.25
    ra += np.radians(g(r,'pm_ra',0)*dt/3.6e6)/np.cos(de); de += np.radians(g(r,'pm_dec',0)*dt/3.6e6)
    rec.append((ra, de, m, g(r,'bv_color',0.6), int(r[ix['hip_number']]), g(r,'parallax',0)))
rec.sort(key=lambda r: r[2])
R = np.array(rec)
d = sph(R[:,0], R[:,1]) @ EQ2ENG.T
bv = np.clip(R[:,3], -0.35, 3.0)
T = 4600*(1/(0.92*bv+1.7)+1/(0.92*bv+0.62))
def planck_rgb(T):
    lam = np.arange(380,781,5)*1e-9
    # CIE 1931 multi-lobe fit (Wyman et al. 2013)
    n = lam*1e9
    G = lambda a,m,s1,s2: a*np.exp(-0.5*((n-m)*np.where(n<m,s1,s2))**2)
    X = G(1.056,599.8,.0264,.0323)+G(.362,442,.0624,.0374)+G(-.065,501.1,.0490,.0382)
    Y = G(.821,568.8,.0213,.0247)+G(.286,530.9,.0613,.0322)
    Z = G(1.217,437,.0845,.0278)+G(.681,459,.0385,.0725)
    B = 1/lam**5/(np.exp(0.014387768775/(lam*T))-1)
    xyz = np.array([(B*X).sum(),(B*Y).sum(),(B*Z).sum()]); xyz /= xyz[1]
    M = np.array([[3.2406,-1.5372,-.4986],[-.9689,1.8758,.0415],[.0557,-.2040,1.0570]])
    c = np.maximum(M@xyz, 0.0)
    return c/(c@[.2126,.7152,.0722])
rgb = np.array([planck_rgb(t) for t in T])
arr = np.concatenate([d, R[:,2:3], rgb], 1).astype('<f4')
arr.tofile(OUT+'stars.bin')
names = {}
for l in open(S+'/dl/csn.txt', encoding='utf8'):
    if l.startswith(('#','$')): continue
    m = re.match(r'^(.{18})(.{18})(.{14})', l)
    if not m: continue
    t = l[50:].split()
    dia = m.group(2).strip()
    # ... mag bnd HIP HD RA Dec date
    k = [i for i,x in enumerate(t) if re.match(r'^\d{4}-\d\d-\d\d$', x)]
    if not k: continue
    hip = t[k[0]-4]
    if hip.isdigit(): names.setdefault(int(hip), (dia or m.group(1).strip(), m.group(3).strip()))
bright = []
for i,r in enumerate(rec):
    if len(bright) >= 70: break
    if r[4] in names:
        bright.append(dict(index=i, name=names[r[4]][0], designation=names[r[4]][1], hip=r[4], mag=round(r[2],2), dir=[round(float(x),6) for x in d[i]], distLy=round(3261.56/r[5],1) if r[5]>0 else None))
# ---------------- milky way, reproject 8k celestial -> 4k engine ecliptic
W,H = 4096,2048
def load(fn):
    c = OpenEXR.File(S+'/dl/'+fn).channels(); return c['RGB'].pixels[...,:3].astype('f4')
def reproject(src, W, H, ss=2):
    sh, sw = src.shape[:2]
    src = np.concatenate([src[:, -8:], src, src[:, :8]], 1)
    out = np.zeros((H,W,3),'f4')
    y = (np.arange(H*ss)+.5)/(H*ss); x = (np.arange(W*ss)+.5)/(W*ss)
    lon = (x-.5)*2*np.pi
    for j0 in range(0,H*ss,64*ss):
        lat = (.5-y[j0:j0+64*ss])*np.pi
        la, lo = np.meshgrid(lat, lon, indexing='ij')
        D = np.stack([np.cos(la)*np.cos(lo), np.sin(la), -np.cos(la)*np.sin(lo)],-1) @ EQ2ENG   # engine->eq = transpose
        ra, de = np.arctan2(D[...,1],D[...,0]), np.arcsin(np.clip(D[...,2],-1,1))
        u = ((.5-ra/(2*np.pi))%1)*sw-.5+8; v = (.5-de/np.pi)*sh-.5
        t = cv2.remap(src, u.astype('f4'), v.astype('f4'), cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        out[j0//ss:j0//ss+64] = cv2.resize(t, (W, t.shape[0]//ss), interpolation=cv2.INTER_AREA)
    return out
mw = reproject(load('milkyway_2020_8k.exr'), W, H)
np.save(S+'/out/mw_eng.npy', mw.astype('f2'))
np.save(S+'/out/starmap_eng.npy', reproject(load('starmap_2020_4k.exr'), W, H, 1).astype('f2'))
SCALE = float(np.percentile(mw.max(-1), 99.97))
def enc(x): return np.where(x<=.0031308, 12.92*x, 1.055*np.maximum(x,1e-9)**(1/2.4)-.055)
rng = np.random.default_rng(1)
e = enc(np.clip(mw/SCALE,0,1))*255 + rng.triangular(-1,0,1,(H,W,1))*.9
cv2.imwrite(OUT+'milkyway.webp', np.clip(np.round(e),0,255).astype('u1')[...,::-1], [cv2.IMWRITE_WEBP_QUALITY, 86])
json.dump(dict(
  stars=dict(file='stars.bin', count=len(arr), stride=28, layout='Float32LE [x,y,z, magV, r,g,b] sorted by magnitude (brightest first)',
     frame='J2000 ecliptic in engine axes: three.X=ecl.x (vernal equinox), three.Y=ecl.z (ecliptic north), three.Z=-ecl.y',
     epoch=2080.17, colour='linear sRGB, blackbody of T(B-V) (Ballesteros), normalised to luminance Y=1; brightness = 10^(-0.4*mag)', magLimit=7.6,
     source='Hipparcos catalogue ESA SP-1200 (HEASARC copy)'),
  milkyway=dict(file='milkyway.webp', width=W, height=H, encoding='sRGB (set SRGBColorSpace); linear radiance = texel*%.4f in SVS units'%SCALE, scale=round(SCALE,4),
     frame='already reprojected to engine ecliptic axes; u = atan2(-dir.z, dir.x)/(2*PI)+0.5, v(top=0) = 0.5-asin(dir.y)/PI (flipY texture: 0.5+asin(dir.y)/PI)',
     content='1.7 billion Gaia/Tycho stars integrated light WITHOUT the individually drawn bright stars; add stars.bin on top'),
  matrices=dict(note='row-major 3x3, v_engine = M * v', equatorialJ2000_to_engine=EQ2ENG.round(10).tolist(), galactic_to_engine=GAL2ENG.round(10).tolist()),
  brightest=bright), open(OUT+'stars.json','w'), ensure_ascii=False, indent=1)
print(len(arr), 'stars; scale', SCALE, [b['name'] for b in bright][:70])
# ---------------- verification overlay
sm = np.load(S+'/out/starmap_eng.npy').astype('f4')
v = (np.clip(sm/.25,0,1)**(1/2.2)*255).astype('u1')[...,::-1].copy()
def px(D): return ((np.arctan2(-D[2],D[0])/(2*np.pi)+.5)*W, (.5-np.arcsin(D[1])/np.pi)*H)
marks = [(b['name'], b['dir']) for b in bright[:40]] + [('GALACTIC CENTRE', GAL2ENG@[1,0,0]), ('N GAL POLE', GAL2ENG@[0,0,1])]
for n,D in marks:
    x,y = px(D); cv2.circle(v,(round(x),round(y)),16,(0,140,255),2); cv2.putText(v,n.encode('ascii','ignore').decode(),(round(x)+20,round(y)),0,1.1,(0,220,255),2)
    c = sm[max(0,int(y)-3):int(y)+4, max(0,int(x)-3):int(x)+4].max()
    if n in ('Sirius','Betelgeuse','Vega','Canopus','Polaris','Achernar','Arcturus'): print(n, 'pixel', round(x),round(y),'peak within 3px', c)
cv2.imwrite(S+'/look/sky_verify.jpg', cv2.resize(v,(2048,1024),interpolation=cv2.INTER_AREA))
