"""Tileable materials: painted metal, navy quilt (own weave + stitching), blanket + canvas (ambientCG CC0), window dirt.
usage: tiles.py <work> <dl>"""
import sys,numpy as np
from PIL import Image,ImageDraw,ImageFilter
from scipy.ndimage import gaussian_filter,distance_transform_edt
sys.path.insert(0,__import__('os').path.dirname(__file__))
W,DL=sys.argv[1:3]
def fbm(n,lo,oct=6,seed=0,g=.55):
    r=np.random.default_rng(seed); f=np.fft.fftfreq(n)*n; k=np.hypot(*np.meshgrid(f,f)); s=np.fft.fft2(r.standard_normal((n,n))); a=np.where(k>0,1/np.maximum(k,lo)**(1.6),0); o=np.fft.ifft2(s*a).real; return ((o-o.mean())/o.std()).astype(np.float32)
def sav(a,n): Image.fromarray(np.clip(a,0,255).astype(np.uint8)).save(f'{W}/{n}.png',compress_level=1)
def nmap(h,s): gx=(np.roll(h,-1,1)-np.roll(h,1,1))*s/2; gy=(np.roll(h,-1,0)-np.roll(h,1,0))*s/2; n=np.dstack([-gx,gy,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True); return (n*.5+.5)*255
def orm(r,m): return np.dstack([np.full_like(r,255),np.clip(r,.05,1)*255,np.clip(m,0,1)*255])
rng=np.random.default_rng(9)
# ---- painted metal 2048 = 1 m
N=2048; a=fbm(N,4,seed=1); b=fbm(N,40,seed=2); c=fbm(N,300,seed=3); gr=rng.standard_normal((N,N)).astype(np.float32)
def wraplines(k,ln,seed,wd=1,ang=None):
    im=Image.new('L',(N,N)); d=ImageDraw.Draw(im); r=np.random.default_rng(seed)
    for _ in range(k):
        x,y=r.random(2)*N; t=r.uniform(0,3.14) if ang is None else r.normal(ang,.25); l=r.exponential(ln)+8; v=int(r.integers(40,255))
        for ox in (-N,0,N):
            for oy in (-N,0,N): d.line([x+ox,y+oy,x+ox+np.cos(t)*l,y+oy+np.sin(t)*l],fill=v,width=wd)
    return np.asarray(im,np.float32)/255
s1=wraplines(900,60,1); s2=wraplines(60,170,2); sm=gaussian_filter(wraplines(70,120,3,14),7,mode='wrap')
chip=(b*.6+c*.55+a*.2); ch=np.clip((chip-2.75)*3,0,1); rim=np.clip((chip-2.55)*3,0,1)
base=np.full((N,N),233,np.float32)+a*1.6+b*1.5+c*1.3+gr*1.6-np.clip(sm*14,0,18)-np.clip(b-1.3,0,2)*7+s1*8-s2*22
base=base*(1-ch)+118*ch; col=np.dstack([base*1.0,base*.997,base*(.985-.02*np.clip(a-.5,0,1))]); peel=gaussian_filter(gr,2.2,mode='wrap'); peel/=peel.std()
sav(col,'paint_base'); sav(orm(.56+a*.045+b*.03-s1*.08+sm*.12-ch*.2,ch*.9),'paint_orm'); sav(nmap(peel*.10+b*.05-ch*1.2-s2*.6,1.0),'paint_normal')
# ---- navy quilt 1024 = 1/2.2 m, 10 x 6 diamonds
n=1024; yy,xx=np.mgrid[0:n,0:n]/n; u=(xx*9+yy*6); v=(xx*9-yy*6); du=abs(u-np.round(u)); dv=abs(v-np.round(v)); q=np.hypot(9,6); d=np.minimum(du,dv)/q*n   # px distance to seam
puff=(np.sin(np.pi*(u%1))*np.sin(np.pi*(v%1)))**.55; wv=np.sin(xx*2*np.pi*170)*np.sin(yy*2*np.pi*170); tw=np.sin((xx+yy)*2*np.pi*256); f=fbm(n,3,seed=5); f2=fbm(n,30,seed=6)
def stitch(w,o): return (np.minimum(np.where(w is du,0,9e9),9e9))
al=np.where(du<dv,v,u); near=d<1.25; st=near&((al*q/2/1*1.15%1)<.62)
B=np.array([29,38,62],np.float32)[None,None]*(1+.03*f+.03*f2+.12*wv*.5)[...,None]*(.55+.45*np.clip(d/16,0,1))[...,None]*(.86+.22*puff)[...,None]; B+=np.clip(f2-1.2,0,2)[...,None]*7; B=np.where(st[...,None],np.array([104,112,130])*(1+.05*f2)[...,None],B)
h=puff*13+f2*.35*puff+wv*.22-np.exp(-(d/3)**2)*2.2+st*1.1+np.sin(al*2*np.pi*2.5+f*2)*np.exp(-(d/22)**2)*.8
sav(B,'quilt_base'); sav(orm(np.full((n,n),.86)+f*.04,np.zeros((n,n))),'quilt_orm'); sav(nmap(h.astype(np.float32),1.0),'quilt_normal')
# ---- ambientCG: insulation blanket + canvas
for nme,src,g in (('blanket','Fabric048',1.0),('canvas','Fabric030',1.0)):
    P=f'{DL}/{src}/{src}_1K-JPG_'; im=np.asarray(Image.open(P+'Color.jpg').convert('RGB'),np.float32); im=im/np.percentile(im,96)*243; r=np.asarray(Image.open(P+'Roughness.jpg').convert('L'),np.float32)/255
    if nme=='canvas': im=im.mean(2,keepdims=True)*np.ones(3)
    sav(im,nme+'_base'); sav(orm(np.clip(r,.55,1),np.zeros_like(r)),nme+'_orm'); Image.open(P+'NormalGL.jpg').convert('RGB').save(f'{W}/{nme}_normal.png',compress_level=1)
# ---- window: alpha = haze, smears, fingerprints, scratches, droplets of condensation at one edge
L=lambda s:np.asarray(Image.open(f'{DL}/{s}/{s}_1K-JPG_Opacity.jpg').convert('L'),np.float32)/255
n=1024; f=fbm(n,2,seed=11); f2=fbm(n,8,seed=12); si=L('SurfaceImperfections001'); s3=L('SurfaceImperfections003'); fp=L('Fingerprints002'); sc=L('Scratches002'); dr=L('SurfaceImperfections007')
A_=.010+.030*si*np.clip(.5+f*.5,0,1)+.05*fp*np.clip(f2-1.0,0,1)+.13*sc**1.5*np.clip(.35+f*.35,0,1)+.20*dr*np.clip(-f2*.8-.6,0,1)+.012*np.clip(f,0,2)
rgba=np.dstack([np.full((n,n),246.),np.full((n,n),247.),np.full((n,n),245.),np.clip(A_,0,.35)*255]).astype(np.uint8); Image.fromarray(rgba,'RGBA').save(W+'/glass_base.png'); print('tiles ok')
