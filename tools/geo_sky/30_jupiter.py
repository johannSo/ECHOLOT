"""Jupiter: Cassini cylindrical map PIA07782 -> natural colour, poles repaired, flow-aligned sub-pixel filaments.
usage: 30_jupiter.py <scratch> <project>"""
import sys, numpy as np, cv2, tifffile, os
from numba import njit
from common import *
S,P=sys.argv[1:3]; O=P+'/public/assets/bodies/jupiter/'; os.makedirs(O,exist_ok=True)
W,H=8192,4096
a=tifffile.imread(S+'/dl/PIA07782.tif')[:, :3600].astype('f4')/255
a=lin(a[:1800])
lat=90-(np.arange(1800)+.5)/10

# --- polar repair: beyond +-76 deg blend towards zonal mean + 3-D turbulent mottling (source is smeared / missing there)
def zmean(l0,l1): m=(lat>l0)&(lat<l1); return a[m].mean((0,1))
# isolated reseau-like specks
md=np.stack([cv2.medianBlur(a[...,k],5) for k in range(3)],-1); sp=(np.abs(a-md).max(-1)>.16)&(np.abs(lat)[:,None]<50); sp=cv2.dilate(sp.astype('u1'),np.ones((3,3)))[...,None]>0; a=np.where(sp,md,a)
def polar_mottle(sign, n=1024, seed=5):
    N=Noise(seed); h=N.spec(n,n,10,260,1.75); w1=N.spec(n,n,3,24,3); w2=N.spec(n,n,3,24,3)
    y,x=np.mgrid[0:n,0:n].astype('f4')
    for k in range(2): h=cv2.remap(h,x+w1*7,y+w2*7,cv2.INTER_CUBIC,borderMode=cv2.BORDER_WRAP)
    # cyclones (Juno): central one with ring of 5 (south) or 8 (north), as swirl of the field
    rng=np.random.default_rng(seed); K=5 if sign<0 else 8; cs=[(n/2,n/2)]+[(n/2+n*.5*7/28*np.cos(2*np.pi*i/K+.2),n/2+n*.5*7/28*np.sin(2*np.pi*i/K+.2)) for i in range(K)]
    for cx,cy in cs:
        dx,dy=x-cx,y-cy; r=np.sqrt(dx*dx+dy*dy)/(n*.042); th=2.6*np.exp(-r*r)*sign
        h=cv2.remap(h,(cx+dx*np.cos(th)-dy*np.sin(th)).astype('f4'),(cy+dx*np.sin(th)+dy*np.cos(th)).astype('f4'),cv2.INTER_CUBIC,borderMode=cv2.BORDER_WRAP)
        h-= .5*np.exp(-r*r*3)
    return h     # covers colatitude 0..28 deg over radius n/2
lon=(np.arange(3600)+.5)/3600*2*np.pi
for sign in (1,-1):
    m=polar_mottle(sign); n=m.shape[0]; col=zmean(66,74) if sign>0 else zmean(-74,-66)
    rows=np.where(sign*lat>64)[0]; co=90-sign*lat[rows]; r=co/28*n/2
    mx=(n/2+r[:,None]*np.cos(lon)[None]).astype('f4'); my=(n/2+r[:,None]*np.sin(lon)[None]).astype('f4')
    d=cv2.remap(m,mx,my,cv2.INTER_LINEAR,borderMode=cv2.BORDER_WRAP)
    hood=np.clip(1-co/27,0,1)[:,None,None]**.7
    syn=col*(1+.085*d[...,None]*np.array([.9,1,1.05],'f4'))*(1-.34*hood*np.array([1.03,1.0,.90],'f4'))      # Juno: poles darker and greyer-blue than the hood
    t=np.clip((27-co)/14,0,1); t=(t*t*(3-2*t))[:,None,None]
    a[rows]=a[rows]*(1-t)+syn*t
# --- colour: PIA07782 is contrast stretched and bluish; pull towards Cassini natural-colour portrait PIA04866 / Hubble visual impression
L=(a@np.array([.2126,.7152,.0722],'f4'))[...,None]
a=L+(a-L)*.92; a=a*np.array([1.06,.962,.81],'f4')
la=np.abs(lat)[:,None,None]; t=np.clip((la-38)/25,0,1)       # high latitudes: grey-tan instead of steel blue
L=(a@np.array([.2126,.7152,.0722],'f4'))[...,None]
a=a*(1-t*.65)+(L*np.array([1.09,.99,.84],'f4'))*t*.65
a=np.clip(a,0,1)**1.06
# --- upscale and detail in latitude strips (keeps memory < 700 MB)
a=a.astype('f4')
def gw(x,s): return cv2.GaussianBlur(x,(0,0),s)
@njit(fastmath=True)
def lic(n,vx,vy,K):
    H,W=n.shape; o=np.zeros_like(n)
    for i in range(H):
        for j in range(W):
            acc=n[i,j]; w=1.
            for sg in (-1.,1.):
                x,y=float(j),float(i); px,py=sg,0.
                for k in range(K):
                    ii=min(max(int(y+.5),0),H-1); jj=int(x+.5)%W; p=vx[ii,jj]; q=vy[ii,jj]
                    if p*px+q*py<0: p=-p; q=-q
                    px,py=p,q; x+=p; y+=q
                    ii=min(max(int(y+.5),0),H-1); jj=int(x+.5)%W; g=1-(k/K)**2; acc+=n[ii,jj]*g; w+=g
            o[i,j]=acc/w
    return o
N=Noise(11); NA=N.spec(2048,4096,150,1000,1.0); NB=N.spec(2048,4096,60,420,1.4)
lum=np.array([.2126,.7152,.0722],'f4'); sx=W/3600; sy=H/1800; X0=((np.arange(W+64)-32+.5)/sx-.5).astype('f4')
src=np.concatenate([a[:,-24:],a,a[:,:24]],1); o8=np.zeros((H,W,3),'u1'); ref=None; PAD=40; ST=512
for y0 in range(0,H,ST):
    ys=np.arange(y0-PAD,y0+ST+PAD); my=((ys+.5)/sy-.5).astype('f4')
    b=np.clip(cv2.remap(src,np.tile(X0+24,(len(ys),1)),np.tile(my[:,None],(1,W+64)),cv2.INTER_CUBIC,borderMode=cv2.BORDER_REPLICATE),0,1)
    Y=srgb(b@lum).astype('f4'); g=gw(Y,1.6); gx=cv2.Sobel(g,cv2.CV_32F,1,0,ksize=3); gy=cv2.Sobel(g,cv2.CV_32F,0,1,ksize=3)
    th=.5*np.arctan2(2*gw(gx*gy,4),gw(gx*gx,4)-gw(gy*gy,4))+np.pi/2; vx,vy=np.cos(th).astype('f4'),np.sin(th).astype('f4')
    ix=np.arange(W+64)%4096; iy=ys%2048
    n1=lic(NA[iy][:,ix],vx,vy,22); n2=lic(NB[(iy+700)%2048][:,ix],vx,vy,34)
    if ref is None: ref=(n1.std(),n2.std())
    dt=.62*n1/ref[0]+.5*n2/ref[1]
    hf=Y-gw(Y,5); amp=np.clip(np.sqrt(gw(hf*hf,10)),0,.05); lt=np.abs(90-(ys+.5)/H*180); fade=np.clip((86-lt)/14,0,1)[:,None]
    Y2=np.clip(Y+.55*(Y-gw(Y,1.7))+dt*(amp*.62+.0035)*fade,0,1)
    k=(lin(Y2)/np.maximum(lin(Y),1e-4))[...,None]; out=np.clip(b*k,0,1)[PAD:PAD+ST,32:32+W]
    o8[y0:y0+ST]=to8(srgb(out).astype('f4'),y0); print(y0,flush=True)
    if y0==2048: cmp=(srgb(b[PAD:PAD+500,2532:3732])*255).astype('u1')
np.save(S+'/out/jup.npy',o8)
show(S+'/look/jup_crop.jpg',np.vstack([o8[2048:2548,2500:3700],cmp]))
small=cv2.resize(o8,(2048,1024),interpolation=cv2.INTER_AREA)
show(S+'/look/jup_globe.jpg',np.hstack([globe(small,-110,3,sun=(-.75,.05,.66)),globe(small,60,-62,sun=(-.3,.3,.8))]))
webp(O+'color_2k.webp',small,84)
if '--noenc' not in sys.argv: ktx2(S,O+'color.ktx2',o8,q=215)
