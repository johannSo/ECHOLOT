"""Shared helpers: colour, noise, encoders."""
import os, subprocess, glob, numpy as np, cv2, tempfile
def lin(x): return np.where(x<=.04045, x/12.92, ((np.maximum(x,0)+.055)/1.055)**2.4)
def srgb(x): return np.where(x<=.0031308, 12.92*x, 1.055*np.maximum(x,1e-9)**(1/2.4)-.055)
def to8(x, seed=0):
    r = np.random.default_rng(seed); d = r.random(x.shape,'f4')-r.random(x.shape,'f4')
    return np.clip(np.round(x*255+d*.6),0,255).astype('u1')
def webp(fn, rgb8, q=88):
    a = rgb8[...,::-1] if rgb8.ndim==3 and rgb8.shape[2]==3 else rgb8
    if rgb8.ndim==3 and rgb8.shape[2]==4: a = rgb8[...,[2,1,0,3]]
    cv2.imwrite(fn, a, [cv2.IMWRITE_WEBP_QUALITY, q]); print(fn.split('assets/')[-1], a.shape, os.path.getsize(fn)//1024, 'KB')
def ktx2(S, fn, rgb8, srgb=True, q=190, mode='etc1s', rdo=1.0):
    """KTX-Software 4.4.2 'ktx create'. Mipmapped (lanczos4, wrap u)."""
    k = glob.glob(S+'/ktx/*/bin/ktx')[0]; env = dict(os.environ, LD_LIBRARY_PATH=os.path.join(os.path.dirname(k),'../lib'))
    t = tempfile.mktemp(suffix='.png'); cv2.imwrite(t, rgb8[...,::-1] if rgb8.ndim==3 else rgb8)
    f = ('R8G8B8_' if rgb8.ndim==3 else 'R8_')+('SRGB' if srgb and rgb8.ndim==3 else 'UNORM')
    c = [k,'create','--format',f,'--generate-mipmap','--mipmap-wrap','clamp','--threads','4','--assign-tf','srgb' if srgb else 'linear','--assign-primaries','bt709']
    c += (['--encode','basis-lz','--clevel','2','--qlevel',str(q)] if mode=='etc1s' else ['--encode','uastc','--uastc-quality','1','--uastc-rdo','--uastc-rdo-l',str(rdo),'--zstd','18'])
    r = subprocess.run(['nice']+c+[t,fn], env=env, capture_output=True, text=True); os.remove(t)
    if r.returncode: raise RuntimeError(r.stderr)
    print(fn.split('assets/')[-1], rgb8.shape, os.path.getsize(fn)//1024, 'KB', mode)
def area(a, W, H): return cv2.resize(a, (W,H), interpolation=cv2.INTER_AREA)
def globe(tex, lon0=0, lat0=15, sun=(-.6,.35,.72), R=420, W=960, H=900, linear=False, amb=0.0):
    """Orthographic lit preview, returns sRGB uint8 RGB."""
    y,x = np.mgrid[0:H,0:W].astype('f4'); x=(x-W/2)/R; y=-(y-H/2)/R; r2=x*x+y*y; z=np.sqrt(np.maximum(1-r2,0))
    la=np.radians(lat0); yy=y*np.cos(la)+z*np.sin(la); zz=-y*np.sin(la)+z*np.cos(la)
    lon=np.arctan2(x,zz)+np.radians(lon0); lat=np.arcsin(np.clip(yy,-1,1))
    t=tex if linear else lin(tex.astype('f4')/255)
    if t.ndim==2: t=t[...,None].repeat(3,2)
    h,w=t.shape[:2]; u=((lon/(2*np.pi)+.5)%1)*w-.5; v=(.5-lat/np.pi)*h-.5
    c=cv2.remap(t.astype('f4'),u.astype('f4'),v.astype('f4'),cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE)
    s=np.array(sun)/np.linalg.norm(sun); nl=np.maximum(x*s[0]+y*s[1]+z*s[2],0)
    c=c*(nl[...,None]**.9*1.0+amb)*np.clip((1-np.sqrt(r2))*R,0,1)[...,None]
    return (np.clip(srgb(np.clip(c*1.15,0,1)),0,1)*255).astype('u1')
def show(fn, rgb): cv2.imwrite(fn, rgb[...,::-1] if rgb.ndim==3 else rgb)
class Noise:
    """Periodic value-gradient noise via FFT-filtered white noise."""
    def __init__(s, seed): s.r=np.random.default_rng(seed)
    def spec(s, h, w, f0, f1, beta=2.0, aniso=1.0):
        """band-limited 1/f^beta (power) tileable noise, zero mean unit std; f in cycles/tile; aniso>1 stretches along x"""
        n=np.fft.rfft2(s.r.standard_normal((h,w)).astype('f4')); fy=np.fft.fftfreq(h)*h; fx=np.fft.rfftfreq(w)*w
        f=np.sqrt(fy[:,None]**2+(fx[None]*aniso)**2)+1e-6
        a=f**(-beta/2)*np.exp(-(f0/f)**4)*np.exp(-(f/f1)**4); a[0,0]=0
        o=np.fft.irfft2(n*a,s=(h,w)).astype('f4'); return (o-o.mean())/o.std()
