"""Ring systems. Saturn: Cassini UVIS HSP normal optical depth (PDS COUVIS_8001, 10 km) + Cassini ISS natural colour radial scan PIA08389.
usage: 35_rings.py <scratch> <project>"""
import sys, json, glob, os, numpy as np, cv2, tifffile
from common import *
S,P=sys.argv[1:3]; B=P+'/public/assets/bodies/'
r0,r1,N=66900.,140600.,4096; r=r0+(np.arange(N)+.5)*(r1-r0)/N
prof=[]
for f in sorted(glob.glob(S+'/dl/UVIS_HSP_*.tab')):
    d=np.genfromtxt(f,delimiter=','); m=np.isfinite(d[:,4]); R,t=d[m,0],np.minimum(d[m,4],6)
    k=max(1,int((r1-r0)/N/10)); T=np.exp(-np.clip(t,-.02,6))
    q=np.interp(r,R,np.convolve(T,np.ones(k)/k,'same'),left=np.nan,right=np.nan); prof.append(q); print(os.path.basename(f),R.min(),R.max())
prof=np.array(prof); T=np.nanmedian(prof,0)
T=np.where(np.isfinite(T),T,1.)
# D ring (74,658 km inwards): tau ~1e-4..1e-3 with D68/D72/D73 ringlets; below UVIS noise -> analytic (Hedman et al. 2007)
D=2e-4+9e-4*np.clip((r-69000)/5500,0,1)+1.0e-3*np.exp(-((r-67640)/40)**2)+1.2e-3*np.exp(-((r-71700)/60)**2)+2e-3*np.exp(-((r-73200)/300)**2)
T=np.where(r<74480,np.exp(-D),T)
gap=lambda a,b:(r>a)&(r<b)
T=np.where(gap(136775,139900)|(r>140460),1.,T)
F=.12*np.exp(-((r-140180)/22)**2)+.012*np.exp(-((r-140180)/180)**2); T=np.where(r>139900,np.exp(-F),T)
T=np.clip(T,0.0025,1); tau=-np.log(T); tau[tau<1e-5]=0
# --- colour scans. Lit side: PIA11142 (apex row of the arcs), unlit side: PIA08389. Radius from landmark edges.
RL=np.array([74660,77870,87500,91975,117570,119990,133589,136770,140180.])  # 119990 = Laplace gap
def scan(c,px):
    L=cv2.GaussianBlur(c.mean(1)[None].astype('f4'),(0,0),4)[0]; g=np.abs(np.gradient(L)); M=len(L); X=[]
    for i,p in enumerate(px):
        k=int(p/1800*M); w=int(M*.006)
        if i in (1,2,6): j=k-w+int(np.argmin(L[k-w:k+w]))           # gaps: darkest sample
        elif i==8: j=k-w+int(np.argmax(L[k-w:k+w]))                 # F ring core
        else: j=k-w+int(np.argmax(g[k-w:k+w]))                      # edges
        X.append(j)
    print('landmarks px',X,'km/px',np.round(np.diff(RL)/np.diff(X),2))
    x=np.interp(r,RL,X); lo=r<RL[0]; x[lo]=X[0]-(RL[0]-r[lo])/6; k=5
    cs=np.stack([np.convolve(c[:,i],np.ones(k)/k,'same') for i in range(3)],1)
    return np.stack([np.interp(x,np.arange(M),cs[:,i],left=0) for i in range(3)],1)
a=tifffile.imread(S+'/dl/PIA11142.tif').astype('f4')/255; mid=np.median(a[700:740],0)
C=scan(lin(mid),[167,250,491,570,1203,1257,1570,1641,1727])
U=scan(lin(np.median(tifffile.imread(S+'/dl/PIA08389.tif').astype('f4')/255,0)),[72,155,397,512,1158,1218,1560,1642,1733])
open_=1-np.exp(-2.6*tau)
alb=C.mean(1)/np.maximum(open_,.08)
w=np.clip((C.mean(1)-.010)/.03,0,1)[:,None]
chroma=C/np.maximum(C.mean(1,keepdims=True),1e-3); cg=np.array([1.12,1.0,.88]); chroma=chroma*w+cg*(1-w)
chroma=cv2.GaussianBlur(chroma.astype('f4'),(1,0+9),3)
ok=(tau>.03)&(r>74660)&(r<136770)&(C.mean(1)>.008)
la=np.interp(r,r[ok],alb[ok]); la=cv2.GaussianBlur(la[:,None].astype('f4'),(1,5),1.2)[:,0]
la=np.where(r<74660,.16,la); la=np.where(r>136800,.45,la)
la=la/np.percentile(la[(r>105000)&(r<117000)],90)*.66      # B ring I/F ~0.6 near zero phase
la=np.clip(la,.05,.72); rgb=np.clip(la[:,None]*chroma,0,1)
op=1-np.exp(-tau)
U=np.where(((r>74660)&(r<136770))[:,None],U,0); U=U+(np.where((r>139900)&(r<140460),op,0)*1.5)[:,None]*cg
webpu=np.round(srgb(np.clip(U,0,1))*255).astype('u1'); os.makedirs(B+'saturn',exist_ok=True)
cv2.imwrite(B+'saturn/rings_unlit.png',webpu[None][...,::-1],[cv2.IMWRITE_PNG_COMPRESSION,9])
o=np.concatenate([srgb(rgb),op[:,None]],1); o8=np.round(o*255).astype('u1')
os.makedirs(B+'saturn',exist_ok=True)
cv2.imwrite(B+'saturn/rings.png',o8[None][...,[2,1,0,3]],[cv2.IMWRITE_PNG_COMPRESSION,9])
tau.astype('<f4').tofile(B+'saturn/rings_tau.f32.bin')
seg={}
for n,a,b in [('D',66900,74490),('C',74660,91975),('B',91975,117570),('Cassini division',117570,122340),('A',122340,136770),('F',140080,140280)]:
    m=gap(a,b); seg[n]=round(float(np.median(tau[m])),4); print(n,'median tau',seg[n],'albedo',rgb[m].mean(0).round(3))
json.dump(dict(innerKm=r0,outerKm=r1,samples=N,medianTau=seg),open(S+'/out/rings.json','w'),default=float)
# preview: scan, tau, tilted view with globe shadowless
v=np.repeat((srgb(rgb*op[:,None])*255).astype('u1')[None],120,0); v2=np.repeat((op*255).astype('u1')[None,:,None],120,0).repeat(3,2)
v3=np.repeat((srgb(rgb)*255).astype('u1')[None],120,0)
y,x=np.mgrid[0:700,0:1600].astype('f4'); x=(x-800)*2*141000/1600; y=(y-350)*2*141000/1600/.42; q=np.sqrt(x*x+y*y)
i=((q-r0)/(r1-r0)*N); ok=(i>=0)&(i<N); im=np.zeros((700,1600,3)); im[ok]=(rgb*op[:,None])[i[ok].astype(int)]
show(S+'/look/rings.jpg',np.vstack([cv2.resize(np.vstack([v,v3,v2]),(1600,360),interpolation=cv2.INTER_AREA),cv2.resize(webpu[None].repeat(80,0),(1600,80),interpolation=cv2.INTER_AREA),(np.clip(srgb(im*1.2),0,1)*255).astype('u1')]))
