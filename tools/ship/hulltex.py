"""Paints the hull atlas (4096²): TPS tiles, blankets, radiators, stencils, wear. usage: hulltex.py <work> <fontdir> [ao.npy]
Runs four sub-processes (lo, up, planar, final) so that peak memory stays below ~2 GB.
internal arrays: row = v (glTF uv), col = u"""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from hull import *
from kin import *
from PIL import Image,ImageDraw,ImageFont
from scipy.ndimage import gaussian_filter,gaussian_filter1d,map_coordinates
W,FD=sys.argv[1:3]; STAGE=os.environ.get('STAGE')
if not STAGE:
    import subprocess,time
    for st in os.environ.get('STAGES','lo,up,planar,final').split(','):
        for k in range(8):
            r=subprocess.run([sys.executable,'-W','ignore']+sys.argv,env={**os.environ,'STAGE':st}); print(st,'exit',r.returncode,flush=True)
            if r.returncode==0: break
            time.sleep(15)
        else: sys.exit(1)
    sys.exit(0)
N=int(os.environ.get('RES',ATLAS)); SC=N/AM; PX=1/SC; F32=np.float32
_surf=surf
def surf(ch,u,z):
    u=np.asarray(u); z=np.asarray(z)
    if u.ndim<2: return _surf(ch,u,z)
    o=np.empty(u.shape+(3,),np.float32)
    for i in range(0,len(u),128): o[i:i+128]=_surf(ch,u[i:i+128],z[i:i+128])
    return o
rng=np.random.default_rng(2080)
F16=np.float16; 
if STAGE=='final': base=np.full((N,N,3),.30,F16); H=np.zeros((N,N),F32); R=np.full((N,N),.8,F16); MT=np.zeros((N,N),F16); TN=np.zeros((N,N,2),F16)   # TN: per tile tilt
def lin(*c): c=np.array(c,float)/255; return np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4).astype(F32)
def h2(a,b,s=0):          # hash of integer grids -> [0,1)
    a=a.astype(np.int64)&0xffffffff; b=b.astype(np.int64)&0xffffffff
    x=(a*374761393+b*668265263+s*982451653)&0xffffffff; x=((x^(x>>13))*1274126177)&0xffffffff; x^=x>>16; return (x&0xffffff).astype(F32)/0x1000000
BND=None      # (full height, y offset) while a chart is painted in bands
def noise(sh,cell,s=0,oc=1):
    """smooth value noise, cell (cy,cx) in px; consistent across bands"""
    r=np.random.default_rng(s); out=np.zeros(sh,F32); a=1;t=0; fh,yo=BND or (sh[0],0)
    for o in range(oc):
        cy,cx=max(1.01,cell[0]/2**o),max(1.01,cell[1]/2**o); g=Image.fromarray(r.random((int(fh/cy)+4,int(sh[1]/cx)+4)).astype(F32))
        out+=a*np.asarray(g.resize((sh[1],sh[0]),Image.BICUBIC,box=(0,yo/cy,sh[1]/cx,(yo+sh[0])/cy))); t+=a; a*=.55
    return out/t
sm=lambda x,a,b: np.clip((x-a)/(b-a),0,1)**2*(3-2*np.clip((x-a)/(b-a),0,1))
def mixc(c,col,a): return c*(1-a[...,None])+np.asarray(col,F32)*a[...,None]
BLK=lin(47,48,52); WHT=lin(214,212,206); 
def grid(a,b,ta,tb,seed=0,jit=.0):
    """brick grid: rows along a, staggered in b -> ids, centre coords, distance to edge (m)"""
    ia=np.floor(a/ta); off=.5*(ia%2)+jit*(h2(ia,ia*0,seed)-.5); q=b/tb+off; ib=np.floor(q)
    ca=(ia+.5)*ta; cb=(ib+.5-off)*tb; da=ta/2-abs(a-ca); db=tb/2-abs(b-cb)
    return ia,ib,ca,cb,np.minimum(da,db),(a-ca)/ta,(b-cb)/tb
class C:                    # working canvas of one chart
    def __init__(s,sh): s.b=np.zeros(sh+(3,),F32); s.h=np.zeros(sh,F32); s.r=np.full(sh,.8,F32); s.m=np.zeros(sh,F32); s.t=np.zeros(sh+(2,),F32)
def tiles(c,mask,g,col,seed,gap=.0026,depth=.0045,var=.16,rough=.72,dots=True,fresh=.018,axes='ab'):
    ia,ib,ca,cb,d,fa,fb=g; r1=h2(ia,ib,seed); r2=h2(ia,ib,seed+1); r3=h2(ia,ib,seed+2); r4=h2(ia,ib,seed+3)
    tone=1+var*(r1-.5)*2; tone=np.where(r2<fresh,.45 if col[0]<.2 else .82,tone); tone=np.where((r2>1-fresh*.8),1.45 if col[0]<.2 else 1.04,tone)
    e=sm(d,gap*.6,gap*1.5); wear=np.exp(-np.maximum(d-gap,0)/.006)*(.35+.65*r3)      # edge wear
    b=np.asarray(col,F32)*tone[...,None]*(1+np.stack([(r3-.5)*.05,r3*0,(r4-.5)*.06],-1))
    if col[0]<.2: b=b*(1+wear[...,None]*.55)
    else: b=b*(1-wear[...,None]*.22)
    b=b*e[...,None]+np.asarray(lin(24,23,22) if col[0]<.2 else lin(82,78,72),F32)*(1-e[...,None])
    if dots:
        q=np.hypot((fa-.0)*.165-(r1-.5)*.012,(fb)*.165); dt=(1-sm(q,.0035,.0065))*(r4>.60)*(.08+.30*r3)
        tx=((abs(fa-.22)<.05)&(abs(fb-(r3-.5)*.4)<.13)&(r1>.45)); nz=h2(np.floor(fa*60),np.floor(fb*70),seed+9)>.5
        b=mixc(b,lin(190,188,180) if col[0]<.2 else lin(120,118,112),dt); b=mixc(b,lin(165,163,158) if col[0]<.2 else lin(120,116,110),(tx&nz)*.13)
    k=mask
    c.b[k]=b[k]; c.h[k]=(-(1-sm(d,0,gap*1.8))*depth+(r2-.5)*.0010+np.minimum(d,.012)*.10)[k]; c.r[k]=(rough+(r3-.5)*.16+(1-e)*.2)[k]; c.m[k]=0
    c.t[k]=(np.stack([(r1-.5),(r4-.5)],-1)*.020)[k]
def blanket(c,mask,a,b_,seed,ta=.95,tb=.72,col=WHT,q=.030):
    g=grid(a,b_,ta,tb,seed,.7); ia,ib,ca,cb,d,fa,fb=g; r1,r2,r3=h2(ia,ib,seed),h2(ia,ib,seed+1),h2(ia,ib,seed+2)
    pa,pb=(a/q)%1-.5,(b_/q)%1-.5; pil=np.cos(np.pi*pa)*np.cos(np.pi*pb); st=np.minimum(.5-abs(pa),.5-abs(pb))*q
    tone=1-(r1**2)*.24+.04; b=np.asarray(col,F32)*tone[...,None]*(1+np.stack([(r2-.4)*.05,r2*0,-(r2-.35)*.13],-1)); b=b*(1-.16*(1-sm(st,0,.0045)))[...,None]
    e=sm(d,.002,.007); b=b*(.35+.65*e)[...,None]; hem=(d<.022)&(d>.006); b=np.where(hem[...,None],b*.95,b)
    k=mask; c.b[k]=b[k]; c.h[k]=(np.sqrt(np.clip(pil,0,1))*.0030*sm(d,.012,.03)+np.minimum(d,.05)*.11-(1-e)*.005)[k]; c.r[k]=(.86+(r3-.5)*.08)[k]; c.m[k]=0; c.t[k]=0
def panel(c,mask,d,col,rough=.5,metal=0.,fast=None,gap=.003):
    """painted metal panel; d distance to its edge, fast=(coordinate along edge) for fasteners"""
    e=sm(d,gap*.4,gap*1.3); b=np.asarray(col,F32)*(1-.10*np.exp(-np.maximum(d-gap,0)/.02))[...,None]; b=b*(.18+.82*e)[...,None]
    h=-(1-e)*.004
    if fast is not None:
        for f in fast:
            q=np.hypot(d-.022,(f/.075%1-.5)*.075); s=1-sm(q,.0045,.0068); b=b*(1-.45*s)[...,None]; h=h-s*.0012
    k=mask; c.b[k]=b[k]; c.h[k]=h[k]; c.r[k]=rough; c.m[k]=metal; c.t[k]=0
def rect_d(a,b_,a0,a1,b0,b1): return np.minimum(np.minimum(a-a0,a1-a),np.minimum(b_-b0,b1-b_))     # >0 inside
def font(sz,f='BarlowCondensed-SemiBold.ttf'): return ImageFont.truetype(f'{FD}/{f}',sz)
def text(t,f='BarlowCondensed-SemiBold.ttf',sz=200,sp=0):
    F=font(sz,f); im=Image.new('L',(int(F.getlength(t)+sp*len(t))+40,int(sz*1.3))); d=ImageDraw.Draw(im); x=20
    for ch in t: d.text((x,0),ch,255,font=F); x+=F.getlength(ch)+sp
    a=np.asarray(im,F32)/255; ys,xs=np.where(a>.1); return a[ys.min():ys.max()+1,xs.min():xs.max()+1]
def put(c,U,V,side,img,v0,u0,hgt,col,alpha=.92,wear=None,rough=.6,flipx=False):
    """decal on the 'up' chart sides: v0 centre along the hull, u0 centre |u|, cap height hgt (m)"""
    ih,iw=img.shape; s=hgt/ih; x=((V-v0) if side<0 else (v0-V))/s+iw/2; y=(abs(U)-u0)/s+ih/2
    if flipx: x=iw-x
    k=(x>0)&(x<iw-1)&(y>0)&(y<ih-1)&(np.sign(U)==side)
    if not k.any(): return
    im=gaussian_filter(img,max(.01,.45/(s*SC))) if s*SC<1 else img
    a=map_coordinates(im,[y[k],x[k]],order=1)*alpha
    if wear is not None: a=a*wear[k]
    c.b[k]=c.b[k]*(1-a[:,None])+np.asarray(col,F32)*a[:,None]; c.r[k]=c.r[k]*(1-a)+rough*a
def hazard(w,h,n):         # warning stripes
    y,x=np.mgrid[0:h,0:w]; return (((x+y)/n)%2<1).astype(F32)
def wearfx(c,U,V,z,dark,seed,streaks=(),gaps=True):
    """flow streaks along +v, stains, pits. dark: mask float of black tiles"""
    sh=U.shape
    s1=noise(sh,(170,5),seed,3); s2=noise(sh,(500,22),seed+1,3); s3=noise(sh,(60,60),seed+2,4); s4=noise(sh,(420,420),seed+3,3)
    a=sm(s1*.55+s2*.45,.52,.80)*sm(s4,.30,.65)
    lt=a*dark; c.b[:]=mixc(c.b,lin(150,148,145),lt*.30)                     # pale ablation streaks on black
    c.b*=(1+(s3-.5)*.34*dark+(s2-.5)*.25*dark)[...,None]
    dk=sm(s1*.5+s2*.5,.56,.84)*(1-dark); c.b[:]=mixc(c.b,lin(120,108,94),dk*.50)
    c.b*=(1-(1-dark)*sm(s3*.5+s4*.5,.48,.74)*.26)[...,None]
    c.r+=lt*.08+(s3-.5)*.12
    for (u0,v0,w,l,st,col) in streaks:
        dv=V-v0; du=(U-u0)/(w*(1+np.maximum(dv,0)/l*.8)); m=np.exp(-du*du*2)*np.where(dv>0,np.exp(-dv/l),np.exp(-(dv/(w*.8))**2)); m=m*st*(.45+.9*s1); c.b[:]=mixc(c.b,col,np.clip(m,0,.92))
    # micrometeorite pits
    fh,yo=BND or (sh[0],0); n=int(fh*sh[1]/SC**2*2.2); r=np.random.default_rng(seed+5); yy=r.integers(3,fh-3,n)-yo; xx=r.integers(3,sh[1]-3,n); rr=r.random(n)**3*1.7+.55
    for y,x,q in zip(yy,xx,rr):
        if y<3 or y>=sh[0]-4: continue
        yy_,xx_=np.mgrid[-3:4,-3:4]; d=np.hypot(yy_,xx_)/q; a=np.clip(1.2-d,0,1); b=np.clip(1-abs(d-1.6)/.6,0,1)*.5
        S=(slice(y-3,y+4),slice(x-3,x+4)); c.b[S]=c.b[S]*(1-a[...,None]*.8)+b[...,None]*.12*(.3+c.b[S]); c.h[S]-=a*.0016
FAC=[PL[k] for k in ('centre','quarter_R','quarter_L','side_R','side_L')]
def can_d(p): return np.max([p@n-d for n,d in FAC],0)
SOOT=lin(26,24,22)
# ================================================================= hull charts
def rcs_near(p):
    d=np.full(p.shape[:-1],9.,F32); k=np.zeros(p.shape[:-1],int)
    for i,(n,ch,u,z,dr,r) in enumerate(RCS):
        q=surf(ch,u,z).astype(F32); e=np.linalg.norm(p-q,axis=-1)/r; m=e<d; d=np.where(m,e,d); k=np.where(m,i,k)
    return d
def ytps(z): return prof(z)[2]+np.interp(z,[-9.2,-8.7,-8.2,-7.4,-6.4,-4,7.2],[2,2,.42,.36,.30,.20,.20])
def is_black_up(u,z):       # evaluated at tile centres
    z=np.clip(z,ZC,Z1); s=half_arc('up',z); u=np.sign(u)*np.minimum(abs(u),s); p=surf('up',u,z)
    b=(p[...,1]<ytps(z))|(z<-8.50)|(can_d(p)<.17)&(z<-5.0)&(z>-7.4)
    b|=rcs_near(p)<2.6
    b|=(z>6.86)
    # hatch surround
    d=rect_d(z,p[...,1],HATCH['z0'],HATCH['z1'],HATCH['y0'],HATCH['y1']); b|=(u<0)&(abs(d)<.0)
    return b
VZ=np.linspace(0,VMAX,3000); ZZ=z_of(VZ)
def up_chart(k0,k1):
    global BND
    ox,oy=CH['up']; su=SUMAX+.04; x0=int((ox-su)*SC); x1=int((ox+su)*SC); y0=int((oy-.03)*SC); y1=int((oy+VMAX+.03)*SC)
    ya=y0+(y1-y0)*k0//BN; yb=y0+(y1-y0)*k1//BN; BND=(y1-y0,ya-y0); y0,y1=ya,yb
    V,U=np.mgrid[y0:y1,x0:x1].astype(F32); U=(U+.5)/SC-ox; V=(V+.5)/SC-oy; z=z_of(V).astype(F32); S=half_arc('up',z).astype(F32); c=C(U.shape)
    P_=surf('up',U,z).astype(F32); y=P_[...,1]; all_=np.ones(U.shape,bool)
    # blankets base
    blanket(c,all_,V,U+.36,11)
    # white LRSI tiles: forward fuselage + lower side band
    g=grid(V,U,.168,.168,21); zc=z_of(g[2]); wz=(zc<-4.55)|(abs(g[3])>half_arc('up',np.clip(zc,ZC,Z1))-1.02)|((g[3]<0)&(zc>-4.1)&(zc<-2.42)&(abs(g[3])>1.55))|(np.hypot(g[3],zc-DOCK[1])<1.32)
    tiles(c,wz,g,WHT*.96,22,var=.12,rough=.62,fresh=.03)
    blk=is_black_up(g[3],zc); g2=grid(V,U,.168,.168,21); tiles(c,blk,g2,BLK,33)
    # rows anchored to the chart seam (chine)
    s=S-abs(U); g3=grid(s,V,.15,.168,41); k=s<.45; k&=~(z<-8.5); tiles(c,k,g3,BLK,43); dark=(blk|k).astype(F32)
    # radiators
    rad=np.zeros(U.shape,bool)
    for n,ch,a,b_,q0,q1,h in SHELLS:
        va,vb=v_of(q0),v_of(q1); d=rect_d(U,V,a,b_,va,vb); k=d>-.012; rad|=k
        col=np.broadcast_to(lin(178,184,192),U.shape+(3,)).copy(); r1=h2(np.floor((U-a)/.082),np.floor((V-va)/.082),51+int(n[3])*7+(n[4]=='L')*31); gm=np.minimum(((U-a)/.082)%1,1-((U-a)/.082)%1); gn=np.minimum(((V-va)/.082)%1,1-((V-va)/.082)%1); gg=sm(np.minimum(gm,gn)*.082,.0008,.0025)
        col=col*(.88+.12*r1)[...,None]*(.62+.38*gg)[...,None]; ins=d>.075
        c.b[k]=col[k]; tube_=((U-a-.075)/.17)%1-.5; ht=np.exp(-(tube_*.17/.012)**2)*.0035
        c.h[k]=(ht*ins-(1-gg)*.0006*ins)[k]; c.r[k]=(.20+.10*r1)[k]; c.m[k]=.62; c.t[k]=((np.stack([r1-.5,h2(np.floor((U-a)/.082),np.floor((V-va)/.082),52)-.5],-1))*.012)[k]
        fr=k&~ins; panel(c,fr,np.maximum(d,0)+.004,lin(196,195,190),.5,0,(U,V)); 
        dead=(r1>.993)&ins; c.b[dead]=lin(120,124,132)
    # spine: painted covers
    a,b_,q0,q1,h=SPINE; va,vb=v_of(q0),v_of(q1); L_=(vb-va)/8; iv=np.floor((V-va)/L_); d=np.minimum(rect_d(U,V,a,b_,va,vb),np.minimum((V-va)-iv*L_,(iv+1)*L_-(V-va))); k=rect_d(U,V,a,b_,va,vb)>-.012
    panel(c,k,np.maximum(d,0),WHT*(.93),.48,0,(U,V)); c.b[k]*=(.94+.08*h2(iv,iv*0,61))[k][:,None]
    spm=k.copy()
    # dock skirt ring
    # access hatches (raised look), on white flanks
    for sd in (-1,1):
        for (vz,uc,w,l,t) in ((-1.55,2.95,.42,.62,'O2'),(3.35,3.05,.40,.55,'H2O'),(4.35,2.75,.34,.80,'STROM'),(-.9,1.75,.36,.36,'')):
            if sd<0 and t=='O2': continue
            v0=v_of(vz); d=rect_d(U,V,sd*uc-w/2,sd*uc+w/2,v0-l/2,v0+l/2); k=d>-.004; panel(c,k,np.maximum(d,0),WHT*.92,.46,0,(U,V))
            q=np.maximum(abs(abs(U)-uc-0),abs(V-v0)*2.2)<.035; c.b[q&k]*=.35; c.h[q&k]-=.003
            if t: put(c,U,V,sd,text(t,sz=80),v0+ (.0),uc+w/2+.075,.055,lin(60,60,62),.85)
    # vents (louvres)
    for sd in (-1,1):
        for vz in (5.0,5.35):
            v0=v_of(vz); d=rect_d(U,V,sd*3.05-.16,sd*3.05+.16,v0-.13,v0+.13); k=d>-.02; panel(c,k,np.maximum(d,0),lin(150,150,150),.42,.6); l=((V-v0)/.04)%1; i=d>.02; c.b[i]*=(.15+.85*l[i])[:,None]; c.h[i]=(l*.01)[i]
    # hatch: outline, handle placard
    zc_=(HATCH['z0']+HATCH['z1'])/2; 
    hp=surf('up',np.array(u_from_y(-3.26,HATCH['y0'],-1)),np.array(-3.26)); hq=surf('up',np.array(u_from_y(-3.26,HATCH['y1'],-1)),np.array(-3.26)); hc=(hp+hq)/2; hl_=np.linalg.norm(hq-hp); hy=(hq-hp)/hl_
    ha=abs(z-zc_)-(HATCH['z1']-HATCH['z0'])/2+.17; hb=abs((P_-hc.astype(F32))@hy.astype(F32))-hl_/2+.17; d=-(np.hypot(np.maximum(ha,0),np.maximum(hb,0))+np.minimum(np.maximum(ha,hb),0)-.17); hu=(U<0)&(abs(z-zc_)<1.2)
    k=hu&(abs(d)<.012); c.b[k]=lin(22,22,22); c.h[k]=-.01
    k=hu&(d>.012)&(d<.052); c.b[k]=lin(150,148,142); c.r[k]=.5; c.h[k]=0; c.t[k]=0
    k=hu&(d<-.045)&(d>-.085); c.b[k]=mixc(c.b[k],lin(205,104,52),np.full(int(k.sum()),.85,F32)); c.r[k]=.6
    ur=lambda yy,zz: abs(u_from_y(zz,yy,-1))
    w_=.72+.35*noise(U.shape,(9,9),71,2)
    put(c,U,V,-1,text('RETTUNG',sz=160,sp=8),v_of(HATCH['z1']+.52),ur(.62,-2.3),.105,lin(190,62,34),.95,w_)
    put(c,U,V,-1,text('AUSSTIEG  HIER ÖFFNEN',sz=120,sp=3),v_of(zc_),ur(-.18,-3.26),.040,lin(50,50,52),.9,w_)
    put(c,U,V,-1,text('NOTENTRIEGELUNG: GRIFF 90° DREHEN',sz=120,sp=2),v_of(zc_),ur(-.25,-3.26),.028,lin(50,50,52),.9,w_)
    # arrow
    ar=np.zeros((60,130),F32); ar[22:38,40:]=1
    for i in range(40): ar[30-int(i*.72):30+int(i*.72)+1,i]=1
    put(c,U,V,-1,ar,v_of(HATCH['z1']+.52),ur(.46,-2.3),.065,lin(190,62,34),.95,w_)
    # ship name, registration
    wn=np.clip(.55+1.1*noise(U.shape,(26,5),72,3),0,1)*np.where(sm(noise(U.shape,(3,3),73,2),.86,.95)>.4,.55,1); INK=lin(52,54,60)
    nm=text('KORMORAN',sz=400,sp=34)
    for sd in (-1,1):
        put(c,U,V,sd,nm,v_of(1.05),3.02,.46,INK,.95,wn)
        put(c,U,V,sd,text('EXP–07 · 2071',sz=160,sp=10),v_of(1.05),3.43,.085,INK,.9,wn)
        q=(np.sign(U)==sd)&(abs(abs(U)-3.33)<.010)&(abs(V-v_of(1.05))<1.42); c.b[q]=mixc(c.b[q],lin(214,104,48),(.85*wn)[q])
    put(c,U,V,1,text('RETTUNG: LUKE BACKBORD',sz=120,sp=4),v_of(-3.2),3.0,.060,lin(190,62,34),.92,w_)
    for sd in (-1,1):
        for vz in (-.2,2.0,3.9): put(c,U,V,sd,text('KEIN TRITT',sz=120,sp=5),v_of(vz),2.43,.050,lin(150,52,34),.85,w_)
        put(c,U,V,sd,text('ACHTUNG  STEUERDÜSEN',sz=120,sp=4),v_of(-7.05),half_arc('up',-7.05)-.62,.042,lin(190,62,34),.9,w_)
        hz=hazard(300,40,14); put(c,U,V,sd,hz,v_of(-7.05),half_arc('up',-7.05)-.54,.032,lin(190,62,34),.9,w_)
        put(c,U,V,sd,text('RADIATOR NICHT BERÜHREN',sz=120,sp=4),v_of(1.1),.52,.040,lin(150,52,34),.85,w_)
    # rcs metal rims + housing + soot
    st=[]
    for n,ch,u,q,dr,r in RCS:
        if ch!='up': continue
        p=surf(ch,u,q); e=P_-p; ax=e@dr; rad_=np.linalg.norm(e-ax[...,None]*dr,axis=-1); near=np.linalg.norm(e,axis=-1)<.6; k=near&(rad_<r*1.22); c.b[k]=lin(96,90,84); c.m[k]=.85; c.r[k]=.42; c.h[k]=.002; c.t[k]=0; k=near&(rad_<r*1.24)&(rad_>r*1.17); c.b[k]*=.3; c.h[k]=-.003
        so=np.exp(-np.maximum(rad_/r-1.2,0)*1.7)*near; c.b[:]=mixc(c.b,SOOT,so*.70*(.6+.6*noise(U.shape,(14,14),81,3)))
        st.append((u,float(v_of(q))+.1,.10,.55,.45,SOOT))
    for sd in (-1,1): st+=[(sd*3.05,float(v_of(5.5)),.12,.7,.4,lin(84,72,60)),(sd*1.8,float(v_of(-4.2)),.12,.8,.18,lin(100,90,80))]
    st+=[(-ur(.4,-2.7),float(v_of(HATCH['z1'])),.25,.7,.20,lin(110,98,86)),(0,float(v_of(-1.3)),.5,1.0,.22,lin(120,110,98))]
    dark2=dark*(~rad)*(~spm); wearfx(c,U,V,z,dark2,100,st)
    # aft soot
    a=sm(z,5.6,7.2)*(.35+.6*noise(U.shape,(120,16),91,3)); c.b[:]=mixc(c.b,SOOT,a*.62)
    return c,(y0,y1,x0,x1),abs(U)<S+.045
def lo_chart(k0,k1):
    global BND
    ox,oy=CH['lo']; su=SLMAX+.04; x0=int((ox-su)*SC)+1; x1=int((ox+su)*SC); y0=int((oy-.03)*SC); y1=int((oy+VMAX+.03)*SC)
    ya=y0+(y1-y0)*k0//BN; yb=y0+(y1-y0)*k1//BN; BND=(y1-y0,ya-y0); y0,y1=ya,yb
    V,U=np.mgrid[y0:y1,x0:x1].astype(F32); U=(U+.5)/SC-ox; V=(V+.5)/SC-oy; z=z_of(V).astype(F32); S=half_arc('lo',z).astype(F32); c=C(U.shape); P_=surf('lo',U,z).astype(F32); X_=P_[...,0]
    g=grid(V,U,.168,.168,121); tiles(c,np.ones(U.shape,bool),g,BLK,122,var=.20)
    s=S-abs(U); k=s<.45; g3=grid(s,V,.15,.168,141); tiles(c,k,g3,BLK,143)
    st=[]
    # doors: diagonal tile field on the doors, special edge tiles
    def rectf(xa,xb,z0,z1,seed,mid=None):
        d=rect_d(X_,z,xa,xb,z0,z1); ins=d>0
        a=(V+U)/np.sqrt(2); b_=(V-U)/np.sqrt(2); g=grid(a,b_,.168,.168,seed); tiles(c,ins&(d>.085),g,BLK,seed+1,var=.20)
        # edge row (inside and outside)
        for lo,hi,sd in ((0,.085,1),(-.10,0,2)):
            k=(d>lo)&(d<=hi); al=np.where(np.minimum(X_-xa,xb-X_)<np.minimum(z-z0,z1-z),z,X_); gg=(None,)
            ia=np.floor(al/.13); fb=(al/.13)%1; dd=np.minimum(np.minimum(fb,1-fb)*.13,np.minimum(abs(d-lo),abs(hi-d))); g=(ia,ia*0+sd+seed,al,al,dd,fb-.5,fb*0); tiles(c,k,g,BLK*1.25,seed+4+sd,var=.22,dots=False)
        gp=1-sm(abs(d),.005,.011); c.b[:]=mixc(c.b,lin(14,13,12),gp); c.h-=gp*.010
        ru=(1-sm(abs(d+.004),.012,.05))*sm(noise(U.shape,(20,20),seed+8,3),.45,.75); c.b[:]=mixc(c.b,lin(172,165,155),ru*.35)      # fretted light edge
        for q in np.linspace(xa+.1,xb-.1,5): st.append((float(u_from_x(z1,q,'lo')),float(v_of(z1)),.06,.55,.40,lin(150,143,134)))
    for L in LEGS: x0_,x1_,q0,q1=L['bay']; a,b_=sorted((L['side']*x0_,L['side']*x1_)); rectf(a,b_,q0,q1,200+20*L['i'])
    rectf(CAPS[0],CAPS[1],CAPS[2],CAPS[3],300); k=(abs(X_)<.012)&(z>CAPS[2])&(z<CAPS[3]); c.b[k]=lin(14,13,12); c.h[k]=-.01
    # lift engine heat shields
    for x,q in LIFT:
        r=np.hypot(X_-x,z-q); k=(r<LIFT_R+.17); th=np.arctan2(z-q,X_-x); w=th/(2*np.pi)*16; e=np.minimum(np.minimum(w%1,1-w%1)*(2*np.pi/16)*r,LIFT_R+.17-r)
        panel(c,k,np.maximum(e,0),lin(104,98,92),.44,.9,(r*th,)); c.b[k]=(c.b*(1+.5*(h2(np.floor(w),w*0,9)-.5)[...,None])*np.stack([1+.10*np.sin(r*40),r*0+1,1-.10*np.sin(r*40)],-1))[k]
        so=np.exp(-np.maximum(r-LIFT_R,0)/.22)*(.5+.8*noise(U.shape,(16,16),310,3)); c.b[:]=mixc(c.b,SOOT,np.clip(so*.75,0,.9)); st.append((float(u_from_x(q,x,'lo')),float(v_of(q))+.4,.35,1.1,.55,lin(30,27,25)))
    # access panels
    for (x,q,w,l) in ((0,-6.1,.5,.7),(0,-1.2,.6,.5),(0,.5,.55,.8),(-2.35,.2,.4,.7),(2.35,.2,.4,.7)):
        d=rect_d(X_,z,x-w/2,x+w/2,q-l/2,q+l/2); gp=1-sm(abs(d),.003,.008); c.b[:]=mixc(c.b,lin(16,15,14),gp); c.h-=gp*.006
        al=np.where(np.minimum(X_-x+w/2,x+w/2-X_)<np.minimum(z-q+l/2,q+l/2-z),z,X_); f=1-sm(np.hypot(d-.03,((al/.1)%1-.5)*.1),.006,.010); c.b[:]=mixc(c.b,lin(150,148,142),f*(d>0)*.7)
    for n,ch,u,q,dr,r in RCS:
        if ch!='lo': continue
        p=surf(ch,u,q); e=P_-p; ax=e@dr; rad_=np.linalg.norm(e-ax[...,None]*dr,axis=-1); near=np.linalg.norm(e,axis=-1)<.6; k=near&(rad_<r*1.22); c.b[k]=lin(96,90,84); c.m[k]=.85; c.r[k]=.42; c.h[k]=.002; k=near&(rad_<r*1.24)&(rad_>r*1.17); c.b[k]*=.3; c.h[k]=-.003; st.append((u,float(v_of(q))+.1,.10,.5,.5,SOOT))
    for u,q in LIGHT_LAND:
        e=P_-surf('lo',u,q); r=np.linalg.norm(e,axis=-1); k=r<.20; c.b[k]=lin(110,108,104); c.m[k]=.8; c.r[k]=.4; c.h[k]=0; k=(r>.19)&(r<.20); c.b[k]*=.2
    dark=np.clip(1-c.m,0,1); wearfx(c,U,V,z,dark,400,st)
    # nose heating: lighter, glazed sheen toward the nose; dust on belly
    sf=sm(S-abs(U),.02,.55); a=sm(-z,6.8,9.1)*(.4+.6*noise(U.shape,(60,9),401,3)); c.r-=a*.12; a=a*sf; c.b[:]=mixc(c.b,lin(140,139,138),a*.16)
    c.b[:]=mixc(c.b,lin(128,122,114),sm(noise(U.shape,(200,200),402,4),.42,.72)*.17*sf)
    a=sm(z,5.8,7.2)*(.3+.6*noise(U.shape,(120,16),403,3)); c.b[:]=mixc(c.b,SOOT,a*.4)
    return c,(y0,y1,x0,x1),abs(U)<S+.045
NP=0
def commit(c,box,mask):
    global NP
    np.savez(f'{W}/piece{N}_{STAGE}{NP}.npz',box=box,mask=mask,b=c.b.astype(F16),h=c.h,r=c.r.astype(F16),m=c.m.astype(F16),t=c.t.astype(F16)); NP+=1
BN=5
if STAGE in('lo','up'):
    for k in range(BN): commit(*(lo_chart if STAGE=='lo' else up_chart)(k,k+1))
    sys.exit()
if STAGE=='final':
    for f in [f'{W}/piece{N}_{st}{i}.npz' for st in ('lo','up','planar') for i in range(20)]:
        if not os.path.exists(f): continue
        q=np.load(f); y0,y1,x0,x1=q['box']; S=(slice(y0,y1),slice(x0,x1)); mk=q['mask']
        for A,k in ((base,'b'),(H,'h'),(R,'r'),(MT,'m'),(TN,'t')): A[S][mk]=q[k][mk]
# ================================================================= planar charts
def canvas(name):
    ox,oy,w,h=CH[name]; y0,y1,x0,x1=int(oy*SC)-5,int((oy+h)*SC)+5,int(ox*SC)-5,int((ox+w)*SC)+5
    x1=min(x1,N); y1=min(y1,N); y0=max(y0,0); x0=max(x0,0); B,A=np.mgrid[y0:y1,x0:x1].astype(F32); return C(A.shape),(y0,y1,x0,x1),(A+.5)/SC-ox,(B+.5)/SC-oy
def pw(c,A,B,seed,dark,st=()): wearfx(c,A,B,None,dark,seed,st)
def planar():
    global EM
    # nose cap (RCC)
    c,box,A,B=canvas('cap'); x=A-1.0; y=B-.78-.62; r=np.hypot(x/.86,(y+.60)/.46)
    n1=noise(A.shape,(60,60),501,4); th=np.arctan2(y+.6,x*.7); rs=noise(A.shape,(3,3),502,1); ray=noise((A.shape[0],1024),(400,14),503,3); ray=ray[(np.arange(A.shape[0])[:,None]*0+A.shape[0]//2),((th/(2*np.pi)+.5)*1023).astype(int)]
    b=np.stack([np.full(A.shape,.098,F32)]*3,-1)*lin(*(205,204,201))/lin(205,204,201); b=b*np.array([1.02,1.,.97],F32)*(1+(n1-.5)*.35+(ray-.5)*.5*sm(r,.1,.7))[...,None]; b=mixc(b,lin(168,166,162),sm(r,.75,1.0)*.25)
    c.b[:]=b; c.r[:]=.46+(n1-.5)*.18; e=abs(r-.80); c.b*=(1-.45*(1-sm(e,.003,.012)))[...,None]; c.h[:]=-(1-sm(e,.0,.014))*.003
    commit(c,box,np.ones(A.shape,bool)); 
    # fins
    bird=None
    def cormorant():
        im=Image.new('L',(600,600)); d=ImageDraw.Draw(im); d.ellipse((20,20,580,580),outline=255,width=16)
        # flying cormorant silhouette
        P1=[(92,300),(150,286),(196,268),(214,262),(232,270),(262,288),(300,300),(322,250),(352,170),(396,104),(414,110),(402,176),(388,250),(392,296),(440,318),(516,350),(452,350),(392,340),(352,352),(356,420),(330,486),(312,480),(306,420),(292,356),(246,326),(212,298),(190,296),(150,302)]
        d.polygon(P1,fill=255); return np.asarray(im.resize((300,300),Image.LANCZOS),F32)/255
    EM=cormorant()
    def imgput(c,A,B,img,a0,b0,h,col,al=.9,rot90=0,flip=False,w=None):
        im=np.rot90(img,rot90); im=im[:,::-1] if flip else im; ih,iw=im.shape; s=h/ih; x=(A-a0)/s+iw/2; y=(B-b0)/s+ih/2; k=(x>0)&(x<iw-1)&(y>0)&(y<ih-1)
        a=map_coordinates(gaussian_filter(im,max(.01,.45/(s*SC))),[y[k],x[k]],order=1)*al
        if w is not None: a=a*w[k]
        c.b[k]=c.b[k]*(1-a[:,None])+np.asarray(col,F32)*a[:,None]
    for nm in ('finR_in','finL_in','finR_out','finL_out'):
        c,box,A,B=canvas(nm); K=.93; z=(A-.03)/K+3.35; q=(B/(K*.96)+.42)/2.60; le=3.35+2.2*q; te=6.95+.2*q; cf=(z-le)/(te-le); inn=nm.endswith('in'); D=(z-le)
        if inn: blanket(c,np.ones(A.shape,bool),A,B,600,.8,.6)
        g=grid(D,B,.15,.16,610); 
        if inn:
            cc=g[2]/(te-le); wz=np.ones(A.shape,bool); tiles(c,(g[2]<.75)|(cc>.60),g,WHT*.96,612,var=.12,rough=.62)
            blk=(g[2]<.42)|(cc>.90); tiles(c,blk,g,BLK,615)
        else: tiles(c,np.ones(A.shape,bool),g,BLK,615,var=.2); blk=np.ones(A.shape,bool)
        rcc=D<.20; n1=noise(A.shape,(40,40),620,4); c.b[rcc]=(np.array([.135,.132,.128],F32)*(1+(n1-.5)*.5)[...,None])[rcc]; c.h[rcc]=0; c.r[rcc]=.5; c.t[rcc]=0; sg=(rcc&(((B/.42)%1)*.42<.008))|(abs(D-.20)<.004); c.b[sg]*=.25; c.h[sg]=-.004
        hl=abs(cf-.715); k=hl*(te-le)<.022; c.b[k]=lin(18,17,16); c.h[k]=-.02; c.r[k]=.9
        d=abs(q-.93); 
        w=np.clip(.5+1.1*noise(A.shape,(14,14),630,3),0,1); INK=lin(52,54,60)
        if inn:
            for q0,q1,col in ((.865,.955,lin(214,104,48)),): k=(q>q0)&(q<q1)&(D>.42)&(cf<.70); c.b[k]=mixc(c.b[k],col,.88*w[k]); c.r[k]=.6
            L_=nm.startswith('finL'); 
            # reading direction: seen from inboard/above. finL: nose is to the right when 'up' is tipward
            ft=text('KEIN TRITT',sz=120,sp=5); imgput(c,A,B,ft if not L_ else ft,2.75,.55,.055,lin(150,52,34),.9,2 if not L_ else 0,flip=L_ and False,w=w)
            imgput(c,A,B,EM,2.05,1.02,.52,INK,.9,2,flip=L_,w=w)
        pw(c,A,B,640+len(nm)+ord(nm[3]),(blk|rcc).astype(F32)*1.); so=sm(B,.35,.0)*0; commit(c,box,np.ones(A.shape,bool))
    # flap
    for nm in ('flap_lo','flap_up'):
        c,box,A,B=canvas(nm); g=grid(B,A,.168,.168,650); tiles(c,np.ones(A.shape,bool),g,BLK,651+len(nm),var=.22); pw(c,A,B,660+len(nm)+ord(nm[-1]),np.ones(A.shape,F32)); 
        so=noise(A.shape,(50,30),670,3); c.b[:]=mixc(c.b,SOOT if nm=='flap_up' else lin(120,116,110),sm(so,.35,.7)*(.6 if nm=='flap_up' else .22)); commit(c,box,np.ones(A.shape,bool))
    # canopy facets
    def polyd(A,B,poly):
        d=np.full(A.shape,9.,F32); n=len(poly); ctr=poly.mean(0)
        for i in range(n):
            a,b_=poly[i],poly[(i+1)%n]; t=(b_-a)/np.linalg.norm(b_-a); m=np.array([-t[1],t[0]]); 
            if (ctr-a)@m<0: m=-m
            d=np.minimum(d,(A-a[0])*m[0]+(B-a[1])*m[1])
        return d        # >0 inside
    ORG={'centre':(0,.7,-6.8),'quarter_R':(.95,.7,-6.55),'quarter_L':(-.95,.7,-6.55),'side_R':(1.4,.7,-5.55),'side_L':(-1.4,.7,-5.55),'roof':(0,1.55,-5.2)}
    for k_ in ORG:
        c,box,A,B=canvas(k_); nn,dd=PL[k_]; uh=np.cross([0,1,0],nn) if k_!='roof' else np.array([1.,0,0]); uh=uh/np.linalg.norm(uh); vv=np.cross(nn,uh); w,h=CH[k_][2:]
        pn=PANES['overhead' if k_=='roof' else k_]-np.array(ORG[k_]); a,b_=pn@uh,pn@vv
        if k_.startswith('side'): a,b_=b_,a
        poly=np.stack([a+w/2,b_+h/2],1); d=-polyd(A,B,poly)        # >0 outside the glass
        g=grid(B,A,.15,.16,700); black=np.ones(A.shape,bool)
        if k_=='roof': tiles(c,black,g,WHT*.96,702,var=.12,rough=.62); black=(polyd(g[3],g[2],poly)>-.20)
        tiles(c,black,g,BLK*.8,704,dots=False)
        k=(d<.052); n1=noise(A.shape,(20,20),705,3); c.b[k]=(np.array([.045,.044,.043],F32)*(1+(n1-.5)*.6)[...,None])[k]; c.h[k]=.002; c.r[k]=.48; c.m[k]=.25; c.t[k]=0
        per=np.where(abs(A-poly[:,0].mean())/max(1e-3,np.ptp(poly[:,0]))>abs(B-poly[:,1].mean())/np.ptp(poly[:,1]),B,A); f=1-sm(np.hypot(d-.027,((per/.085)%1-.5)*.085),.006,.0095); f*=(d>0); c.b[:]=mixc(c.b,lin(142,138,130),f*.9); c.m[:]=np.maximum(c.m,f*.8); c.h+=f*.0025
        q=abs(d-.052)<.004; c.b[q]*=.3; c.h[q]-=.003
        pw(c,A,B,720+len(k_)+ord(k_[-1]),black.astype(F32)*.8); commit(c,box,np.ones(A.shape,bool))
if STAGE=='planar': planar(); sys.exit()
# ================================================================= AO + output (row blocks keep memory low)
ao=None
if len(sys.argv)>3 and os.path.exists(sys.argv[3]): ao=Image.fromarray(np.load(sys.argv[3]).astype(F32))
srgb=lambda x: np.where(x<=.0031308,x*12.92,1.055*np.clip(x,1e-6,1)**(1/2.4)-.055)
u8=lambda a:(np.clip(a,0,1)*255+.5).astype(np.uint8)
O=[np.empty((N,N,3),np.uint8) for _ in range(3)]; Bk=512
for y in range(0,N,Bk):
    S=slice(y,min(N,y+Bk)); b=base[S].astype(F32); a_=np.ones(b.shape[:2],F32)
    if ao is not None:
        q=ao.width/N; a_=np.clip(np.asarray(ao.resize((N,b.shape[0]),Image.BICUBIC,box=(0,y*q,ao.width,(y+b.shape[0])*q))),0,1); b=mixc(b,lin(40,36,32),sm(1-a_,.25,.85)*.35)
    O[0][S]=u8(srgb(b)); lo=max(0,y-1); hi=min(N,y+Bk+1); h=H[lo:hi]; gx=np.gradient(h,PX,axis=1)[y-lo:y-lo+b.shape[0]]; gy=np.gradient(h,PX,axis=0)[y-lo:y-lo+b.shape[0]]
    nx=-gx+TN[S][...,0]; ny=gy+TN[S][...,1]; k=1/np.sqrt(nx*nx+ny*ny+1); O[1][S]=u8(np.stack([nx*k,ny*k,k],-1)*.5+.5); O[2][S]=u8(np.stack([a_,np.clip(R[S],.12,1),np.clip(MT[S],0,1)],-1))
for a,n in zip(O,('hull_base','hull_normal','hull_orm')): Image.fromarray(a).save(f'{W}/{n}.png',compress_level=1)
print('ok')
