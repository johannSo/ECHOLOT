"""Builds the Kormoran geometry in Blender. usage: python build.py <workdir>"""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from mesh import *; from hull import *; import hull as HU
from kin import *
W=sys.argv[1]; bpy.ops.wm.read_factory_settings(use_empty=True)
X=lambda p,s: np.asarray(p,float)*np.array([s,1,1.])
EMP={}                       # name -> (pos, dir)
def empty(n,p,d=(0,0,-1)): EMP[n]=(np.asarray(p,float).tolist(),(np.asarray(d,float)/np.linalg.norm(d)).tolist())

# ================================================================= hull solid
def loft():
    m=M(); rings=[]
    zs=np.r_[Z0+np.array([.004,.018,.045,.085,.14,.21,.29]),ZS]
    for z in zs:
        lo,up=section(z,1200); a,_=resample(lo,NLO); b,_=resample(up,NUP)
        half=np.r_[a,b[1:]]                      # belly centre .. chine .. top centre
        full=np.r_[half,(half*[-1,1])[-2:0:-1]]; rings.append(np.c_[full,np.full(len(full),z)])
    n=len(rings[0]); K=NLO-1; J=NLO-1+NUP-1
    v=np.concatenate(rings+[[[0,ST[0,2],Z0]]]); tip=len(v)-1; f=[];mm=[];uvs=[]
    cx,cy,cw,ch=CH['cap']; cap=lambda p:((cx+cw/2+p[0])/AM,(cy+.78+p[1]+.62)/AM)
    sl=[half_arc('lo',z) for z in zs]; su=[half_arc('up',z) for z in zs]
    def uvc(r,j,j2):        # corner uv for ring r index j, face spanning j..j2 decides chart/side
        jj=j%n; mid=(j+j2)/2
        right=mid<=J
        k=jj if right else (n-jj if jj else 0)
        if right and jj==0 and mid>J: k=0
        if (mid<K) or (mid>n-K):
            u=sl[r]*k/K; ch='lo'
        else: u=su[r]*(J-k)/(NUP-1); ch='up'
        return tuple(uv(ch,u if right else -u,v_of(zs[r])))
    for i in range(n): f.append([tip,i,(i+1)%n]); mm.append('H'); uvs.append([cap(v[q]) for q in f[-1]])
    for r in range(len(rings)-1):
        for i in range(n):
            j=(i+1)%n; q=[r*n+i,(r+1)*n+i,(r+1)*n+j,r*n+j]; f.append(q); mm.append('H')
            if zs[r+1]<=ZC+1e-6: uvs.append([cap(v[t]) for t in q])
            else: uvs.append([uvc(r,i,i+1),uvc(r+1,i,i+1),uvc(r+1,i+1 if i+1<n else n,i),uvc(r,i+1 if i+1<n else n,i)])
    f.append([(len(rings)-1)*n+i for i in range(n)]); mm.append('m_dark'); uvs.append([(0,0)]*n)
    m.add(v,f,'H',None,uvs); m.m=mm; return m
hull=to_obj(loft(),'hull')
b=bmesh.new(); b.from_mesh(hull.data); bmesh.ops.recalc_face_normals(b,faces=b.faces); vol=b.calc_volume(signed=True)
if vol<0: bmesh.ops.reverse_faces(b,faces=b.faces)
b.to_mesh(hull.data)
print('hull volume',abs(vol)); b.free()

# canopy solid (frames)
fac=[PL[k] for k in ('centre','quarter_R','quarter_L','side_R','side_L','roof')]
pt=lambda n,p:(np.array(n,float)/np.linalg.norm(n),float(np.array(n,float)@np.array(p,float)/np.linalg.norm(n)))
AFTP=[pt((0,1,.05),(0,1.652,-4.4))]
for s_ in (-1,1): AFTP+=[pt((s_*.55,.80,.24),(s_*1.16,1.50,-5.12)),pt((s_*.90,.40,.18),(s_*1.72,.5,-5.18))]
can=to_obj(polyhedron(M(),fac+AFTP+[BOT,(np.array([0,0,1.]),-3.2)],'F'),'can',recalc=True)
b=bmesh.new(); b.from_mesh(can.data)
bmesh.ops.bevel(b,geom=[e for e in b.edges if min(v.co.z for v in e.verts)>-.3 or abs(e.verts[0].co.z-e.verts[1].co.z)>.5],offset=.014,segments=2,profile=.6,affect='EDGES'); b.to_mesh(can.data); b.free()
boolean(hull,can,'UNION')
def cut(m,**k): boolean(hull,to_obj(m,'cut',recalc=True),**k)
# cockpit cavity
ins=.09
cut(polyhedron(M(),[(n,d-ins) for n,d in fac+AFTP]+[(np.array([0,-1.,0]),.37),(np.array([0,0,1.]),-4.05),(np.array([1.,0,0]),1.5),(np.array([-1.,0,0]),1.5)],'m_cabin'))
glass=M()
for k in ORDER:
    n,d=PL['roof' if k=='overhead' else k]; c=PANES[k]; 
    if np.cross(c[1]-c[0],c[2]-c[0])@n<0: c=c[::-1]
    ce=c.mean(0); out=(c-ce); out/=np.linalg.norm(out,axis=1)[:,None]
    q=len(c); rings=[n*.10+out*.05, n*.004+out*.016, -n*.014+out*0, -n*.2+out*0]
    cut(prism(M(),c,rings,'m_gasket'))
    # double pane glass with slight oversize
    g=[p+o*.004-n*.03 for p,o in zip(c,out)]; glass.add(g,[[0,1,2,3]],'glass',uvs=[[(0,0),(1,0),(1,1),(0,1)]])
# airlock + side hatch
HP=surf('up',u_from_y(-3.26,HATCH['y0'],-1),-3.26); HQ=surf('up',u_from_y(-3.26,HATCH['y1'],-1),-3.26)
nh=np.array([-(HQ-HP)[1],(HQ-HP)[0],0]); nh/=np.linalg.norm(nh); nh*=np.sign(-nh[0]); dh=nh@HP
cut(polyhedron(M(),[(nh,dh-.25),((1,0,0),-.75),((0,-1,0),.42),((0,1,0),1.20),((0,0,-1),3.80),((0,0,1),-2.60)] and
    [(np.array(a,float),d) for a,d in [(nh,dh-.25),((1,0,0),-.75),((0,-1,0),.42),((0,1,0),1.20),((0,0,-1),3.80),((0,0,1),-2.60)]],'m_cabin'))
def rrect(w,h,r,n=5):
    p=[]
    for cx,cy,a in ((w/2-r,h/2-r,0),(-w/2+r,h/2-r,1),(-w/2+r,-h/2+r,2),(w/2-r,-h/2+r,3)):
        for k in range(n+1): t=(a+k/n)*np.pi/2; p.append((cx+r*np.cos(t),cy+r*np.sin(t)))
    return np.array(p)
HC=(HP+HQ)/2; hx=np.array([0,0,1.]); hy=(HQ-HP)/np.linalg.norm(HQ-HP); HH=np.linalg.norm(HQ-HP)
rr=rrect(HATCH['z1']-HATCH['z0'],HH,.17)
pts=np.array([HC+hx*a+hy*b_ for a,b_ in rr]); 
cut(prism(M(),pts,[nh*1.0,-nh*.45],'m_gasket'))
# gear bays
for L in LEGS:
    x0,x1,z0,z1=L['bay']; s=L['side']; cx=(x0+x1)/2
    p=np.array([[s*(cx+a),-2.,(z0+z1)/2+b_] for a,b_ in rrect(x1-x0,z1-z0,.10,3)])
    cut(prism(M(),p,[np.array([0,0,0.]),np.array([0,1.46,0])],'m_bay'))
x0,x1,z0,z1=CAPS
p=np.array([[a,-2.,(z0+z1)/2+b_] for a,b_ in rrect(x1-x0,z1-z0,.12,3)])
cut(prism(M(),p,[np.array([0,0,0.]),np.array([0,2.25,0])],'m_bay'))
# lift engine bays
for i,(x,z) in enumerate(LIFT):
    y=y_at(z,x,False)
    cut(lathe(M(),[(0,-.6),(LIFT_R+.02,-.6),(LIFT_R+.02,.02),(LIFT_R-.02,.05),(LIFT_R-.05,.80),(0,.80)],(x,y,z),(0,1,0),32,'m_heat'))
# aft recess
lo,up=section(Z1,600); a_,_=resample(lo,14); b_,_=resample(up,18); h_=np.r_[a_,b_[1:]]; full=np.r_[h_,(h_*[-1,1])[-2:0:-1]]
c0=np.array([0,.2]); 
def shrink(p,t):
    q=p-c0; l=np.linalg.norm(q,axis=1)[:,None]; return c0+q*(1-t/l)
fr=lambda t,z: np.c_[shrink(full,t),np.full(len(full),z)]
base=fr(.10,7.5); cut(prism(M(),base,[np.zeros_like(base),fr(.10,Z1-.03)-base,fr(.16,Z1-.10)-base,fr(.16,6.78)-base],'m_bay'))
# RCS recesses
for n,chart,u,z,d,r in RCS:
    p=surf(chart,u,z); q=p-d*.0
    cut(lathe(M(),[(0,-.24),(.034,-.24),(.045,-.20),(r*.80,-.09),(r,.0),(r,.5),(0,.5)],q,d,20,'m_rcsin'))
    empty(n,p+d*.02,d)
# landing lights
LL=[]
for i,(u,z) in enumerate(LIGHT_LAND):
    p=surf('lo',u,z); d=np.array([0,-.62,-.78]); d/=np.linalg.norm(d); LL.append((p,d))
    cut(lathe(M(),[(0,-.11),(.10,-.11),(.125,-.02),(.125,.4),(0,.4)],p,d,20,'m_chrome')); empty(f'light_land_{i}',p-d*.0,d)
# star trackers
ST_=[]
for k in range(2):
    z=-4.9+0*k; x=.0
    p=surf('up',.62+.30*k,-3.55); d=surf_n('up',np.array(.62+.30*k),np.array(-3.55)); ST_.append((p,d))
    cut(lathe(M(),[(0,-.22),(.07,-.22),(.10,0),(.10,.3),(0,.3)],p,d,20,'m_dark'))
print('booleans done; polys',len(hull.data.polygons))

# ================================================================= static mech
S=M()            # static mech
INST=[]          # (group, M) identical topology -> shared uv
G=M()            # engine glow
LGT=M(); NAV=M(); IGL=M()
INT=M()
# --- main engines
def bell(m,o,ax,L_,rt,re,seg,n,bands=(),t=.018,lip=.012,sfx=''):
    rf=lambda x: rt+(re-rt)*(1.8*x-.8*x*x)
    pr=[]; xs=np.linspace(0,1,n)
    for x in xs: pr.append((rf(x)+t,x*L_))
    for b_ in bands:
        w=.018
        for dx,e in ((-w,0),(-w,.026),(w,.026),(w,0)): pr.append((rf(b_+dx/L_)+t+e,b_*L_+dx*(1+1e-3*e)))
    pr=sorted(pr[:n],key=lambda q:q[1]) if not bands else sorted(pr,key=lambda q:q[1])
    pr+= [(re+t+lip,L_-.03),(re+t+lip,L_+.012),(re,L_+.012)] if lip else [(re,L_)]
    lathe(m,pr,o,ax,seg,'m_bell'+sfx)
    lathe(m,[(rf(x),x*L_) for x in xs[::-1]]+[(rt*.9,-.02)],o,ax,seg,'m_bellin'+sfx,auto=False)
    return rf
S0=S
for i,(ex,ey) in enumerate(ENG):
    S=M(); INST.append(('eng',S))
    zt=7.72; L_=ENG_EXIT-zt; o=np.array([ex,ey,zt]); ax=(0,0,1)
    rf=bell(S,o,ax,L_,.15,ENG_R,48,13,bands=(.22,.36,.5,.64,.78,.9),lip=0)
    # exit manifold torus
    lathe(S,[(ENG_R+.018+.035*(1-np.cos(a))/1.0*.5+.0+.02*np.sin(a)*0+ .035*np.sin(a),L_-.05+.035*np.cos(a)) for a in np.linspace(0,np.pi,7)],o,ax,48,'m_ti')
    lathe(S,[(ENG_R+.018,L_-.02),(ENG_R+.018,L_),(ENG_R,L_)],o,ax,48,'m_ti')
    # chamber, dome, gimbal, thrust cone
    lathe(S,[(.168,0),(.20,-.05),(.255,-.14),(.265,-.34),(.30,-.35),(.30,-.41),(.24,-.42),(.20,-.50),(.10,-.55),(.10,-.62)],o,ax,28,'m_ti')
    lathe(S,[(.17,-.60),(.17,-.66),(.33,-.92),(.33,-1.0)],o,ax,20,'m_grey')
    # turbopumps + ducts
    for sg in (-1,1):
        q=o+np.array([sg*.42,.10*sg,-.38]); lathe(S,[(0,-.17),(.08,-.17),(.10,-.12),(.10,.02),(.13,.04),(.13,.14),(.07,.19),(0,.2)],q,ax,18,'m_ti')
        tube(S,bend([q+[0,0,.12],q+[0,.0,.27],o+[sg*.27,.03*sg,-.02],o+[sg*.24,0,-.16]],.1),.035,9,'m_ti')
        tube(S,bend([q+[0,0,-.15],q+[0,.04*sg,-.42],[ex+sg*.5,ey+.2*sg,6.80]],.12),.05,9,'m_silver')
        # gimbal actuators
        tube(S,[o+[sg*.12,.45,-.92],o+[sg*.16,.27,-.35]],.035,9,'m_alu'); tube(S,[o+[sg*.12,.45,-.92],o+[sg*.15,.31,-.52]],.05,10,'m_dark')
    for a in (np.radians(35),np.radians(155),np.radians(275)):     # downcomer lines along the bell
        c,s_=np.cos(a),np.sin(a)
        tube(S,[o+[ (rf(x)+.055)*c,(rf(x)+.055)*s_,x*L_] for x in np.linspace(.02,.97,9)],.026,7,'m_ti')
    lathe(G,[(0,.02),(.149,.02),(rf(.09)-.003,.09*L_)],o,ax,24,'glow',flip=True,auto=False)
    empty(f'eng_main_{i}',(ex,ey,ENG_EXIT),(0,0,1))
S=S0
# --- aft bulkhead MLI: crinkled blanket with engine holes, + truss
rng=np.random.default_rng(4)
def bulk():
    nx,ny=54,24; pts=[];idx={}; f=[]
    from scipy.ndimage import gaussian_filter
    nz=gaussian_filter(rng.normal(size=(ny+1,nx+1)),1.1); nz/=nz.std()
    P_=shrink(full,.165); 
    lims=lambda x:(-np.interp(abs(x),*zip(*sorted([(abs(q[0]),-q[1]) for q in P_ if q[1]<-.3 and q[0]>=0]))), np.interp(abs(x),*zip(*sorted([(abs(q[0]),q[1]) for q in P_ if q[1]>-.3 and q[0]>=0]))))
    xm=P_[:,0].max()-.01
    for j in range(ny+1):
        for i in range(nx+1):
            x=-xm+2*xm*i/nx; a,b_=lims(x); y=a+(b_-a)*j/ny; e=min(i,nx-i,j,ny-j)
            pts.append((x,y,6.90+(.022*nz[j,i] if e else -.08)))
    for j in range(ny):
        for i in range(nx): f.append([j*(nx+1)+i,j*(nx+1)+i+1,(j+1)*(nx+1)+i+1,(j+1)*(nx+1)+i])
    mm=[]; S.add(pts,f,'m_gold'); 
    for k,q in enumerate(f):
        c=np.mean([pts[t] for t in q],0); near=min(np.hypot(c[0]-ex,c[1]-ey) for ex,ey in ENG)
        S.m[len(S.m)-len(f)+k]='m_silver' if near<.46 else 'm_gold'
bulk()
for x0,x1 in ((-1.75,0),(0,1.75)):
    for y0,y1 in ((.95,-.75),(-.75,.95)): tube(S,[(x0+.35*np.sign(x1-x0),y0*.75,6.98),(x1-.35,y1*.75,6.98)],.032,9,'m_grey')
for sg in (-1,1):
    tube(S,bend([(sg*.9,-.85,6.9),(sg*.9,-.85,7.1),(sg*2.0,-.72,7.12),(sg*2.45,-.4,7.1),(sg*2.5,-.2,6.9)],.12),.03,8,'m_alu')
    tube(S,bend([(sg*.86,1.25,6.9),(sg*.86,1.2,7.08),(sg*1.3,1.05,7.12),(sg*1.75,.7,7.1),(sg*1.75,.45,7.25)],.12),.024,8,'m_hose')
# --- aft RCS pods
for s in (-1,1):
    b0=len(S.v); t=M()
    polyhedron(t,[(np.array(a,float),d) for a,d in [((1,0,0),3.0),((-1,0,0),-2.60),((0,1,0),.60),((0,-1,0),.40),((0,0,1),7.98),((0,0,-1),-6.9),((1,1,0),3.42),((1,-1,0),3.24),((1,0,1),10.82),((0,1,1),8.44),((0,-1,1),8.24)]],'m_white')
    t.v=[X(v,s) for v in t.v]; t.lc=t.v; o=to_obj(t,f'mech_pod{s}',recalc=True)
    b=bmesh.new(); b.from_mesh(o.data); bmesh.ops.bevel(b,geom=b.edges[:],offset=.018,segments=2,profile=.7,affect='EDGES'); b.to_mesh(o.data); b.free()
for n,p,d in RCS_POD:
    S=M(); INST.append(('podnoz',S)); p=np.array(p,float); d=np.array(d,float); d/=np.linalg.norm(d)
    lathe(S,[(.075,-.16),(.095,-.09),(.112,.0),(.112,.006),(.10,.006),(.082,-.09),(.03,-.17),(0,-.17)],p,d,18,'m_rcsin'); lathe(S,[(.15,-.10),(.15,-.075),(.115,-.06)],p,d,18,'m_ti'); empty(n,p,d)
# --- lift engines
for i,(x,z) in enumerate(LIFT):
    S=M(); INST.append(('lift',S))
    y=y_at(z,x,False); o=np.array([x,y+.60,z]); ax=(0,-1,0)
    rf=bell(S,o,ax,.52,.075,.335,32,9,bands=(.45,.75),lip=.014,sfx='_s')
    lathe(S,[(.09,0),(.12,-.04),(.125,-.14),(.16,-.15),(.16,-.19),(0,-.2)],o,ax,18,'m_ti')
    for a in np.radians([45,165,285]):
        c,s_=np.cos(a),np.sin(a); tube(S,[o+[.13*c,.10,.13*s_],o+[.38*c,.08,.38*s_]],.022,7,'m_grey')
        tube(S,bend([o+[.17*c,-.08,.17*s_],o+[.30*c,-.06,.30*s_],o+[.33*c,.15,.33*s_]],.05),.016,6,'m_hose')
    lathe(S,[(LIFT_R+.05,.012),(LIFT_R+.045,-.012),(LIFT_R-.012,-.014),(LIFT_R-.03,.03)],(x,y,z),(0,1,0),32,'m_ti')
    lathe(G,[(0,.008),(.074,.008),(rf(.25)-.003,.25*.52)],o,ax,18,'glow',flip=True,auto=False)
    empty(f'eng_lift_{i}',(x,y+.08,z),(0,-1,0))
S=S0
# --- docking port
y=y_at(DOCK[1],0); o=(0,y-.03,DOCK[1]); up=(0,1,0)
lathe(S,[(1.02,-.36),(.99,-.02),(.92,.05),(.78,.13),(.74,.13),(.74,.10),(.69,.10),(.69,.34),(.75,.34),(.76,.35),(.76,.41),(.75,.42),(.64,.42),(.63,.40),(.60,.40),(.60,.20)],o,up,48,'m_white',mats=['m_white']*5+['m_dark']*2+['m_alu']*8)
lathe(S,[(.60,.20),(.42,.20),(.40,.235),(.30,.265),(.13,.28),(.13,.30),(.10,.30),(.10,.285),(0,.285)],o,up,32,'m_white',mats=['m_dark','m_white','m_white','m_white','m_alu','m_alu','m_alu','m_sensor'])
for k in range(3):
    a=2*np.pi*k/3+.5; R=np.array([[np.cos(a),0,np.sin(a)],[0,1,0],[-np.sin(a),0,np.cos(a)]])
    v=[]; 
    for (hx_,yy) in ((.17,.40),(.13,.56),(.06,.62)):
        for rr_ in (.60,.575): 
            r2=rr_-(yy-.40)*.35
            for sg in (-1,1): v.append(np.array(o)+R@np.array([sg*hx_,yy,r2]))
    f=[[0,1,5,4],[4,5,9,8],[2,6,7,3],[6,10,11,7],[0,4,6,2],[4,8,10,6],[1,3,7,5],[5,7,11,9],[8,9,11,10]]
    S.add(v,f,'m_alu')
for k in range(12):
    a=2*np.pi*k/12; R=np.array([[np.cos(a),0,np.sin(a)],[0,1,0],[-np.sin(a),0,np.cos(a)]]); cbox(S,np.array(o)+R@np.array([0,.44,.70]),(.055,.045,.07),'m_dark' if k%3 else 'm_alu',.008,R)
for k in range(3):
    a=2*np.pi*k/3+1.2; R=np.array([[np.cos(a),0,np.sin(a)],[0,1,0],[-np.sin(a),0,np.cos(a)]]); cbox(S,np.array(o)+R@np.array([0,.26,.80]),(.16,.10,.10),'m_white',.012,R)
# --- dish antenna on the spine
yb_=y_at(6.35,0)+.07; b0=np.array([0,yb_,6.35]); cbox(S,b0+[0,.04,0],(.30,.09,.34),'m_white',.02)
tube(S,[b0+[0,.05,0],b0+[0,.42,0]],.035,10,'m_alu'); cbox(S,b0+[0,.45,0],(.16,.14,.14),'m_white',.02)
dd=np.array([.25,.80,-.55]); dd/=np.linalg.norm(dd); do=b0+[0,.45,0]+dd*.13
lathe(S,[(.03,0),(.18,.03),(.34,.10),(.46,.19),(.465,.20)],do,dd,36,'m_white',flip=False); lathe(S,[(.465,.20),(.45,.195),(.33,.115),(.18,.045),(0,.02)],do,dd,36,'m_white',auto=False)
x_,y_,_=frame(dd)
for k in range(3):
    a=2*np.pi*k/3; tube(S,[do+(x_*np.cos(a)+y_*np.sin(a))*.40+dd*.16,do+dd*.46],.008,5,'m_alu')
lathe(S,[(0,.44),(.05,.45),(.05,.49),(0,.50)],do,dd,12,'m_white')
lathe(S,[(.09,-.05),(.12,-.05),(.12,.01),(.05,.02)],do,dd,14,'m_dark')
# --- blade antennas
def blade(p,n,fwd,h,c,mat_='m_white'):
    n=np.asarray(n,float); fwd=np.asarray(fwd,float); s_=np.cross(n,fwd); t=.016; v=[]
    for (a,b_) in ((-.5,0),(.5,0),(.62,1),(.22,1)):
        for sg in (-1,1): v.append(p+fwd*(-a*c)+n*(b_*h-.02)+s_*sg*t*(1 if b_==0 else .6))
    for (a,b_) in ((-.62,0),(-.30,1)): v.append(p+fwd*(-a*c)+n*(b_*h-.02))
    m=S; m.add(v,[[0,1,3,2],[2,3,5,4],[4,5,7,6],[0,2,4,6],[1,7,5,3],[8,0,6,9],[8,9,7,1],[9,6,7]],mat_)
    cbox(S,p,(.09,.02,c*1.5),mat_,.008,np.stack([s_,n,-fwd],1))
F_=(0,0,-1)
for z,h in ((-3.95+.0,.24),(-1.25,.20)): 
    if z<-3.5: blade(np.array([0,y_at(z,0)+.0,z]),(0,1,0),F_,h,.22)
blade(np.array([.0,y_at(5.4,0)+.07,5.4]),(0,1,0),F_,.26,.24); blade(np.array([0,y_at(-6.7,0,False),-6.7]),(0,-1,0),F_,.16,.2,'m_dark'); blade(np.array([.45,y_at(-1.0,.45,False),-1.0]),(0,-1,0),F_,.14,.2,'m_dark')
# radar altimeter / lidar pods on belly
for x in (-.5,.5): lathe(S,[(.16,-.01),(.155,.025),(.13,.035),(0,.045)],(x,y_at(-4.2,x,False),-4.2),(0,-1,0),24,'m_sensor')
q=np.array([0,y_at(-7.9,0,False),-7.9]); lathe(S,[(.17,-.02),(.17,.05),(.14,.08)],q,(0,-1,0),20,'m_white'); lathe(S,[(.14,.08),(.12,.13),(.07,.17),(0,.185)],q,(0,-1,0),20,'m_sensor')
# --- patch antennas, tether sockets, hatch camera + floodlight mast, umbilical plate, vents
def onhull(chart,u,z,size,mat_,h=0.,ch=.008):
    p=surf(chart,u,z); n=surf_n(chart,np.array(u),np.array(z)); x_=np.cross([0,0,1.],n); x_/=np.linalg.norm(x_); z_=np.cross(x_,n); cbox(S,p+n*(size[1]/2-.012+h),size,mat_,ch,np.stack([x_,n,z_],1)); return p,n,x_,z_
for u,z,a,b_,mt in ((1.05,-3.15,.24,.24,'m_white'),(-.95,-3.10,.18,.30,'m_grey'),(.0,-7.62,.20,.20,'m_dark'),(1.72,5.35,.34,.26,'m_white'),(-1.72,5.35,.34,.26,'m_white'),(-1.15,5.75,.22,.36,'m_grey'),(1.1,5.8,.26,.20,'m_dark')): onhull('up',u,z,(a,.035,b_),mt)
for u,z in ((1.55,-3.05),(-1.75,-1.35),(1.75,-1.35),(-2.75,3.0),(2.75,3.0),(-.85,5.1),(.85,5.1)):
    p=surf('up',u,z); n=surf_n('up',np.array(u),np.array(z)); lathe(S,[(.055,-.01),(.055,.012),(.034,.018),(.034,.055),(.040,.058),(.040,.075),(.022,.078),(.022,.03)],p,n,12,'m_alu')
p=surf('up',u_from_y(-2.18,1.22,-1),-2.18); n=surf_n('up',np.array(u_from_y(-2.18,1.22,-1)),np.array(-2.18)); lathe(S,[(.07,-.01),(.07,.02),(.03,.03),(.03,.11)],p,n,12,'m_alu'); q=p+n*.16; dc=np.array([-.55,-.72,-.42]); dc/=np.linalg.norm(dc)
lathe(S,[(0,-.10),(.055,-.10),(.062,-.09),(.062,.07),(.056,.08),(.05,.055),(0,.055)],q,dc,16,'m_white',mats=['m_white']*4+['m_dark','m_sensor']); lathe(S,[(0,-.05),(.045,-.05),(.055,.03),(.05,.035),(.045,.01),(0,.01)],q+np.array([0,.0,.13]),dc,14,'m_dark',mats=['m_dark']*4+['m_sensor'])
tube(S,[q,q+np.array([0,0,.13])],.018,7,'m_alu'); empty('light_hatch',q+np.array([0,0,.13])+dc*.04,dc)
LGT.add([q+np.array([0,0,.13])+dc*.028+v for v in [np.array(frame(dc)[0])*a+np.array(frame(dc)[1])*b_ for a,b_ in ((-.032,-.032),(.032,-.032),(.032,.032),(-.032,.032))]],[[0,1,2,3]],'land',keep=True)
for s in (-1,1):       # vent stubs + drain masts at the aft flank, cable raceway along the shoulder
    for z in (5.75,5.95): 
        u=u_from_y(z,.55,s); p=surf('up',u,z); n=surf_n('up',np.array(u),np.array(z)); lathe(S,[(.075,-.01),(.075,.01),(.045,.018),(.045,.05),(.036,.05),(.036,-.01),(0,-.01)],p,n,14,'m_ti',mats=['m_ti']*5+['m_dark'])
    pts=[(s*2.34,z) for z in np.linspace(-.7,5.0,12)]; tube(S,[surf('up',u,z)+surf_n('up',np.array(u),np.array(z))*.012 for u,z in pts],.022,7,'m_white')
    for z in np.linspace(-.5,4.8,9): onhull('up',s*2.34,z,(.085,.045,.03),'m_alu',ch=.006)
# belly drain / purge fittings
for x,z in ((-.9,-.9),(.95,.4),(-.5,1.6),(.55,-3.4)): lathe(S,[(.05,-.01),(.05,.012),(.03,.016),(.025,.05),(.018,.05),(.018,.0),(0,.0)],(x,y_at(z,x,False),z),(0,-1,0),12,'m_ti')
# --- handrails
def rail(pts,ns,off=.075,r=.016,mat_='m_rail'):
    pts=[np.asarray(p,float) for p in pts]; ns=[np.asarray(n,float) for n in ns]
    tube(S,bend([pts[0]-ns[0]*.01]+[p+n*off for p,n in zip(pts,ns)]+[pts[-1]-ns[-1]*.01],.03,3),r,8,mat_)
    for p,n in ((pts[0],ns[0]),(pts[-1],ns[-1])): lathe(S,[(.04,-.01),(.04,.012),(.018,.02)],p,n,10,'m_alu')
def hrail(chart,uz,**k):
    uz=np.array(uz,float); rail(surf(chart,uz[:,0],uz[:,1]),surf_n(chart,uz[:,0],uz[:,1]),**k)
for z in (HATCH['z0']-.24,HATCH['z1']+.20):
    us=[u_from_y(z,y_,-1) for y_ in (-.10,.25,.6,.95)]; hrail('up',[(u,z) for u in us])
hrail('up',[(-2.52,-.5),(-2.52,.3),(-2.52,1.0)]); hrail('up',[(-2.52,1.3),(-2.52,2.1),(-2.52,2.9)]); hrail('up',[(2.52,-.5),(2.52,.3),(2.52,1.0)]); hrail('up',[(2.52,1.3),(2.52,2.1),(2.52,2.9)])
for s in (-1,1): hrail('up',[(s*1.25,-2.75),(s*1.25,-2.2),(s*1.25,-1.65)]); hrail('up',[(s*.55,-3.75),(s*.85,-3.72)] if s<0 else [(.62,-3.98),(.95,-3.98)])
u1=[u_from_y(-3.26+dz,1.32,-1) for dz in (-.3,0,.3)]; hrail('up',list(zip(u1,(-3.56,-3.26,-2.96))))
# star tracker lenses
for p,d in ST_: lathe(S,[(.085,-.10),(.06,-.12),(0,-.105)],p,d,16,'m_sensor'); lathe(S,[(.125,-.005),(.125,.014),(.10,.016),(.10,-.02)],p,d,20,'m_ti')
# landing light lenses
for p,d in LL: lathe(LGT,[(.112,-.045),(.07,-.030),(0,-.022)],p,d,18,'land',lcs=0); lathe(S,[(.150,-.01),(.148,.010),(.120,.012),(.118,-.03)],p,d,20,'m_ti')
# --- fins + flap
def fix_islands(o,vol=False):
    b=bmesh.new(); b.from_mesh(o.data); bmesh.ops.recalc_face_normals(b,faces=b.faces); b.normal_update(); seen=set()
    for f0 in b.faces:
        if f0.index in seen: continue
        st=[f0]; seen.add(f0.index); isl=[]
        while st:
            f=st.pop(); isl.append(f)
            for e in f.edges:
                for g_ in e.link_faces:
                    if g_.index not in seen: seen.add(g_.index); st.append(g_)
        sm=sum(b2g(np.array(f.normal))[1]*f.calc_area() for f in isl)
        if vol:
            cc=np.mean([np.array(f.calc_center_median()) for f in isl],0); sm=sum(np.array(f.normal)@(np.array(f.calc_center_median())-cc)*f.calc_area() for f in isl)
        if sm<0: bmesh.ops.reverse_faces(b,faces=isl)
    b.to_mesh(o.data); b.free()
def fins():
    m=M()
    c=np.array([0,.004,.02,.06,.13,.25,.45,.70,.72,.725,.98,1.0]); th=np.array([0,.30,.58,.82,.96,1,.98,.80,.78,.78,.42,.38])*.5
    for s,sd in ((1,'R'),(-1,'L')):
        R0=np.array([2.62,-.24]); R1=np.array([4.50,1.56]); d=(R1-R0)/np.linalg.norm(R1-R0); nn=np.array([-d[1],d[0]])   # nn: inboard/up side
        stn=[0,.17,.35,.55,.75,.90,.97,1.0]; ring=[];uvo=[];uvi=[]
        L_=np.linalg.norm(R1-R0)
        for q in stn:
            le=3.35+(5.55-3.35)*q; te=6.95+(7.15-6.95)*q; T=.34+(.17-.34)*q
            if q>.95: T*=(.72 if q<1 else .30); le+=.05 if q<1 else .16; te-=0 if q<1 else .04
            o=R0+(R1-R0)*q; row=[]
            for sg in (1,-1):
                for cc,tt in zip(c,th):
                    p=o+nn*sg*tt*T; row.append((p[0]*s,p[1],le+(te-le)*cc))
            ring.append(row)
        n=len(c); K=.93
        def uvf(name,p,q): ox,oy,w,h=CH[name]; return ((ox+.03+(p[2]-3.35)*K)/AM,(oy+.0+max(0,(q*L_-.42))*K*.96)/AM)
        for k in range(len(stn)-1):
            for side in (0,1):
                nm=f'fin{sd}_'+('in' if side==0 else 'out')
                for i in range(n-1):
                    a,b_=side*n+i,side*n+i+1; P4=[ring[k][a],ring[k][b_],ring[k+1][b_],ring[k+1][a]]; Q4=[stn[k],stn[k],stn[k+1],stn[k+1]]
                    m.add(P4,[[0,1,2,3]],'H',uvs=[[uvf(nm,p,q) for p,q in zip(P4,Q4)]])
            P4=[ring[k][n-1],ring[k][2*n-1],ring[k+1][2*n-1],ring[k+1][n-1]]; m.add(P4,[[0,1,2,3]],'H',uvs=[[uvf(f'fin{sd}_in',p,q) for p,q in zip(P4,[stn[k],stn[k],stn[k+1],stn[k+1]])]])
        for i in range(n-1):
            P4=[ring[-1][i],ring[-1][i+1],ring[-1][n+i+1],ring[-1][n+i]]; m.add(P4,[[0,1,2,3]],'H',uvs=[[uvf(f'fin{sd}_in',p,1.) for p in P4]])
        tip=R1; empty('light_nav_'+('green' if s>0 else 'red'),(s*(R1[0]+.03),R1[1]+.03,5.95),(s*d[0],d[1],0))
        lathe(NAV,[(.05,-.03),(.048,.02),(.03,.045),(0,.055)],(s*R1[0],R1[1],5.95),(s*d[0],d[1],0),12,'nav_green' if s>0 else 'nav_red')
        lathe(S,[(.065,-.04),(.065,.0),(.05,.006)],(s*R1[0],R1[1],5.95),(s*d[0],d[1],0),12,'m_ti')
    # body flap
    zz=np.array([7.10,7.12,7.2,7.5,8.0,8.5,8.56]); T=np.array([0,.16,.22,.22,.15,.08,0]); xs=np.array([-2.35,-2.33,-1.5,-.75,0,.75,1.5,2.33,2.35])
    for part,sg in (('flap_up',1),('flap_lo',-1)):
        ox,oy,w,h=CH[part]; v=[];u=[];f=[];uu=[]
        for x in xs:
            for z,t in zip(zz,T):
                e=0 if abs(x)>2.34 else 1; y=-1.02-.05*(z-7.1)+sg*t*.5*e; v.append((x,y,z)); u.append(((ox+2.4+x)/AM,(oy+.05+z-7.1)/AM))
        n=len(zz)
        for i in range(len(xs)-1):
            for j in range(n-1): q=[i*n+j,(i+1)*n+j,(i+1)*n+j+1,i*n+j+1]; f.append(q); uu.append([u[t] for t in q])
        m.add(v,f,'H',uvs=uu)
    return m
o=to_obj(fins(),'fins'); b=bmesh.new(); b.from_mesh(o.data); bmesh.ops.remove_doubles(b,verts=b.verts,dist=.0008); b.to_mesh(o.data); b.free(); fix_islands(o,True)
lathe(NAV,[(.05,-.03),(.048,.02),(.03,.045),(0,.055)],(0,y_at(6.8,0)+.07,6.8),(0,1,0),12,'nav_white'); empty('light_nav_white',(0,y_at(6.8,0)+.14,6.8),(0,1,0))
# --- raised shells (radiators, spine)
def shell(m,chart,u0,u1,z0,z1,h,nu,nz,ch=.02,matn='H'):
    us=np.r_[u0,u0+1e-4,np.linspace(u0+ch,u1-ch,nu),u1-1e-4,u1]; zs=np.r_[z0,z0+1e-4,np.linspace(z0+ch,z1-ch,nz),z1-1e-4,z1]
    v=[];uvv=[]
    for i,u in enumerate(us):
        for j,z in enumerate(zs):
            e=min(i,len(us)-1-i,j,len(zs)-1-j); hh=-.02 if e==0 else h-ch if e==1 else h
            p=surf(chart,u,z)+surf_n(chart,np.array(u),np.array(z))*hh; v.append(p); uvv.append(tuple(uv(chart,u,v_of(z))))
    n=len(zs); f=[];uu=[]
    for i in range(len(us)-1):
        for j in range(n-1): q=[i*n+j,(i+1)*n+j,(i+1)*n+j+1,i*n+j+1]; f.append(q); uu.append([uvv[t] for t in q])
    m.add(v,f,matn,uvs=uu)
sh=M()
for n,c,a,b_,z0,z1,h in SHELLS: shell(sh,c,a,b_,z0,z1,h,7,3)
shell(sh,'up',*SPINE[:4],SPINE[4],4,14,.035)
o=to_obj(sh,'shells'); 
fix_islands(o)
# radiator hinge/coolant fittings
for s in (-1,1):
    for k in range(4):
        z=-.60+k*1.72
        for u in (.72,1.45,2.15):
            p=surf('up',s*u,z-.03); n_=surf_n('up',np.array(s*u),np.array(z-.03)); x_,y_,_=frame(n_); cbox(S,p+n_*.03,(.07,.07,.05),'m_alu',.01,np.stack([y_,n_,x_][0:1]+[n_]+[np.cross(y_,n_)],1))
    pts=[(s*.53,z) for z in np.linspace(-.6,4.75,9)]
    tube(S,[surf('up',u,z)+surf_n('up',np.array(u),np.array(z))*.028 for u,z in pts],.02,7,'m_alu')
# --- bay interior details
for L in LEGS:
    S=M(); INST.append(('bay'+L['fa'],S)); x0,x1,z0,z1=L['bay']; s=L['side']
    for z in np.linspace(z0+.35,z1-.35,4): cbox(S,(s*(x0+x1)/2,-.585,z),(x1-x0,.09,.045),'m_grey',.006)
    for x in (x0+.10,x1-.09): tube(S,bend([(s*x,-.66,z0+.02),(s*x,-.66,(z0+z1)/2-.1),(s*(x+.04),-.66,(z0+z1)/2+.1),(s*(x+.04),-.66,z1-.02)],.05),.016,6,'m_hose' if x>1.8 else 'm_alu')
    # trunnion lugs
    a=np.cross(L['d'],[0,0,1.]); a/=np.linalg.norm(a)
    for sg in (-1,1):
        q=L['H']+a*sg*.30; cbox(S,(q[0],(q[1]-.54)/2,q[2]),(.05,abs(q[1]+.54)+.14,.17),'m_ti',.012)
    q=L['C']; cbox(S,(q[0],(q[1]-.54)/2,q[2]),(.12,abs(q[1]+.54)+.08,.10),'m_ti',.012)
S=S0
for z in np.linspace(2.8,5.0,5): cbox(S,(0,.215,z),(1.88,.07,.05),'m_grey',.006)
for s in (-1,1):
    tube(S,[(s*.7,.16,2.5),(s*.7,.16,5.3)],.03,8,'m_alu'); cbox(S,(s*.87,-.45,3.9),(.10,.07,2.7),'m_ti',.01)
    for z in (3.0,4.8): cbox(S,(s*.80,-.45,z),(.10,.16,.14),'m_dark',.012)
empty('capsule_bay',(0,-.55,3.9),(0,-1,0))
# --- airlock interior
lamp=np.array([-1.24,1.18,-3.26]); cbox(S,lamp,(.5,.03,.12),'m_grey',.005); IGL.add([lamp+[a,-.017,b_] for a,b_ in ((-.22,-.045),(.22,-.045),(.22,.045),(-.22,.045))],[[0,1,2,3]],'ig_warm')
cbox(S,(-.80,.50,-3.26),(.06,1.45,.82),'m_white',.02); lathe(S,[(.11,.0),(.11,.03),(.085,.035),(0,.035)],(-.83,.85,-3.26),(-1,0,0),16,'m_sensor'); tube(S,bend([(-.83,.45,-3.45),(-.89,.45,-3.45),(-.89,.45,-3.07),(-.83,.45,-3.07)],.03),.014,7,'m_rail')
for z,sg in ((-3.79,1),(-2.61,-1)):
    cbox(S,(-1.25,.55,z+.04*sg),(.55,.9,.09),'m_grey',.012); cbox(S,(-1.25,.60,z+.09*sg),(.42,.30,.03),'m_white',.008)
    tube(S,bend([(-1.62,.2,z),(-1.62,.2,z+.08*sg),(-1.62,.95,z+.08*sg),(-1.62,.95,z)],.03),.014,7,'m_rail')
cbox(S,(-1.6,-.405,-3.26),(1.45,.03,1.1),'m_dark',.006)
sp=surf('up',u_from_y(-3.26,HATCH['y0'],-1),-3.26); cbox(S,(sp[0]+.12,HATCH['y0']-.005,-3.26),(.22,.03,.86),'m_alu',.006)
# --- cockpit dummy (seat, panel) – hidden when the real cockpit is used
def ib(c,s,m='m_dark',ch=.02,R=None): cbox(INT,c,s,m,ch,R)
rx=lambda a: rot([1,0,0],np.radians(a))
e=EYE
ib(e+[0,-.62,.10],(.50,.12,.52),'m_fabric',.05); ib(e+[0,-.20,.36],(.48,.80,.12),'m_fabric',.05,rx(-10)); ib(e+[0,.17,.40],(.26,.22,.09),'m_fabric',.04,rx(-10)); ib(e+[0,-.95,.2],(.36,.5,.4),'m_grey')
for s in (-1,1): ib(e+[s*.33,-.42,.02],(.08,.05,.42),'m_dark',.02); ib(e+[s*.95,-.60,-.05],(.42,.30,1.3),'m_grey',.04)
ib(e+[0,-.49,-.72],(1.95,.08,.30),'m_dark',.03,rx(8)); ib(e+[0,-.53,-.98],(1.15,.08,.36),'m_dark',.03,rx(14)); ib(e+[0,-.76,-.66],(1.9,.44,.10),'m_dark',.02,rx(-18))
for k,x in enumerate((-.62,0,.62)):
    q=e+np.array([x,-.72,-.595]); R=rx(-18); IGL.add([q+R@np.array([a,b_,.0]) for a,b_ in ((-.24,-.14),(.24,-.14),(.24,.14),(-.24,.14))],[[0,1,2,3]],'ig_scr')
for s in (-1,1): ib(e+[s*.50,-.38,1.36],(.72,1.2,.2),'m_white',.03)

# ================================================================= moving parts
MOV=[]          # (joint, M)
for L in LEGS:
    i=L['i']; H,A,d,s=L['H'],L['A'],L['d'],L['side']; Ln=L['len']; at=lambda t:H+d*Ln*t
    a=np.cross(d,[0,0,1.]); a/=np.linalg.norm(a); f_=np.cross(a,d)       # a: trunnion axis, f_: fore/aft
    m=M(); 
    lathe(m,[(0,-.10),(.07,-.10),(.10,-.06),(.10,.16),(.115,.17),(.115,.22),(.092,.23),(.092,.30)],H,d,18,'m_white')
    lathe(m,[(.092,.30),(.112,.31),(.114,.42),(.108,.52),(.113,.62),(.109,.72),(.112,.80),(.092,.815)],H,d,18,'m_gold' )
    lathe(m,[(.092,.815),(.092,.60*Ln),(.112,.605*Ln),(.112,.645*Ln),(.075,.65*Ln),(.0605,.65*Ln)],H,d,18,'m_white',mats=['m_white','m_ti','m_ti','m_ti','m_ti'])
    tube(m,[H-a*.33,H+a*.33],.055,14,'m_ti')
    for sg in (-1,1):
        tube(m,[H+a*sg*.27,at(.43)+a*sg*.075],.034,9,'m_white'); lathe(m,[(.07,-.03),(.07,.03)],H+a*sg*.27,a,14,'m_ti')
        tube(m,[at(.10)+a*sg*.17,at(.36)-a*sg*.02],.017,6,'m_alu')
    lathe(m,[(.118,.40*Ln),(.13,.405*Ln),(.13,.455*Ln),(.118,.46*Ln)],H,d,18,'m_ti')
    cbox(m,L['P'],(.09,.12,.09),'m_ti',.012,np.stack([a,d,f_],1))
    q=[at(.06)+f_*.11,at(.20)+f_*.135,at(.42)+f_*.15,at(.60)+f_*.135,at(.63)+f_*.10]; tube(m,bend(q,.08,3),.014,6,'m_hose')
    MOV.append((f'gear{i}_leg',m))
    m=M(); lathe(m,[(.060,.655*Ln-L['stroke']-.12),(.060,.90*Ln),(.085,.905*Ln),(.085,.945*Ln),(.060,.955*Ln),(.055,.985*Ln)],H,d,18,'m_chrome',mats=['m_chrome','m_ti','m_ti','m_ti','m_ti'])
    lathe(m,[(0,-.085),(.05,-.07),(.078,-.03),(.078,.03),(.05,.065),(0,.08)],A,(0,1,0),14,'m_ti')
    tube(m,[at(.92)+a*.10,at(.60)+a*.13],.015,7,'m_chrome'); cbox(m,at(.925)+a*.09,(.05,.06,.06),'m_ti',.008,np.stack([a,d,f_],1))
    MOV.append((f'gear{i}_oleo',m))
    m=M(); g=np.array([A[0],GROUND,A[2]])
    lathe(m,[(0,0),(.30,.0),(.38,.03),(.435,.085),(.45,.115),(.445,.128),(.43,.122),(.37,.072),(.20,.052),(.135,.07),(.12,.12),(.095,.165),(.07,.165),(.075,.14),(0,.13)],g,(0,1,0),36,'m_foot',mats=['m_foot']*10+['m_ti']*4)
    for k in range(8):
        t=2*np.pi*(k+.5)/8; c=np.array([np.cos(t),0,np.sin(t)]); w=np.array([-c[2],0,c[0]])*.007; v=[]
        for r_,h_ in ((.125,.05),(.40,.085),(.37,.10),(.125,.115)): v+=[g+c*r_+[0,h_,0]-w,g+c*r_+[0,h_,0]+w]
        m.add(v,[[0,1,3,2],[2,3,5,4],[4,5,7,6],[0,2,4,6],[1,7,5,3]],'m_foot')
    for sg in (-1,1): cbox(m,A+np.array([0,-.02,sg*.095]),(.09,.15,.028),'m_ti',.01)
    tube(m,[A+[0,0,-.12],A+[0,0,.12]],.022,8,'m_alu')
    MOV.append((f'gear{i}_foot',m)); empty(f'foot_{i}',g,(0,-1,0))
    C,P_=L['C'],L['P']; e_=(P_-C); D=np.linalg.norm(e_); e_/=D
    m=M(); lathe(m,[(0,-.05),(.05,-.05),(.05,.05),(.052,.80),(.058,.81),(.058,.86),(.0385,.86)],C,e_,14,'m_white',mats=['m_ti','m_ti','m_white','m_ti','m_ti','m_ti']); MOV.append((f'gear{i}_act0',m))
    mid=(C+P_)/2; m=M(); lathe(m,[(.038,-.42),(.038,.38),(.044,.385),(.044,.42),(.0265,.42)],mid,e_,14,'m_alu'); MOV.append((f'gear{i}_act1',m))
    m=M(); lathe(m,[(.026,-.80),(.026,-.03),(.045,-.03),(.045,.04),(0,.04)],P_,e_,12,'m_chrome',mats=['m_chrome','m_ti','m_ti','m_ti']); MOV.append((f'gear{i}_act2',m))
    # bay door
    x0,x1,z0,z1=L['bay']; MOV.append((f'gear{i}_door',('door',s*x0,s*x1,z0,z1)))
for s,n in ((-1,'L'),(1,'R')): MOV.append((f'capsule_door_{n}',('door',s*CAPS[1],s*.004,CAPS[2],CAPS[3])))
def door(xa,xb,z0,z1,g=.009,t=.05):
    s=np.sign(xa); xa,xb=sorted((xa,xb)); xa+=g; xb-=g; z0+=g; z1-=g; m=M()
    xs=np.linspace(xa,xb,9); zs=np.linspace(z0,z1,5); v=[];u=[]
    for x in xs:
        for z in zs: v.append((x,y_at(z,x,False),z)); u.append(tuple(uv('lo',u_from_x(z,x,'lo'),v_of(z))))
    n=len(zs); f=[[i*n+j,i*n+j+1,(i+1)*n+j+1,(i+1)*n+j] for i in range(len(xs)-1) for j in range(n-1)]
    # outward is -y
    m.add(v,[q[::-1] for q in f],'H',uvs=[[u[k] for k in q[::-1]] for q in f])
    b0=len(m.v); vi=[np.array(p)+[0,t,0] for p in v]; rim=[(i,0) for i in range(9)]+[(8,j) for j in range(1,n)]+[(i,n-1) for i in range(7,-1,-1)]+[(0,j) for j in range(n-2,0,-1)]
    # inner face with raised frame
    m.add(v+vi,[[len(v)+k for k in q] for q in f]+[[a*n+b_,c*n+d_,len(v)+c*n+d_,len(v)+a*n+b_] for (a,b_),(c,d_) in zip(rim,rim[1:]+rim[:1])],'m_bay')
    cx=(xa+xb)/2; yy=np.mean([p[1] for p in vi]); 
    for z in np.linspace(z0+.15,z1-.15,4): cbox(m,(cx,yy+.012,z),((xb-xa)*.86,.035,.05),'m_grey',.006)
    hx=xa if s>0 else xb
    if s==0: hx=xa
    for z in (z0+.35,(z0+z1)/2,z1-.35): cbox(m,(hx+(.05 if hx==xa else -.05),yy+.02,z),(.12,.05,.09),'m_ti',.01)
    return m
MOV=[(j,door(*m[1:]) if isinstance(m,tuple) else m) for j,m in MOV]
# hatch door: patch of the hull with rounded corners
def hdoor():
    g=.012; w=(HATCH['z1']-HATCH['z0'])-2*g; h=HH-2*g; m=M()
    # polar-ish grid: rounded rect rings
    out=rrect(w,h,.16,5); rings=[out*k for k in (1,.97,.8,.55,.28)]; v=[];u=[];vi=[]
    def proj(a,b_):
        z=HC[2]+a; y=(HC+hy*b_)[1]; uu=u_from_y(z,y,-1); return surf('up',uu,z),uu,z
    allp=[p for r in rings for p in r]+[(0,0)]
    for a,b_ in allp:
        p,uu,z=proj(a,b_); v.append(p); u.append(tuple(uv('up',uu,v_of(z)))); vi.append(p-nh*.075)
    n=len(out); f=[]
    for k in range(len(rings)-1):
        for i in range(n): j=(i+1)%n; f.append([k*n+i,k*n+j,(k+1)*n+j,(k+1)*n+i])
    c=len(allp)-1
    for i in range(n): f.append([(len(rings)-1)*n+i,(len(rings)-1)*n+(i+1)%n,c])
    # visible skin: outline subdivided so that the long edges follow the curved hull (the inner shell keeps the coarse outline)
    K=7; fo=[]; fb=[]
    for i in range(n):
        j=(i+1)%n; ns=K if np.linalg.norm(out[j]-out[i])>.3 else 1
        for t in range(ns): fo.append(out[i]*(1-t/ns)+out[j]*(t/ns)); fb.append(vi[i]*(1-t/ns)+vi[j]*(t/ns))
    fo=np.array(fo); nf=len(fo); FV=[];FU=[]
    for k in (1,.97,.8,.55,.28,0):
        for a,b_ in (fo*k if k else [(0,0)]): p,uu,z=proj(a,b_); FV.append(p); FU.append(tuple(uv('up',uu,v_of(z))))
    F_=[[k*nf+i,k*nf+(i+1)%nf,(k+1)*nf+(i+1)%nf,(k+1)*nf+i] for k in range(4) for i in range(nf)]+[[4*nf+i,4*nf+(i+1)%nf,5*nf] for i in range(nf)]
    m.add(FV,F_,'H',uvs=[[FU[t] for t in q] for q in F_])
    m.add(FV[:nf]+fb,[[i,nf+i,nf+(i+1)%nf,(i+1)%nf] for i in range(nf)],'H',uvs=[[FU[i],FU[i],FU[(i+1)%nf],FU[(i+1)%nf]] for i in range(nf)])
    N=len(v)
    m.add(v+vi,[[N+t for t in q[::-1]] for q in f]+[[i,N+i,N+(i+1)%n,(i+1)%n] for i in range(n)],'m_white')
    Rm=np.stack([hx,hy,-nh],1); ic=HC-nh*.105
    lathe(m,[(.16,0),(.16,.03),(.135,.035),(0,.035)],ic+hy*.42,-nh,20,'m_ti',mats=['m_ti','m_ti','m_sensor'])
    for b_ in (-.45,.02): cbox(m,ic+hy*b_,(.62,.05,.05),'m_grey',.01,Rm)
    tube(m,bend([ic+hx*-.22+hy*-.2,ic+hx*-.22+hy*-.2-nh*.08,ic+hx*.22+hy*-.2-nh*.08,ic+hx*.22+hy*-.2],.03),.015,8,'m_rail')
    for sg in (-1,1):
        for b_ in (-.55,-.2,.2,.55): cbox(m,ic+hx*sg*.42+hy*b_,(.07,.10,.045),'m_ti',.01,Rm)
    # outside handle + window
    oc=HC+hy*.40; p,uu,z=proj(0,.40); lathe(m,[(.155,-.02),(.155,.018),(.12,.024),(.118,-.004),(0,-.004)],p+nh*.024,nh,24,'m_ti',mats=['m_ti','m_ti','m_ti','m_sensor'])
    p,uu,z=proj(.18,-.12); cbox(m,p+nh*.03,(.26,.05,.03),'m_rail',.012,np.stack([hx,hy,nh],1)); cbox(m,p+nh*.01,(.34,.12,.02),'m_ti',.008,np.stack([hx,hy,nh],1))
    for b_ in (-.55,.55): q=HC+hy*b_-hx*(w/2-.02); cbox(m,q-nh*.03,(.14,.12,.05),'m_ti',.012,np.stack([hx,hy,nh],1))
    return m
MOV.append(('hatch_door',hdoor()))
def ladder():
    A_,B_=M(),M(); mid=(LT+LB)/2; w=.20; zc=LT[2]
    for s in (-1,1):
        z=np.array([0,0,s*w]); tube(A_,bend([LK+z,LT+z+[.05,.02,0],LT+z+LD*.08,mid+z-LD*.02],.10,4),.021,9,'m_alu'); tube(B_,[mid+z+LD*.02,LB+z-LD*.03],.019,9,'m_alu')
        cbox(A_,mid+z-LD*.05+LN*.02,(.05,.09,.035),'m_ti',.008,np.stack([LN,LD,[0,0,1]],1)); cbox(B_,mid+z+LD*.05+LN*.02,(.05,.09,.035),'m_ti',.008,np.stack([LN,LD,[0,0,1]],1))
        cbox(B_,LB+z-LD*.02,(.09,.03,.08),'m_rubber',.01)
        # stand-off against hull
        tube(A_,[mid+z-LD*.25,mid+z-LD*.25+LN*.20],.014,7,'m_alu'); lathe(A_,[(.03,0),(.03,.02),(0,.02)],mid+z-LD*.25+LN*.20,LN,10,'m_rubber')
    tube(A_,[LK-[0,0,w+.05],LK+[0,0,w+.05]],.025,10,'m_ti')
    Lh=np.linalg.norm(LB-LT); R=np.stack([LN,LD,np.cross(LN,LD)],1)
    for k in range(9):
        t=.14+k*.29
        if t>Lh-.02: break
        tgt=A_ if t<Lh/2 else B_; cbox(tgt,LT+LD*t,(.055,.022,2*w),'m_rail',.007,R)
    return A_,B_
la,lb=ladder(); MOV+= [('ladder_a',la),('ladder_b',lb)]
for s in (-1,1): cbox(S,LK+[.0,-.03,s*.29],(.10,.12,.05),'m_ti',.012)

# ================================================================= objects
to_obj(S,'mech_static')
for k,(g_,m_) in enumerate(INST): o=to_obj(m_,f'mech_i{k}_{g_}'); o['inst']=g_
to_obj(INT,'interior_dummy'); 
def simple(m,name):
    return to_obj(m,name)
simple(G,'engine_glow'); simple(LGT,'light_land'); simple(NAV,'light_nav'); simple(IGL,'interior_glow'); to_obj(glass,'canopy_glass')
byj={}
import re
for j,m in MOV:
    o=to_obj(m,'mv_'+j,joint=j); q=re.match(r'gear(\d)_(\w+)',j)
    if q: o['inst']='gear_'+q[2]+(LEGS[int(q[1])]['fa'] if q[2] in ('door','leg','oleo','act0','act1') else '')+(str(LEGS[int(q[1])]['side']) if q[2]=='door' else '')

empty('eva_spawn',(LB[0]-.60,GROUND,LB[2]),(-1,0,0)); empty('cockpit_eye',EYE,(0,0,-1)); empty('cam_target',(0,.15,-.6),(0,0,-1)); empty('dock_port',(0,o_:=y_at(DOCK[1],0)+.40,DOCK[1]),(0,1,0))
import json; json.dump(EMP,open(W+'/empties.json','w'),indent=1)

# fix per-island orientation of open mech meshes: outward recalculation per loose part
for ob in bpy.data.objects:
    if ob.name.startswith(('mech_','interior_dummy','mv_')):
        b=bmesh.new(); b.from_mesh(ob.data); hidx=[k for k,mm in enumerate(ob.data.materials) if mm.name=='H']
        fs=[f for f in b.faces if f.material_index not in hidx]
        kl=b.faces.layers.int['keep']
        bmesh.ops.recalc_face_normals(b,faces=[f for f in fs if not f[kl]]); b.normal_update()
        for f in fs:
            c=b2g(np.array(f.calc_center_median())); n=b2g(np.array(f.normal)); nm=ob.data.materials[f.material_index].name
            if ob.name.startswith('mech_static') and nm in('m_gold','m_silver') and 6.75<c[2]<6.99 and abs(n[2])>.5 and len(f.verts)==4 and n[2]<0 and min(np.hypot(c[0]-ex,c[1]-ey) for ex,ey in ENG)>.0 and f.calc_area()>.004: f.normal_flip()
        b.to_mesh(ob.data); b.free()
# canopy frame uv + merge F into H
def frame_uv():
    me=hull.data; names=[m.name for m in me.materials]; fi=names.index('F'); uvl=me.uv_layers['UVMap'].data
    ks=['centre','quarter_R','quarter_L','side_R','side_L','roof']; NN=np.array([PL[k][0] for k in ks]); ext={}
    for p in me.polygons:
        if p.material_index!=fi: continue
        n=b2g(np.array(p.normal)); k=ks[int(np.argmax(NN@n))]; nn,dd=PL[k]
        uh=np.cross([0,1,0],nn) if k!='roof' else np.array([1.,0,0]); uh/=np.linalg.norm(uh); vv=np.cross(nn,uh)
        ox,oy,w,h=CH[k]; org={'centre':(0,.7,-6.8),'quarter_R':(.95,.7,-6.55),'quarter_L':(-.95,.7,-6.55),'side_R':(1.4,.7,-5.55),'side_L':(-1.4,.7,-5.55),'roof':(0,1.55,-5.2)}[k]
        for li in p.loop_indices:
            q=b2g(np.array(me.vertices[me.loops[li].vertex_index].co))-np.array(org); a,b_=q@uh,q@vv
            if k.startswith('side'): a,b_=b_,a
            e=ext.setdefault(k,[9,-9,9,-9]); e[0]=min(e[0],a);e[1]=max(e[1],a);e[2]=min(e[2],b_);e[3]=max(e[3],b_)
            uvl[li].uv=((ox+w/2+a)/AM,(oy+h/2+b_)/AM)
        p.material_index=names.index('H')
    for k,e in ext.items(): print('facet',k,np.round(e,2),'chart',np.round(CH[k][2:],2))
frame_uv()
bpy.ops.wm.save_as_mainfile(filepath=W+'/geo.blend',compress=True)
tot=0
for ob in bpy.data.objects:
    if ob.type=='MESH':
        ob.data.calc_loop_triangles(); t=len(ob.data.loop_triangles); tot+=t
        if t>800: print(ob.name,t)
print('TOTAL tris',tot)
