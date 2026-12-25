"""Saturn, Uranus, Neptune, Venus, Sun, thin rings, manifest. usage: 40_other_bodies.py <scratch> <project> [names]"""
import sys, os, json, glob, numpy as np, cv2, tifffile
from common import *
S,P=sys.argv[1:3]; sel=sys.argv[3:]; B=P+'/public/assets/bodies/'
on=lambda k: not sel or k in sel
for k in ('saturn','uranus','neptune','venus','sun','jupiter','earth'): os.makedirs(B+k,exist_ok=True)
def lossless(fn,a):
    """near featureless maps: lossless keeps the dither, lossy WebP would show 16 px chroma blocks"""
    from PIL import Image; Image.fromarray(a).save(fn,lossless=True,quality=80,method=5); print(fn.split('assets/')[-1],a.shape,os.path.getsize(fn)//1024,'KB lossless')
def ss(a,b,x): t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
def sphere_noise(W,H,seed,f0,f1,beta,ax=1.0,oct_=3):
    """seamless band noise on the sphere: 3 rotated tri-planar periodic noise fields sampled in 3-D position; ax squeezes latitude -> zonal streaks"""
    N=Noise(seed); T=[N.spec(1024,1024,f0,f1,beta) for _ in range(3)]
    lon=(np.arange(W)+.5)/W*2*np.pi; lat=(.5-(np.arange(H)+.5)/H)*np.pi; o=np.zeros((H,W),'f4')
    c=np.cos(lat)[:,None]; X=(c*np.cos(lon)[None]).astype('f4'); Y=(c*np.sin(lon)[None]).astype('f4'); Z=np.repeat(np.sin(lat)[:,None],W,1).astype('f4')*ax
    for i,(a,b,w) in enumerate(((Y,Z,X*X),(X,Z,Y*Y),(X,Y,(Z/ax)**2))):
        q=cv2.remap(T[i],((a*.45*1024+512+i*77)%1024).astype('f4'),((b*.45*1024+512+i*131)%1024).astype('f4'),cv2.INTER_LINEAR,borderMode=cv2.BORDER_WRAP); o+=q*w**.5
    return o/o.std()
def zonal_shear(img,lat,amp,seed):
    """displace rows in longitude by a smooth jet profile"""
    r=np.random.default_rng(seed); H,W=img.shape[:2]; p=sum(a*np.sin(f*np.radians(lat)+ph) for a,f,ph in zip(r.normal(size=8)*amp,r.integers(4,30,8),r.random(8)*6.28))
    x=(np.arange(W)[None]+p[:,None])%W; pad=np.concatenate([img,img[:,:4]],1); y=np.repeat(np.arange(H)[:,None],W,1)
    return cv2.remap(pad,x.astype('f4'),y.astype('f4'),cv2.INTER_LINEAR)
lum=np.array([.2126,.7152,.0722])
# ------------------------------------------------------------------ Saturn
if on('saturn'):
    W,H=4096,2048; lat=90-(np.arange(H)+.5)/H*180; lon=((np.arange(W)+.5)/W-.5)*360
    base=lin(cv2.imread(S+'/dl/sss_8k_saturn.jpg')[...,::-1].astype('f4')/255); prof=np.median(base,1)      # natural colour zonal profile (Cassini based, SSS CC-BY)
    prof=cv2.GaussianBlur(prof[:,None].astype('f4'),(1,0+31),5)[:,0]
    L=prof@lum; chroma=prof/L[:,None]
    # pull colour to Cassini natural-colour portraits: muted butterscotch, lower chroma towards the poles, faint blue-grey in far north
    gold=np.array([1.185,.965,.555]); chroma=.25*chroma+.75*gold; bl=np.exp(-((np.abs(lat)-13)/5)**2)[:,None]; chroma=chroma*(1+bl*np.array([.035,-.012,-.10])); chroma/= (chroma@lum)[:,None]
    pole=ss(58,86,np.abs(lat))[:,None]; chroma=chroma*(1-pole*.6)+np.array([1.03,1.0,.76])*pole*.6
    # band structure: Hubble OPAL 2019 (F631N/F502N) north, mirrored with jitter for the south
    op=tifffile.imread(S+'/dl/sat26.tif').transpose(1,2,0)[...,:2].astype('f4').mean(-1)/255; ola=90-(np.arange(900)+.5)/5; op=op[:430]
    z=np.median(op,1); hp=z-cv2.GaussianBlur(z[:,None],(1,0+81),12)[:,0]; hp/=np.abs(hp).max()
    nl=np.interp(np.abs(lat)*np.where(lat<0,1.07,1)+np.where(lat<0,1.3,0),ola[:430][::-1],hp[::-1])
    fine=np.random.default_rng(4).standard_normal(H); fine=cv2.GaussianBlur(fine[:,None].astype('f4'),(1,0+31),2.2)[:,0]; fine/=fine.std()
    m2=cv2.resize((op-z[:,None])[4:400],(W,int(396/900*H)),interpolation=cv2.INTER_CUBIC); m2-=cv2.GaussianBlur(m2,(0,0),40); t2=np.zeros((H,W),'f4'); t2[9:9+m2.shape[0]]=m2; t2[H-9-m2.shape[0]:H-9]+=np.roll(m2[::-1],1300,1)*(np.abs(lat[H-9-m2.shape[0]:H-9])>12)[:,None]
    t2=np.clip(t2,-.10,.10)
    Lm=L/L.max(); Lm=cv2.GaussianBlur(Lm[:,None].astype('f4'),(1,0+41),8)[:,0]; Lm=.74*Lm**.8; Lm=Lm*(1-.09*np.exp(-((np.abs(lat)-41)/2.2)**2)-.05*np.exp(-((np.abs(lat)-15)/4)**2)+.03*np.exp(-((np.abs(lat)-46)/2)**2)); Lm=Lm*(1-.22*ss(50,88,np.abs(lat)))
    turb=zonal_shear(sphere_noise(W,H,3,5,160,2.3,3.0),lat,60,9); act=(np.exp(-((np.abs(lat)-38)/9)**2)+.6*np.exp(-((np.abs(lat)-62)/9)**2)+.15)[:,None]
    I=Lm[:,None]*(1+.085*nl[:,None]+.009*fine[:,None]+.55*t2+.013*turb*act)
    # north polar hexagon (78 N) with darker, slightly warmer-green interior and the 89 N eye
    th=(np.radians(lon+17)%(np.pi/3))-np.pi/6; hexl=90-12.2*np.cos(np.pi/6)/np.cos(th)*1.07; d=lat[:,None]-hexl[None]
    I=I*(1-.07*ss(-.4,.5,d))*(1+.05*np.exp(-(d/.35)**2)-.05*np.exp(-((d-.9)/.4)**2)); I=I*(1-.35*ss(88.3,89.4,lat))[:,None]*(1-.25*ss(88,89.3,-lat))[:,None]
    c=np.clip(I[...,None]*chroma[:,None],0,1).astype('f4'); s8=to8(srgb(c).astype('f4')); webp(B+'saturn/color.webp',s8,98)
    show(S+'/look/sat_globe.jpg',np.hstack([globe(s8,20,14,sun=(-.5,.25,.8)),globe(s8,60,66,sun=(-.3,.3,.8))]))
# ------------------------------------------------------------------ Uranus / Neptune  (Irwin et al. 2024 MNRAS 527: both pale greenish blue)
def ice_giant(name,col,build):
    W,H=2048,1024; lat=90-(np.arange(H)+.5)/H*180; lon=((np.arange(W)+.5)/W-.5)*360
    c=lin(np.array(col)/255.)[None,None]*np.ones((H,W,1)); c=build(c,lat,lon,W,H); s8=to8(srgb(np.clip(c,0,1)).astype('f4')); lossless(B+name+'/color.webp',s8 if name=='neptune' else to8(srgb(np.clip(cv2.resize(c.astype('f4'),(1024,512),interpolation=cv2.INTER_AREA),0,1)).astype('f4')))
    show(S+f'/look/{name}_globe.jpg',np.hstack([globe(s8,20,10,sun=(-.35,.2,.9)),globe(s8,60,-50,sun=(-.3,.1,.9))]))
def ur(c,lat,lon,W,H):
    t=zonal_shear(sphere_noise(W,H,8,2,30,3,2.5),lat,12,3); hood=ss(38,58,-lat)*.085+ss(48,64,lat)*.045     # haze hoods: 2080 south pole is leaving summer -> stronger
    b=.012*np.cos(np.radians(lat*7.0))+.010*np.exp(-((lat+45)/3.5)**2)+.006*np.sin(np.radians(lat*17)+1)-.012*np.exp(-((lat-2)/9)**2)
    c=c*(1+hood[:,None]+b[:,None]+.0035*t)[...,None]; w=(hood*3.2)[:,None,None]; g=c@lum; c=c*(1-w)+(g[...,None]*np.array([1.0,1.0,.99]))*w          # hood is whiter
    for lo,la,r in ((-70,33,1.2),(100,29,.9)): d=((lon-lo)/(r*2.4))[None]**2+((lat-la)/r)[:,None]**2; c=c*(1+.05*np.exp(-d))[...,None]
    return c
def ne(c,lat,lon,W,H):
    t=zonal_shear(sphere_noise(W,H,18,2,40,2.8,2.5),lat,20,5)
    b=-.030*np.exp(-((lat+55)/7)**2)+.018*np.cos(np.radians(lat*5+20))+.012*np.exp(-((lat+80)/9)**2)-.016*np.exp(-((lat-35)/9)**2)
    c=c*(1+b[:,None]+.008*t)[...,None]
    dark=np.exp(-(((lon+30)/13)[None]**2+((lat+21)/5.2)[:,None]**2)**1.5)+.5*np.exp(-(((lon-120)/6)[None]**2+((lat+54)/3)[:,None]**2)**1.5); c=c*(1-dark[...,None]*np.array([.17,.10,.055]))   # dark vortex, faint
    s=zonal_shear(sphere_noise(W,H,28,6,140,2.0,7),lat,26,6); env=np.zeros((H,W))
    for lo,la,wl,wt,a in ((-28,-28.5,15,1.3,1.),(-34,-26,9,.8,.7),(60,-43,26,1.8,.45),(150,-70,20,1.5,.45),(-120,28,28,2.2,.40),(20,24,18,1.5,.30),(118,-51,5,.9,.6)): dl=(lon-lo+180)%360-180; env=np.maximum(env,a*np.exp(-(dl/wl)[None]**2-((lat-la)/wt)[:,None]**2))
    cl=(env*ss(-.6,1.8,s))[...,None]*.42; return c*(1-cl)+np.array([.86,.90,.92])*cl       # methane-ice cirrus
if on('uranus'): ice_giant('uranus',(176,214,216),ur)
if on('neptune'): ice_giant('neptune',(160,202,217),ne)
# ------------------------------------------------------------------ Venus
if on('venus'):
    W,H=4096,2048; v=cv2.imread(S+'/dl/sss_4k_venus_atmosphere.jpg')[...,::-1].astype('f4')/255; g=v[...,2]*.6+v[...,1]*.4
    lo=cv2.GaussianBlur(np.concatenate([g[:,-600:],g,g[:,:600]],1),(0,0),150)[:,600:-600]; d=(g-lo); d/=np.percentile(np.abs(d),99.5); r=np.clip((g-g.mean())/np.percentile(np.abs(g-g.mean()),99.5),-1,1)
    uv=np.clip(.5+.34*d+.16*r,0,1); pol=ss(58,80,np.abs(90-(np.arange(H)+.5)/H*180))[:,None]; uv=uv*(1-.35*pol)+.80*.35*pol
    webp(B+'venus/clouds_uv.webp',to8(uv.astype('f4')),88)
    s=cv2.resize(uv.astype('f4'),(2048,1024),interpolation=cv2.INTER_AREA)-.5; col=np.array([.815,.752,.612])       # Bond albedo ~0.76, B-V 0.82: creamy, almost white
    c=col*(1+s[...,None]*np.array([.045,.065,.13])); v8=to8(srgb(np.clip(c,0,1)).astype('f4')); lossless(B+'venus/color.webp',to8(srgb(np.clip(cv2.resize(c.astype('f4'),(1024,512),interpolation=cv2.INTER_AREA),0,1)).astype('f4')))
    show(S+'/look/venus_globe.jpg',np.hstack([globe(v8,20,-10,sun=(-.5,.1,.8)),globe((uv*255).astype('u1'),20,-10,sun=(-.2,.1,.9))]))
# ------------------------------------------------------------------ Sun
if on('sun'):
    from astropy.io import fits
    m=fits.open(S+'/dl/hmi_2149.fits'); m=[h.data for h in m if h.data is not None][0]; m=np.nan_to_num(m.astype('f4')); h,w=m.shape
    W,H=4096,2048; la=(.5-(np.arange(H)+.5)/H)*np.pi; yy=((np.sin(la)+1)/2*h-.5).astype('f4'); xx=((np.arange(W)+.5)/W*w-.5).astype('f4')
    b=cv2.remap(m,np.tile(xx,(H,1)),np.tile(yy[:,None],(1,W)),cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE)
    a=np.abs(b); a1=cv2.GaussianBlur(a,(0,0),1.0); a3=cv2.GaussianBlur(a,(0,0),2.5)
    pen=ss(260,560,a3); um=ss(620,1150,a1); I=1-.24*pen-.58*um; fac=ss(25,160,a3)*(1-pen); N=Noise(5); wob=N.spec(H,W,120,900,1.2)
    I=I+.008*fac*(1+.5*wob)-.05*pen*np.clip(wob,-1,1)*(1-um)
    webp(B+'sun/photosphere.webp',to8(np.clip(I/1.06,0,1).astype('f4')),92); webp(B+'sun/faculae.webp',to8(np.clip(cv2.resize(fac,(2048,1024),interpolation=cv2.INTER_AREA),0,1)),82)
    # granulation tile: 1024 px = 30 000 km; granules ~1000-1500 km, bright cells, dark intergranular lanes
    sys.argv=[sys.argv[0],S,P,'__none__']; import importlib; sf=importlib.import_module('50_surface'); n=1024; r=np.random.default_rng(1); k=30
    gx,gy=np.meshgrid(np.arange(k),np.arange(k)); pts=(np.stack([gx,gy],-1).reshape(-1,2)+.5+r.uniform(-.46,.46,(k*k,2)))/k*n; ns=Noise(2)
    f1,f2,i=sf.worley(pts%n,n,*sf.wpair(ns,8,3.2)); e=f2-f1; br=r.normal(0,.05,k*k)[i]; g=sf.wblur((.66+.40*ss(-3,15,e)-.05*(f1/20)**2).astype('f4'),1.8)+sf.wblur(br.astype('f4'),2.5)+.02*ns.spec(n,n,30,200,1.5)+.02*ns.spec(n,n,2,8,2)
    f=N.spec(1024,1024,1,1.5,1)*0; webp(B+'sun/granulation.webp',to8(np.clip(g/1.12,0,1).astype('f4')),90)
    im=np.repeat((np.clip(I/1.06,0,1)*255).astype('u1')[...,None],3,2); y,x=np.mgrid[0:900,0:900]; 
    show(S+'/look/sun.jpg',np.hstack([globe(im,30,7,sun=(0,0,1)),np.repeat((np.clip(np.tile(g,(2,2))[:900,:900]/1.12,0,1)*255).astype('u1')[...,None],3,2)]))
# ------------------------------------------------------------------ thin rings as radial textures
U=[('6',41837,1.5,.3),('5',42234,2,.5),('4',42571,2.5,.3),('alpha',44718,7.5,.4),('beta',45661,8,.3),('eta',47176,1.6,.3),('gamma',47627,2.5,.9),('delta',48300,5,.5),('lambda',50024,2,.05),('epsilon',51149,58,1.0)]
Nn=[('Galle',42000,2000,8e-5),('Le Verrier',53200,110,.002),('Lassell',55200,4000,1.5e-4),('Arago',57200,100,2e-4),('Adams',62932,35,.0045)]
if on('rings'):
    def strip(fn,lst,r0,r1,n,col,minw,boost):
        r=r0+(np.arange(n)+.5)*(r1-r0)/n; t=np.zeros(n)
        for _,c,w,ta in lst: ww=max(w,minw); t+=ta*(w/ww)*np.clip((ww/2+(r1-r0)/n/2-np.abs(r-c))/((r1-r0)/n),0,1)
        op=np.clip((1-np.exp(-t))*boost,0,1); a=np.round(np.stack([np.full(n,col[2]),np.full(n,col[1]),np.full(n,col[0]),op*255],1)).astype('u1')[None]; cv2.imwrite(fn,a,[cv2.IMWRITE_PNG_COMPRESSION,9]); print(fn.split('assets/')[-1],op.max())
    strip(B+'uranus/rings.png',U,41500,51500,4096,(74,72,70),5,1); strip(B+'neptune/rings.png',Nn,40500,63500,4096,(92,80,72),40,60)
