"""Tileable PBR detail sets, 1024 px. usage: 50_surface.py <scratch> <project> [names...]
Outputs surface/<name>_{albedo,normal,orm}.webp ; orm: R=AO G=roughness B=height(0..1) ; normal OpenGL +Y.
Height based sets are pure code; mars_*, basalt_rock, layered_sandstone use ambientCG CC0 photogrammetry."""
import sys, os, json, numpy as np, cv2
from numba import njit
from common import *
S,P=sys.argv[1:3]; O=P+'/public/assets/surface/'; os.makedirs(O,exist_ok=True); sel=sys.argv[3:]
n=1024
yy,xx=np.mgrid[0:n,0:n].astype('f4')
man_f=O+'manifest.json'; man=json.load(open(man_f)) if os.path.exists(man_f) else dict(size=n,format='webp',channels=dict(albedo='sRGB, neutral, mean ~0.5 sRGB-encoded linear mean see albedoMeanLinear: finalColor = tex/albedoMeanLinear*bodyColour',normal='tangent space OpenGL (+Y up)',orm='R=ambient occlusion, G=roughness, B=height (0..1)'),sets={})
def wblur(x,s):
    k=int(4*s)+1; q=np.pad(x,[(k,k),(k,k)]+[(0,0)]*(x.ndim-2),mode='wrap'); return cv2.GaussianBlur(q,(0,0),s)[k:-k,k:-k]
def warp(x,dx,dy,interp=cv2.INTER_CUBIC):
    k=128; q=np.pad(x,[(k,k),(k,k)]+[(0,0)]*(x.ndim-2),mode='wrap')
    return cv2.remap(q.astype('f4'),((xx+dx)%n+k).astype('f4'),((yy+dy)%n+k).astype('f4'),interp)
def normal(h,tile_m,px_m=None):            # h in metres
    d=tile_m/n; gx=(np.roll(h,-1,1)-np.roll(h,1,1))/(2*d); gy=(np.roll(h,-1,0)-np.roll(h,1,0))/(2*d)
    N=np.stack([-gx,gy,np.ones_like(h)],-1); return N/np.linalg.norm(N,axis=-1,keepdims=True)
def ao(h,tile_m,strength=1.0):
    d=tile_m/n; o=np.zeros_like(h)
    for s in (2,4,8,16,32,64): o+=np.clip((wblur(h,s)-h)/(s*d),0,1.5)
    return np.exp(-o*.55*strength)
def save(name,alb,h,rough,tile,src,note,N=None,AO=None,mean=.5):
    alb=alb if alb.ndim==3 else alb[...,None].repeat(3,2)
    m=alb.mean((0,1)); g=float(m@[.2126,.7152,.0722]); alb=np.clip(alb*(lin(np.array(mean))/g),0,1); g2=float((alb@np.array([.2126,.7152,.0722])).mean())
    N=normal(h,tile) if N is None else N; A=ao(h,tile) if AO is None else AO
    lo,hi=np.percentile(h,[.05,99.95]); hh=np.clip((h-lo)/(hi-lo),0,1)
    webp(O+name+'_albedo.webp',to8(srgb(alb)),88); webp(O+name+'_normal.webp',to8(N*.5+.5,1),92)
    webp(O+name+'_orm.webp',to8(np.stack([np.clip(A,0,1),np.clip(rough*np.ones_like(h),0,1),hh],-1),2),88)
    man['sets'][name]=dict(tileMeters=tile,heightRangeMeters=round(float(hi-lo),4),albedoMeanLinear=round(g2,4),roughnessMean=round(float(np.mean(rough)),3),source=src,note=note)
    preview(name,alb,N,A,rough*np.ones_like(h),tile,h,name=='titan_pebbles')
@njit(cache=True)
def shadow(h,d,sx,sy,sz,steps):
    n=h.shape[0]; o=np.ones((n,n),np.float32); L=np.hypot(sx,sy); ux,uy,t=sx/L,-sy/L,sz/L
    for j in range(n):
        for i in range(n):
            for k in range(1,steps):
                q=h[int(j+uy*k+.5)%n,int(i+ux*k+.5)%n]-h[j,i]-k*d*t
                if q>0: o[j,i]=max(0.,1-q/(d*1.2)); break
    return o
def preview(name,alb,N,A,R,tile,h=None,diffuse=False):
    """left: 3x3 tiles from above, right: eye height 1.6 m perspective. Low sun with cast shadows."""
    L=np.array([-.80,.38,.42]); L=L/np.linalg.norm(L); nl=np.clip(N@L,0,1)
    if h is not None and not diffuse: nl=nl*shadow(h.astype('f8'),tile/n,L[0],L[1],L[2],90)
    V=np.array([0,-.5,.86]); Hh=(L+V)/np.linalg.norm(L+V)
    sp=np.clip(N@Hh,0,1)**(2/np.maximum(R,.08)**4)*.04*(1/np.maximum(R,.08)**2)
    c=alb*(nl*2.3*A+.07*A)[...,None]+(sp*nl*1.5)[...,None] if not diffuse else alb*(A*(.35+1.0*np.clip(N[...,2],0,1)**2))[...,None]
    t=cv2.resize(np.tile(c,(3,3,1)).astype('f4'),(760,760),interpolation=cv2.INTER_AREA)
    W,Hh_=1500,1520; f=1100.; y,x=np.mgrid[0:Hh_,0:W].astype('f4'); pt=np.radians(27); dy=-(y-Hh_/2)/f; dx=(x-W/2)/f
    fw=np.cos(pt)+dy*np.sin(pt); up=-np.sin(pt)+dy*np.cos(pt); ok=up<-.02; t0=np.where(ok,-1.6/np.minimum(up,-.02),0); U=(dx*t0/tile%1)*n; Vv=((-fw*t0/tile)%1)*n
    p=cv2.remap(np.pad(c,((1,1),(1,1),(0,0)),mode='wrap').astype('f4'),(U+.5).astype('f4'),(Vv+.5).astype('f4'),cv2.INTER_LINEAR); m=c.mean((0,1)); far=np.clip((t0-14)/25,0,1)[...,None]; p=p*(1-far)+m*far; p=p*ok[...,None]
    p=cv2.resize(p.astype('f4'),(750,760),interpolation=cv2.INTER_AREA)
    show(S+f'/look/sf_{name}.jpg',(np.clip(srgb(np.clip(np.hstack([t,p]),0,1)),0,1)*255).astype('u1'))
# ---------- building blocks
@njit(cache=True)
def stamp_craters(h,C):
    n=h.shape[0]
    for c in range(C.shape[0]):
        cx,cy,r,d,soft=C[c]; R=int(r*2.6)+1
        base=0.
        for j in range(-R,R+1):
            for i in range(-R,R+1):
                q=np.sqrt(((i+int(cx)-cx))**2+((j+int(cy)-cy))**2)/r
                if q>2.6: continue
                if q<1: v=-1+q*q*1.28
                else: v=.28*np.exp(-(q-1)*2.4)*(1 if q<2 else (2.6-q)/.6)
                h[(int(cy)+j)%n,(int(cx)+i)%n]+=v*d*soft
    return h
@njit(cache=True)
def stamp_rocks(h,idm,edge,K,nz,rough,round_):
    """K: x,y,a,b,theta,height,id,embed ; angular if round_ small: intersection of half planes"""
    n=h.shape[0]
    for c in range(K.shape[0]):
        cx,cy,a,b,t,hh,ident,emb=K[c]; R=int(max(a,b)*1.45)+2; ct,st=np.cos(t),np.sin(t)
        np.random.seed(int(ident)+7); m=6+int(np.random.random()*4)
        ang=np.empty(m); off=np.empty(m); tilt=(np.random.random()-.5)*.5; tilt2=(np.random.random()-.5)*.5
        for k in range(m): ang[k]=(k+np.random.random()*.75)*6.28318/m; off[k]=.72+.28*np.random.random()
        for j in range(-R,R+1):
            for i in range(-R,R+1):
                x=(i*ct+j*st)/a; y=(-i*st+j*ct)/b; yi=(int(cy)+j)%n; xi=(int(cx)+i)%n
                w=nz[(yi+int(ident)*37)%n,(xi+int(ident)*91)%n]*rough; r2=np.sqrt(x*x+y*y)
                if round_>0.5:
                    q=(abs(x)**2.3+abs(y)**2.3)**(1/2.3)*(1+w*.35)
                    if q>=1: continue
                    z=np.sqrt(1-q*q)
                else:
                    q=0.
                    for k in range(m):
                        v=(x*np.cos(ang[k])+y*np.sin(ang[k]))/off[k]
                        if v>q: q=v
                    q=q*(1+w*.30)
                    if q>=1: continue
                    z=min((1-q)*2.6,1.0+x*tilt+y*tilt2); z=z*(.92+w*.30)
                z=z*hh-emb*hh
                if z>h[yi,xi]: 
                    h[yi,xi]=z; idm[yi,xi]=ident; edge[yi,xi]=1-q
    return h
def scatter(rng,N,rmin,rmax,alpha,asp=(.6,1),hr=(.5,.8),emb=(.1,.4),id0=1):
    u=rng.random(N); r=(rmin**-alpha+u*(rmax**-alpha-rmin**-alpha))**(-1/alpha); r=np.sort(r)
    return np.stack([rng.random(N)*n,rng.random(N)*n,r,r*rng.uniform(*asp,N),rng.random(N)*6.283,r*rng.uniform(*hr,N),np.arange(N)+id0,rng.uniform(*emb,N)],1)
def craters(rng,N,rmin,rmax,alpha,depth=.36):
    u=rng.random(N); r=(rmin**-alpha+u*(rmax**-alpha-rmin**-alpha))**(-1/alpha); r=np.sort(r)[::-1]
    return np.stack([rng.random(N)*n,rng.random(N)*n,r,r*depth,rng.random(N)**1.6*.9+.1],1)
@njit(cache=True)
def worley(P,n,wx,wy):
    """tileable F1,F2,id with warped coordinates; P in pixel units"""
    f1=np.empty((n,n),np.float32); f2=np.empty((n,n),np.float32); idm=np.empty((n,n),np.int32); m=P.shape[0]; G=int(np.sqrt(m/2)); G=max(G,5); cs=n/G
    cell=[[0 for _ in range(0)] for _ in range(G*G)]
    for k in range(m): cell[min(int(P[k,1]/cs),G-1)*G+min(int(P[k,0]/cs),G-1)].append(k)
    for j in range(n):
        for i in range(n):
            x=(i+wx[j,i])%n; y=(j+wy[j,i])%n; a=1e9; b=1e9; q=-1; ci=int(x/cs); cj=int(y/cs)
            for dj in range(-2,3):
                for di in range(-2,3):
                    for k in cell[((cj+dj)%G)*G+(ci+di)%G]:
                        dx=abs(P[k,0]-x); dy=abs(P[k,1]-y); dx=min(dx,n-dx); dy=min(dy,n-dy); d=np.sqrt(dx*dx+dy*dy)
                        if d<a: b=a; a=d; q=k
                        elif d<b: b=d
            f1[j,i]=a; f2[j,i]=b; idm[j,i]=q
    return f1,f2,idm
def ss(a,b,x): t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
def acg(i,k,gray=False):
    import glob; f=glob.glob(f'{S}/acgz/{i}/*_{k}.*')[0]; a=cv2.imread(f,cv2.IMREAD_UNCHANGED); a=a.astype('f4')/(65535 if a.dtype==np.uint16 else 255)
    a=cv2.resize(a,(n,n),interpolation=cv2.INTER_AREA); a=a[...,::-1] if a.ndim==3 else a
    return a[...,0] if gray and a.ndim==3 else a
sets={}
def reg(f): sets[f.__name__]=f; return f
PROC='procedural (tools/geo_sky/50_surface.py)'
def bumps(N,rng,cnt,rmin,rmax,alpha,mm,hr,emb,nzband=(8,120,2.0),wob=.22,density=None,power=1.0):
    """irregular rounded clods / stones as max-composited height (m)"""
    nz=N.spec(n,n,*nzband).astype('f8'); q=np.full((n,n),-1.); idm=np.zeros((n,n)); e=np.zeros((n,n)); K=scatter(rng,cnt,rmin,rmax,alpha,hr=hr,emb=emb)
    if density is not None: density=density*np.ones((n,n)); K=K[rng.random(len(K))<density[K[:,1].astype(int),K[:,0].astype(int)]]
    K[:,5]*=mm; q=stamp_rocks(q,idm,e,K,nz,wob,1.).astype('f4'); return np.maximum(q,0),idm,e.astype('f4'),K
@reg
def regolith_fine():
    """2 m tile. Reference AS11-40-5877/5880: cohesive powder; smooth patches alternate with cloddy ones, small pits, no terrestrial pebbles"""
    T=2.0; mm=T/n; N=Noise(21); rng=np.random.default_rng(21)
    rufo=ss(-1.0,1.5,N.spec(n,n,2,18,2.0))                                   # cloddy vs. smooth powder
    h=N.spec(n,n,2,16,3.2)*.0060+N.spec(n,n,14,120,2.6)*.0011*(.4+rufo)
    C=craters(rng,150,5,46,1.25); C[:,3]*=mm*.42; h=stamp_craters(h.astype('f8'),C).astype('f4')
    wx,wy=N.spec(n,n,10,90,2.2)*3.2,N.spec(n,n,10,90,2.2)*3.2
    big,_,_,_=bumps(N,rng,420,4,17,1.5,mm,(.22,.5),(.05,.45),density=.12+.75*rufo**2); mid,_,_,_=bumps(N,rng,5200,1.7,6,1.7,mm,(.3,.6),(.05,.5),density=.06+.80*rufo)
    cl=warp(wblur(big,1.0),wx,wy)+warp(wblur(mid,.7),wy,wx); h+=cl*.95
    pit=np.maximum(wblur(N.spec(n,n,30,90,1.4),1)-1.5,0)*rufo; h-=pit*.0016
    h+=N.spec(n,n,110,480,.9)*.00016*(.5+rufo)
    rel=np.clip((h-wblur(h,9))/.004,-1.5,1.5)
    a=.5*(1+.020*N.spec(n,n,3,30,2.2)+.022*N.spec(n,n,60,500,.8)+.035*rel)*(1+.05*ss(.3,1,cl/.006))
    col=a[...,None]*np.array([1.03,1.0,.955],'f4')
    save('regolith_fine',col,h,np.clip(.93+.02*N.spec(n,n,8,200,1),.85,1),T,PROC,'Lunar/airless powder (Moon, Mercury, Callisto dark soil). Tint per body.')
@reg
def regolith_gravel():
    T=3.0; mm=T/n; N=Noise(31); rng=np.random.default_rng(31)
    h=N.spec(n,n,2,20,3.2)*.0100+N.spec(n,n,14,120,2.6)*.0012
    C=craters(rng,60,5,40,1.3); C[:,3]*=mm*.42; h=stamp_craters(h.astype('f8'),C).astype('f4')
    nz=N.spec(n,n,14,260,1.6).astype('f8'); q=np.full((n,n),-1.); idm=np.zeros((n,n)); e=np.zeros((n,n))
    K=np.concatenate([scatter(rng,2600,1.8,6,1.6,asp=(.55,1),hr=(.45,.85),emb=(.15,.5)),scatter(rng,520,5,20,1.4,asp=(.55,1),hr=(.45,.8),emb=(.2,.55),id0=3000)])
    dens=N.spec(n,n,3,16,2); keep=rng.random(len(K))<ss(-1.3,1.3,dens[K[:,1].astype(int),K[:,0].astype(int)])*.9+.08; K=K[keep]
    K[:,5]*=mm; q=stamp_rocks(q,idm,e,K,nz,.22,0.).astype('f4'); q=np.maximum(q,0); rock=q>0
    big=wblur(q,7); base=wblur(h,4); h2=h+big*.45                            # soil banked against stones
    H=np.maximum(h2,base+q*(1+0)+nz.astype('f4')*.0005*rock); st=wblur((base+q>h2+.0010).astype('f4'),.55)
    clod,_,_,_=bumps(N,rng,3500,1.7,5,1.8,mm,(.3,.6),(.05,.5),density=.55); H=np.where(st>.5,H,H+wblur(clod,.7)*.8)
    H+=N.spec(n,n,110,480,.9)*.00020*(1-st)
    r=np.random.default_rng(3).random(8000)[idm.astype(int)%8000]; top=np.clip(normal(wblur(H,1.0),T)[...,2],0,1)
    soil=.46*(1+.02*N.spec(n,n,3,40,2)+.025*N.spec(n,n,80,500,.7)); s=(.60+.26*(r-.4))*(1+.05*nz.astype('f4')); dust=.40*ss(.86,1,top); s=s*(1-dust)+soil*dust
    a=soil*(1-st)+s*st; col=a[...,None]*np.array([1.02,1.0,.965],'f4')
    save('regolith_gravel',col,H,np.clip(.93-.07*st,.8,1),T,PROC,'Angular ejecta fragments half buried in powder; crater rims and slopes.')
@reg
def titan_pebbles():
    """Huygens DISR: rounded ice cobbles 3-15 cm on dark damp granular sediment, scour hollows around stones"""
    T=3.0; mm=T/n; N=Noise(41); rng=np.random.default_rng(44)
    h=N.spec(n,n,2,14,3.2)*.0075+N.spec(n,n,14,120,2.4)*.0011
    nz=N.spec(n,n,9,48,2.0).astype('f8'); q=np.full((n,n),-1.); idm=np.zeros((n,n)); e=np.zeros((n,n))
    g=ss(-1.6,.6,N.spec(n,n,2,7,1.5)); pts=[]
    R=np.sort(np.concatenate([rng.uniform(15,25,42),rng.uniform(8,15,130),rng.uniform(3.2,8,520)]))[::-1]
    for r in R:
        for _ in range(12):
            x,y=rng.random(2)*n
            if rng.random()>.15+.85*g[int(y),int(x)]: continue
            if all((min(abs(p[0]-x),n-abs(p[0]-x))**2+min(abs(p[1]-y),n-abs(p[1]-y))**2)>((p[2]+r)*.96)**2 for p in pts): pts.append((x,y,r)); break
    p=np.array(pts); m=len(p)
    K=np.stack([p[:,0],p[:,1],p[:,2],p[:,2]*rng.uniform(.66,.97,m),rng.random(m)*6.283,p[:,2]*rng.uniform(.62,.85,m)*mm,np.arange(m)+1,rng.uniform(.15,.50,m)],1)
    q=stamp_rocks(q,idm,e,K,nz,.30,1.).astype('f4'); q=np.maximum(q,0); rock=q>0
    sc=wblur(np.where(q>.012,1.,0).astype('f4'),12); h=h-.007*ss(.05,.9,sc); base=wblur(h,10)
    grit,_,_,_=bumps(N,rng,5200,1.5,3.6,1.8,mm,(.35,.65),(.1,.5),density=.75); h+=wblur(grit,.6)*.8+N.spec(n,n,130,500,.6)*.00022
    H=np.maximum(h,np.where(rock,base+q+.0007*N.spec(n,n,30,300,1.4),h)); st=wblur(((base+q>h+.0012)&rock).astype('f4'),.6)
    r=np.random.default_rng(5).random(4000)[idm.astype(int)%4000]; grain=N.spec(n,n,120,500,.4)
    soil=.27*(1+.035*N.spec(n,n,3,40,2)+.07*grain)*(1+.35*ss(.0,.003,grit)); s=(.43+.20*(r-.5))*(1+.06*N.spec(n,n,10,200,1.6))*(.93+.07*ss(.0,.5,e.astype('f4')))
    a=soil*(1-st)+s*st; col=a[...,None]*(np.array([1.08,.99,.84],'f4')*(1-st[...,None])+np.array([1.04,1.0,.92],'f4')*st[...,None])
    damp=ss(-.3,1.2,-N.spec(n,n,2,20,2)); rough=.74*st+(1-st)*(.64-.22*damp)+.03*grain
    save('titan_pebbles',col,H,np.clip(rough,.3,1),T,PROC,'Rounded water-ice cobbles, dark hydrocarbon sediment. Tint orange-tan; use very soft diffuse light only.')
def fine(N,amp,a=.00018): return N.spec(n,n,110,480,.9)*a*amp
def wpair(N,A,B): return [(N.spec(n,n,3,14,2.2)*A+N.spec(n,n,14,70,2.0)*B).astype('f8') for _ in range(2)]
@reg
def sulfur_plains():
    T=4.0; mm=T/n; N=Noise(51); rng=np.random.default_rng(51)
    f1,f2,i=worley(rng.random((60,2))*n,n,*wpair(N,24,2.6)); e=f2-f1; lvl=rng.random(60)[i]; gate=ss(-.5,.8,N.spec(n,n,2,9,2))
    slab=1-(1-ss(0,9,e))*gate; edge=np.exp(-(e/16)**2)*gate                      # thin crust plates, curled rims only in places
    h=N.spec(n,n,2,16,3.2)*.0130+N.spec(n,n,14,120,2.6)*.0014+(slab-1)*.010+lvl*.004*slab*gate+edge*slab*.005
    C=craters(rng,46,4,26,1.4); C[:,3]*=mm*.40; h=stamp_craters(h.astype('f8'),C).astype('f4')
    cl,_,_,_=bumps(N,rng,3800,1.7,8,1.7,mm,(.25,.55),(.1,.5),density=.05+.75*ss(-.4,1.4,N.spec(n,n,3,20,2))); h+=wblur(cl,.8)*.9+fine(N,1,.0002)
    lowf=N.spec(n,n,2,14,2.4); rel=np.clip((h-wblur(h,14))/.008,-1.5,1.5)
    fr=ss(-.6,2.4,N.spec(n,n,2,26,2.4)-.55*rel+.9*(1-slab))                    # SO2 frost, soft transitions, settles low
    y=np.array([.775,.715,.475],'f4'); g=np.array([.690,.655,.500],'f4'); white=np.array([.845,.840,.775],'f4'); org=np.array([.700,.545,.360],'f4')
    t=ss(-1.8,1.8,lowf)[...,None]; o=(ss(.6,2.8,N.spec(n,n,2,16,2.4))*.55)[...,None]
    c=y*t+g*(1-t); c=c*(1-o)+org*o; c=c*(1-.6*fr[...,None])+white*.6*fr[...,None]
    c=lin(c)*(1+.02*N.spec(n,n,60,500,.8)+.04*rel-.10*(1-slab))[...,None]
    save('sulfur_plains',c,h,np.clip(.82-.10*fr,.5,1),T,PROC,'Io: coloured set (pale sulfur, SO2 frost, orange allotropes) - tint near white, multiply by global map colour ratio. Thin crusted plates.',mean=.70)
@reg
def salt_hydrate():
    """hydrated salt crust: rough blister rims around soft polygons, cauliflower granules"""
    T=2.0; mm=T/n; N=Noise(61); rng=np.random.default_rng(61)
    f1,f2,i=worley(rng.random((34,2))*n,n,*wpair(N,24,4)); e=f2-f1; g=ss(-1.2,.9,N.spec(n,n,3,16,2)); ridge=np.exp(-(e/15)**2)*(.25+.75*g)
    gr,_,_,_=bumps(N,rng,9000,2.0,9,1.5,mm,(.35,.7),(.1,.5),density=np.clip(.10+1.1*ridge+.25*ss(.2,1.6,N.spec(n,n,3,24,2)),0,1),wob=.35)
    h=N.spec(n,n,2,14,3.2)*.0045+N.spec(n,n,14,120,2.4)*.0009+ridge*.0085*(1+.25*N.spec(n,n,20,120,1.6))+wblur(gr,.7)*1.15+fine(N,1,.00017)
    rel=np.clip((h-wblur(h,12))/.005,-1.5,1.5); br=(ss(-.6,2.6,N.spec(n,n,2,24,2.4)-.8*ridge-.4*rel)*.55)[...,None]
    c=np.array([.80,.80,.785],'f4')*(1-br)+np.array([.655,.585,.505],'f4')*br; c=lin(c)*(1+.05*rel+.015*N.spec(n,n,80,500,.7))[...,None]
    save('salt_hydrate',c,h,np.clip(.84-.10*ss(0,.004,gr),.5,1),T,PROC,'Hydrated salts along lineae (white efflorescence rims, irradiated brownish floor). Bright set.',mean=.74)
def cracks(N,rng,cells,A,B,width):
    f1,f2,i=worley(rng.random((cells,2))*n,n,*wpair(N,A,B)); e=f2-f1; return np.exp(-(e/width)**2),e,i
@reg
def ice_clean():
    T=3.0; N=Noise(71); rng=np.random.default_rng(71)
    f1,f2,i=worley(rng.random((420,2))*n,n,*wpair(N,14,4)); cup=wblur(np.clip(1-(f1/34)**2,0,1).astype('f4'),4)      # overlapping, soft sublimation scallops
    ln=lines(N,4,31,5,.7,1.2); ln2=lines(N,5,32,9,.5,.9)
    h=N.spec(n,n,2,10,3.4)*.0110-cup*.0055+N.spec(n,n,14,120,2.8)*.0005-ln*.0010
    fr=ss(-.6,2.6,N.spec(n,n,3,90,1.9)-.5*cup); h+=fr*fine(N,1,.00022)+fine(N,1,.00005)
    veil=np.maximum.reduce([np.roll(wblur(ln,1+t*.12),(int(t*.9),int(-t*.6)),(0,1))*(1-t/20)**1.4 for t in range(1,20)])
    a=.49+.050*fr+.008*N.spec(n,n,4,30,2)+.13*ln+.07*ln2+.055*veil+.012*cup
    b=np.clip(1-.8*fr-.5*ln-.3*veil,0,1)[...,None]; tint=np.array([.955,1.0,1.045],'f4')*b+np.array([1,1,1],'f4')*(1-b)
    save('ice_clean',a[...,None]*tint,h,np.clip(.26+.34*fr+.20*ln+.1*veil,.16,.9),T,PROC,'Bare hard ice with sublimation scallops, healed hairline fractures and thin frost.')
def lines(N,k,seed,wamp,wmin=.9,wmax=2.0,gate=True):
    """tileable long, nearly straight fracture planes; returns soft line mask"""
    r=np.random.default_rng(seed); o=np.zeros((n,n),'f4'); wx=N.spec(n,n,2,14,2.6)*wamp; wy=N.spec(n,n,2,14,2.6)*wamp; X=(xx+wx)/n; Y=(yy+wy)/n
    for _ in range(k):
        a,b=[(1,0),(0,1),(1,1),(1,-1),(2,1),(1,2),(2,-1),(1,-2),(3,1),(1,-3),(3,2),(2,-3)][r.integers(12)]; ph=r.random(); d=(X*a+Y*b+ph)%1; d=np.minimum(d,1-d)/np.hypot(a,b)*n
        al=(-Y*a+X*b); g=ss(-.3,.5,np.sin(2*np.pi*(al+r.random()))+.6*N.spec(n,n,2,6,2)) if gate else 1.; o=np.maximum(o,np.exp(-(d/r.uniform(wmin,wmax))**2)*g*r.uniform(.6,1))
    return o
@reg
def ice_fractured():
    T=4.0; N=Noise(81); rng=np.random.default_rng(83)
    c0,e0,i0=cracks(N,rng,17,5,1.0,5.5); c1,e1,i1=cracks(N,rng,110,3,.9,1.7)
    # plates: individual height and tilt (tileable: tilt realised through smooth periodic ramps)
    q=np.random.default_rng(1); lv=q.random(17)[i0]; ph=q.random(17)[i0]*6.283; ramp=np.sin(xx/n*6.283*2+ph)*np.cos(ph*3)+np.sin(yy/n*6.283*2+ph*2)*np.sin(ph*3)
    lv1=q.random(110)[i1]; ph1=q.random(110)[i1]*6.283; ramp1=np.sin(xx/n*6.283*5+ph1)*np.cos(ph1*3)+np.sin(yy/n*6.283*5+ph1*2)*np.sin(ph1*3)
    br=ss(.0,.9,N.spec(n,n,2,9,2)); slab=ss(0,7,e0); s1=ss(0,3.5,e1)*br                                  # broken-up zones
    ln=lines(N,6,8,4,.8,1.5)
    h=N.spec(n,n,2,10,3.2)*.009+slab*(lv*.050+ramp*.011)+s1*(lv1*.030+ramp1*.006)-c0*.030-c1*br*.012-ln*.0025
    h+=N.spec(n,n,14,120,2.8)*.0008+fine(N,1,.00008)
    deb,_,_,_=bumps(N,rng,1500,2.5,13,1.4,T/n,(.4,.75),(.1,.5),density=np.clip(.02+.7*np.exp(-e0/22)+.25*br*np.exp(-e1/8),0,1),wob=.25); h+=wblur(deb,.6)*.9     # ice rubble in the gaps
    fr=ss(-.4,2.0,N.spec(n,n,2,40,2.2)+.9*np.exp(-e0/14)+.5*(deb>0)); halo=np.exp(-e1/5)*br+.8*ln+.6*np.exp(-e0/18)
    a=.46+.09*(lv-.5)+.08*(lv1-.5)*br+.09*fr+.12*halo+.01*N.spec(n,n,60,500,.8)
    b=np.clip(1-.8*fr-.3*halo,0,1)[...,None]; tint=np.array([1,1,1],'f4')*(1-b)+np.array([.915,1.0,1.085],'f4')*b
    A=.35+.65*ao(h,T); save('ice_fractured',a[...,None]*tint,h,np.clip(.30+.42*fr+.12*halo,.2,.92),T,PROC,'Broken, tilted plates with ice rubble in open cracks: Europa chaos matrix, Enceladus sulcus walls.',AO=A)
@reg
def ice_rough_granular():
    T=1.0; N=Noise(91); rng=np.random.default_rng(91)
    h=N.spec(n,n,2,16,3)*.006
    for m,r,amp in ((700,24,.0045),(3000,12,.0024),(9000,7,.0013)):
        w=[(N.spec(n,n,10,120,1.8)*r*.25).astype('f8') for _ in range(2)]; f1,f2,i=worley(rng.random((m,2))*n,n,*w)
        k=np.random.default_rng(m).random(m)[i]; h+=np.sqrt(np.clip(1-(f1/(r*1.25))**2,0,1))*amp*(.35+.65*k)
    h+=N.spec(n,n,140,512,.6)*.00012
    rel=h-wblur(h,8); a=.5*(1+.10*np.clip(rel/.0025,-1.5,1.5)+.03*N.spec(n,n,3,30,2)+.03*N.spec(n,n,150,512,.3))
    save('ice_rough_granular',a[...,None]*np.array([.985,1,1.015],'f4'),h,np.clip(.80+.05*N.spec(n,n,100,500,.5),.6,1),T,PROC,'Sintered frost / firn grains, plume fallout. Add sparkle in shader.')
@reg
def snow_nitrogen():
    """Triton/Pluto N2 ice: smooth annealed glaze, shallow sublimation pits, wide hairline polygons"""
    T=5.0; N=Noise(101); rng=np.random.default_rng(101)
    w=wpair(N,16,5); f1,f2,i=worley(rng.random((420,2))*n,n,*w)
    f=ss(-.4,1.0,N.spec(n,n,2,10,2)); pit=wblur(np.clip(1-(f1/27)**2,0,1).astype('f4'),2.6); h=N.spec(n,n,2,14,3)*.020-pit*.016*f+N.spec(n,n,14,120,2.6)*.0014
    c1=lines(N,3,41,8,1.0,1.6); h-=c1*.004; h+=fine(N,1,.0002)
    rel=np.clip((h-wblur(h,20))/.01,-1.5,1.5); dst=ss(.0,1.8,N.spec(n,n,3,40,2.2)-.6*rel)
    a=.5*(1+.05*rel+.02*N.spec(n,n,100,500,.5)-.14*dst); pk=np.array([1.035,1.0,.965],'f4')*(1-dst[...,None])+np.array([1.06,.985,.92],'f4')*dst[...,None]
    save('snow_nitrogen',a[...,None]*pk,h,np.clip(.46+.22*dst+.08*rel,.3,.85),T,PROC,'Solid nitrogen/methane glaze with sublimation pits and faint pinkish tholin dust.',mean=.62)
@reg
def clear_deep_ice():
    """Black ice like Lake Baikal. albedo RGB = near surface white cracks/frost (over dark), extra parallax layers in clear_deep_ice_layers.webp"""
    T=6.0; N=Noise(111); rng=np.random.default_rng(112)
    L=[]
    for z,(k,cells) in enumerate(((4,7),(3,6),(3,5))):
        c,e,i=cracks(N,rng,cells,9,.8,1.1+.3*z); l=lines(N,k,20+z,7,.8,1.5+.3*z); m=ss(-.2,.9,N.spec(n,n,2,8,2)); q=np.maximum(l,c*m*.8)
        # fracture planes dip obliquely into the ice: one-sided milky veil fading away from the trace, with conchoidal striping
        d=(3+z,5-2*z); veil=np.maximum.reduce([np.roll(wblur(q,.8+t*.10),(int(d[0]*t*.55),int(d[1]*t*.55)),(0,1))*(1-t/22)**1.5 for t in range(1,22)]); fl=ss(-.6,1.6,N.spec(n,n,3,120,1.9))
        L.append(np.clip(q*.95+veil*fl*.42,0,1))
    # methane/bubble strings: stacked flat discs, each layer shifted slightly
    bub=np.zeros((3,n,n),'f4'); B=[]
    for s in range(11):                                       # a few vents, each a vertical stack of flat discs
        vx,vy=rng.random(2)*n
        for t in range(rng.integers(2,6)):
            x,y=vx+rng.normal()*34,vy+rng.normal()*34; r0=rng.uniform(2.5,11)
            for z in range(3): B.append((x+rng.normal()*2,y+rng.normal()*2,r0*rng.uniform(.6,1.15),z))
    for x,y,r,z in B:
        R=int(r)+4; j,i=np.mgrid[-R:R+1,-R:R+1]; d=np.hypot(i*1.0,j*1.1)/r; v=np.where(d<1,.42+.5*d**6,np.exp(-(d-1)*r*1.1)*.75)
        jj=(int(y)+j)%n; ii=(int(x)+i)%n; bub[z][jj,ii]=np.maximum(bub[z][jj,ii],v.astype('f4')*(.95-.12*z))
    small=[ss(3.1,3.9,N.spec(n,n,120,400,.2)) for _ in range(3)]
    lay=[np.clip(np.maximum(L[z],np.maximum(bub[z],small[z]*.6)),0,1) for z in range(3)]
    dep=ss(-1.6,1.6,N.spec(n,n,2,12,2.4))
    webp(O+'clear_deep_ice_layers.webp',to8(np.stack(lay,-1),4),90)
    fr=wblur(ss(1.1,4.2,N.spec(n,n,2,120,1.7)),1.6); surf=np.clip(L[0]*.8+fr*.45,0,1)
    h=N.spec(n,n,2,10,3)*.006+N.spec(n,n,8,40,2.4)*.0012-L[0]**2*.0012+fr*.0008*N.spec(n,n,60,400,1)
    base=np.array([.030,.085,.105],'f4')*(1-.5*dep[...,None])+np.array([.012,.035,.055],'f4')*.5*dep[...,None]
    c=base*(1-surf[...,None])+np.array([.74,.83,.86],'f4')*surf[...,None]
    N0=normal(h,T); A=np.ones_like(h); lo,hi=np.percentile(h,[.05,99.95])
    webp(O+'clear_deep_ice_albedo.webp',to8(srgb(c)),90); webp(O+'clear_deep_ice_normal.webp',to8(N0*.5+.5,1),92)
    rough=np.clip(.07+.35*fr+.30*L[0]**2,.05,.8); webp(O+'clear_deep_ice_orm.webp',to8(np.stack([A,rough,np.clip((h-lo)/(hi-lo),0,1)],-1),2),88)
    man['sets']['clear_deep_ice']=dict(tileMeters=T,heightRangeMeters=round(float(hi-lo),4),albedoMeanLinear=round(float(c.mean()),4),roughnessMean=round(float(rough.mean()),3),source=PROC,
        layers='clear_deep_ice_layers.webp: linear, R/G/B = white crack+bubble scatter at depth 0.05 / 0.35 / 1.1 m; sample each with view-parallax offset uv -= viewDirTS.xy/viewDirTS.z*depth/ior(1.31)/tileMeters and attenuate by exp(-depth*[1.6,0.35,0.22])',
        note='Absolute colours (dark, do not normalise). ior 1.31, F0 0.018.')
    # preview: parallax composite, tilted
    def comp(ox):
        o=c*0+np.array([.006,.022,.034],'f4')
        for z,dp in ((2,1.1),(1,.35),(0,.05)):
            s=np.roll(lay[z],(int(ox*dp*60),int(ox*dp*36)),(0,1))[...,None]; att=np.exp(-dp*np.array([1.6,.35,.22]))*np.array([.80,.88,.92]); o=o*(1-s*.85)+att*s*.62
        return o*(1-fr[...,None]*.5)+np.array([.75,.8,.82])*fr[...,None]*.4
    a=(srgb(np.clip(comp(1.),0,1))*255).astype('u1'); show(S+'/look/sf_clear_deep_ice.jpg',np.hstack([cv2.resize(np.tile(a,(3,3,1)),(900,900),interpolation=cv2.INTER_AREA),cv2.resize(a,(900,900),interpolation=cv2.INTER_AREA)]))
# ---------- photogrammetry based
def scan(i): 
    c=lin(acg(i,'Color')); N=acg(i,'NormalGL')*2-1; N/=np.linalg.norm(N,axis=-1,keepdims=True); return c,N,acg(i,'Roughness',1),acg(i,'Displacement',1),acg(i,'AmbientOcclusion',1)
def neutral(c,keep,flat=True):
    L=c@np.array([.2126,.7152,.0722],'f4'); 
    if flat: L=L/np.maximum(wblur(L,90),1e-3)*L.mean()
    q=c/np.maximum(c.mean((0,1)),1e-3); g=q@np.array([.2126,.7152,.0722],'f4'); return L[...,None]*(1+(q/np.maximum(g[...,None],1e-3)-1)*keep)
def acgsrc(i): return f'ambientCG {i} (CC0) https://ambientcg.com/view?id={i}'
@reg
def basalt_rock():
    c,N,R,D,A=scan('Rock050'); s=c.max(-1)-c.min(-1); y=ss(.02,.09,wblur(((c[...,0]+c[...,1])/2-c[...,2]).astype('f4'),1.5)-.012); L=neutral(c,.0); L=L*(1-y[...,None])+np.median(L)*y[...,None]
    N[...,:2]*=1.25; N/=np.linalg.norm(N,axis=-1,keepdims=True); ns=Noise(3); ves=ss(2.0,2.8,ns.spec(n,n,60,220,.6)); L=L*(1-.35*ves[...,None])
    save('basalt_rock',L*(1+.10*ns.spec(n,n,2,12,2))[...,None],D*.12,np.clip(R*.55+.42,0,1),2.0,acgsrc('Rock050'),'Dense dark basalt / boulders. Lichen removed, desaturated.',N=N,AO=A*(1-.4*ves))
@reg
def layered_sandstone():
    c,N,R,D,A=scan('Rock061'); L=neutral(c,.55); ns=Noise(5)
    st=ns.spec(n,1,4,90,1.0).repeat(n,1); st=warp(st,0*xx,ns.spec(n,n,2,24,2.6)*9); L=L*(1+.10*st)[...,None]; tone=np.array([1.04,1.,.93])**(st[...,None]*.9); L=L*tone
    h=D*.20+st*.004; d=2.5/n; gy=(np.roll(st,-1,0)-np.roll(st,1,0))*.0045/(2*d); N[...,1]+=gy*.8; N/=np.linalg.norm(N,axis=-1,keepdims=True)
    save('layered_sandstone',L,h,np.clip(R*.35+.62,0,1),2.5,acgsrc('Rock061'),'Mars canyon wall: v = vertical, strata horizontal in texture (map v to world up / triplanar side).',N=N,AO=A)
@reg
def mars_sand_ripples():
    c,N,R,D,A=scan('Ground055S'); ns=Noise(7); L=neutral(c,.3); h=wblur(D,1); rel=np.clip((h-wblur(h,25))/.15,-1,1)
    L=np.ones((n,n,1),'f4')*.4*(1-.09*rel+.02*ns.spec(n,n,100,500,.5)+.04*ns.spec(n,n,2,16,2))[...,None]*np.array([1,1,1],'f4')
    q=np.abs(wblur(N[...,0],1)); dv=D-wblur(D,9); bad=((q>np.percentile(q,98.6))|(dv>np.percentile(dv,99.3))|(dv<np.percentile(dv,.7))).astype('f4'); bad=np.clip(wblur(bad,3.0)*2.6,0,1)[...,None]; N=N*(1-bad)+np.dstack([wblur(N[...,k],7) for k in range(3)])*bad; A=A*(1-bad[...,0])+wblur(A,8)*bad[...,0]; D=D*(1-bad[...,0])+wblur(D,8)*bad[...,0]
    N[...,:2]*=1.15; N/=np.linalg.norm(N,axis=-1,keepdims=True)
    save('mars_sand_ripples',L,D*.035,np.clip(.9+.03*rel,0,1),2.4,acgsrc('Ground055S'),'Wind ripples, crests along u. Coarse grains on crests slightly darker.',N=N,AO=np.clip(.55+.45*A,0,1))
@reg
def mars_gravel_pavement():
    c,N,R,D,A=scan('Ground022'); L=neutral(c,.12); g=L.mean(-1); L=np.clip(L/g.mean(),0,1.9)**.85*g.mean()
    save('mars_gravel_pavement',L,D*.06,np.clip(R*.4+.55,0,1),2.0,acgsrc('Ground022'),'Angular ventifact clasts set in fine dust.',N=N,AO=A)
for k,f in sets.items():
    if sel and k not in sel: continue
    f(); json.dump(man,open(man_f,'w'),indent=1,ensure_ascii=False)
