"""Kormoran – analytic hull definition (glTF axes: +X starboard, +Y up, nose -Z, metres)."""
import numpy as np, json, os
from scipy.interpolate import PchipInterpolator as P

Z0, Z1 = -9.5, 7.2           # nose tip, aft bulkhead plane
HERE = os.path.dirname(os.path.abspath(__file__))

# station table:   z      w     yb     yc     yt    nl   nu
ST = np.array([
 [-9.5,  0.00, -0.62, -0.62, -0.62, 2.2, 2.0],
 [-9.42, 0.42, -0.86, -0.61, -0.40, 2.2, 2.0],
 [-9.2,  0.77, -1.02, -0.60, -0.22, 2.4, 2.0],
 [-8.7,  1.17, -1.18, -0.58, -0.02, 2.8, 2.0],
 [-8.0,  1.52, -1.29, -0.55,  0.17, 3.3, 1.95],
 [-7.2,  1.83, -1.36, -0.53,  0.36, 3.8, 1.85],
 [-6.4,  2.07, -1.40, -0.52,  0.66, 4.2, 1.66],
 [-5.4,  2.32, -1.42, -0.50,  1.10, 4.5, 1.55],
 [-4.2,  2.55, -1.42, -0.48,  1.62, 4.6, 1.80],
 [-2.0,  2.81, -1.42, -0.45,  1.84, 4.6, 2.10],
 [ 1.0,  3.00, -1.42, -0.42,  1.88, 4.6, 2.25],
 [ 4.0,  3.10, -1.40, -0.40,  1.80, 4.6, 2.35],
 [ 6.0,  3.08, -1.28, -0.38,  1.68, 4.4, 2.40],
 [ 7.2,  2.98, -1.14, -0.36,  1.55, 4.2, 2.45]])
_s = np.sqrt(ST[:,0]-Z0)
_f = [P(_s, ST[:,i]) for i in range(1,7)]
def prof(z):
    s = np.sqrt(np.clip(np.asarray(z,float)-Z0,0,None))
    return [f(s) for f in _f]           # w,yb,yc,yt,nl,nu

def section(z, n=400):
    """dense right half section: lower (belly centre -> chine), upper (chine -> top centre)"""
    w,yb,yc,yt,nl,nu = [float(v) for v in prof(z)]
    a = np.linspace(0,np.pi/2,n)
    s,c = np.sin(a),np.cos(a)
    lo = np.stack([w*s**(2/nl), yc-(yc-yb)*c**(2/nl)],1)
    up = np.stack([w*c**(2/nu), yc+(yt-yc)*s**(2/nu)],1)
    return lo,up

def resample(p, m):
    d = np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]
    t = np.linspace(0,d[-1],m)
    return np.stack([np.interp(t,d,p[:,0]),np.interp(t,d,p[:,1])],1), d[-1]

def x_at(z,y):
    """half width of the hull at height y (upper part or lower part)"""
    w,yb,yc,yt,nl,nu = [float(v) for v in prof(z)]
    if y>=yc: t=min(1,(y-yc)/(yt-yc)); return w*(1-t**nu)**(1/nu)
    t=min(1,(yc-y)/(yc-yb)); return w*(1-t**nl)**(1/nl)
def y_at(z,x,top=True):
    w,yb,yc,yt,nl,nu = [float(v) for v in prof(z)]
    t=min(1,abs(x)/w)
    return yc+(yt-yc)*(1-t**nu)**(1/nu) if top else yc-(yc-yb)*(1-t**nl)**(1/nl)

# ---------------------------------------------------------------- canopy
EYE = np.array([0,0.95,-5.6])
SILL, HEAD = 0.50, 1.44
P0,P1,P2 = np.array([0.60,SILL,-6.95]),np.array([1.27,SILL,-6.38]),np.array([1.70,SILL,-5.25])
Q0 = np.array([0.47,HEAD,-6.33])
def plane(a,b,c,out):
    n=np.cross(b-a,c-a); n/=np.linalg.norm(n)
    if n@np.asarray(out,float)<0: n=-n
    return n, float(n@a)
def meet(*pl):
    return np.linalg.solve(np.array([p[0] for p in pl]),np.array([p[1] for p in pl]))
mir = lambda p: np.array([-p[0],p[1],p[2]])
PL = {}
PL['centre'] = plane(P0,mir(P0),Q0,(0,0,-1))
PL['quarter_R'] = plane(P0,P1,Q0,(1,0,-1))
nq,dq = PL['quarter_R']
Q1 = np.array([0.99,HEAD,(dq-nq[0]*.99-nq[1]*HEAD)/nq[2]])
PL['side_R'] = plane(P1,P2,Q1,(1,0,0))
PL['roof'] = plane(Q0,mir(Q0),np.array([0,1.67,-4.1]),(0,1,0))
for k in ('quarter','side'):
    n,d = PL[k+'_R']; PL[k+'_L']=(n*np.array([-1,1,1]),d)
BOT = (np.array([0,-1.,0]), 0.35)         # y = -0.35
AFT = (np.array([0,0,1.]), -4.0)

def facet_inset(name, edges, inset):
    """polygon on plane `name` bounded by planes `edges` (cyclic), each edge moved inwards by inset[i]"""
    n,d = PL[name] if isinstance(name,str) else name
    u=np.cross([0,1,0],n);
    if np.linalg.norm(u)<1e-3: u=np.array([1.,0,0])
    u/=np.linalg.norm(u); v=np.cross(n,u)
    o=n*d
    L=[]
    for (en,ed),ins in zip(edges,inset):
        a=np.array([en@u,en@v]); l=np.linalg.norm(a)
        L.append((a/l,(ed-en@o)/l-ins))
    pts=[]
    for i in range(len(L)):
        a,b=L[i],L[(i+1)%len(L)]
        q=np.linalg.solve(np.array([a[0],b[0]]),np.array([a[1],b[1]])); pts.append(o+u*q[0]+v*q[1])
    return np.array(pts)
hor=lambda y,s: (np.array([0,s,0.]), s*y)
FR=0.055       # half mullion width
PANES={}
PANES['centre']=facet_inset('centre',[hor(SILL,-1),PL['quarter_R'],PL['roof'],PL['quarter_L']],[.045,FR,.06,FR])
PANES['quarter_R']=facet_inset('quarter_R',[hor(SILL,-1),PL['side_R'],PL['roof'],PL['centre']],[.045,FR,.06,FR])
PANES['side_R']=facet_inset('side_R',[hor(SILL+.02,-1),(np.array([0,0,1.]),-5.32),PL['roof'],PL['quarter_R']],[.045,0,.06,FR])
rz=lambda z,s:(np.array([0,0,s*1.]),s*z)
PANES['overhead']=facet_inset('roof',[rz(-6.13,-1),(np.array([1.,0,0]),.46),rz(-5.38,1),(np.array([-1.,0,0]),.46)],[0,0,0,0])
for k in ('quarter','side'): PANES[k+'_L']=PANES[k+'_R']*np.array([-1,1,1])
ORDER=['side_L','quarter_L','centre','quarter_R','side_R','overhead']

def dump_canopy():
    out={'_comment':'Kormoran canopy. Metres, ship axes (+X starboard, +Y up, -Z forward). Corner coords are RELATIVE to cockpit_eye. '
         'corners = visible glass opening, planar polygon. glass outer face is recessed glass_recess_m behind the frame outer face (along -normal). '
         'frame_thickness_m = depth of the mullions; interior frame plane = outer plane shifted inwards by that.',
         'cockpit_eye_ship':EYE.tolist(),'glass_recess_m':0.03,'frame_thickness_m':0.09,'mullion_width_m':2*FR,
         'interior_envelope_rel':{'floor_y':-1.32,'x_half_at_sill':1.42,'aft_bulkhead_z':1.55,'note':'cavity in the exterior model that must hide the interior; keep interior geometry inside'},
         'panes':[]}
    for k in ORDER:
        n,d=PL['roof' if k=='overhead' else k]
        c=PANES[k]
        nn=np.cross(c[1]-c[0],c[2]-c[0])
        if nn@n<0: c=c[::-1]
        out['panes'].append({'name':k,'normal_out':np.round(n,5).tolist(),'corners':np.round(c-EYE,4).tolist()})
    # structural ring vertices (theoretical facet edges)
    out['ring_sill_rel']=[np.round(p-EYE,4).tolist() for p in (mir(P2),mir(P1),mir(P0),P0,P1,P2)]
    q2=meet(PL['side_R'],PL['roof'],rz(-5.25,1))
    q0=meet(PL['centre'],PL['quarter_R'],PL['roof']); q1=meet(PL['quarter_R'],PL['side_R'],PL['roof'])
    out['ring_head_rel']=[np.round(p-EYE,4).tolist() for p in (mir(q2),mir(q1),mir(q0),q0,q1,q2)]
    json.dump(out,open(HERE+'/canopy.json','w'),indent=1)


# ---------------------------------------------------------------- loft + charts
ZC=-9.12                                   # nose cap seam
def stations():
    a=ZC+(np.linspace(0,1,15)**1.35)*(-7.0-ZC)
    b=np.linspace(-7.0,-4.0,15)[1:]; c=np.linspace(-4.0,Z1,30)[1:]
    return np.r_[a,b,c]
ZS=stations(); NLO,NUP=17,25               # points per half ring
_n=600
_zf=np.unique(np.r_[ZC+(np.linspace(0,1,120)**1.5)*2.5, np.linspace(ZC+2.5,Z1,220)])
_LO=[];_UP=[];_SL=[];_SU=[]
for z in _zf:
    lo,up=section(z,_n)
    p,l=resample(lo,201); _LO.append(p); _SL.append(l)
    p,l=resample(up[::-1],201); _UP.append(p); _SU.append(l)      # from top centre to chine
_LO=np.array(_LO);_UP=np.array(_UP);_SL=np.array(_SL);_SU=np.array(_SU)
def _cum(G):
    p=np.concatenate([G,np.repeat(_zf[:,None,None],G.shape[1],1)],2)
    d=np.linalg.norm(np.diff(p,axis=0),axis=2).mean(1); return np.r_[0,np.cumsum(d)]
_VV=(_cum(_LO)+_cum(_UP))/2
VMAX=_VV[-1]; SLMAX=_SL.max(); SUMAX=_SU.max()
v_of=lambda z: np.interp(z,_zf,_VV)
z_of=lambda v: np.interp(v,_VV,_zf)
def half_arc(chart,z): return np.interp(z,_zf,_SL if chart=='lo' else _SU)
def surf(chart,u,z):
    """point on hull. chart 'lo' (u from belly centreline) / 'up' (u from top centreline), + = starboard"""
    u=np.asarray(u,float); z=np.asarray(z,float); u,z=np.broadcast_arrays(u,z)
    G=_LO if chart=='lo' else _UP; S=_SL if chart=='lo' else _SU
    fi=np.interp(z,_zf,np.arange(len(_zf))); i=np.clip(fi.astype(int),0,len(_zf)-2); f=fi-i
    s=S[i]*(1-f)+S[i+1]*f
    t=np.clip(np.abs(u)/s,0,1)*200; j=np.clip(t.astype(int),0,199); g=t-j
    q=lambda ii: G[ii,j]*(1-g)[...,None]+G[ii,j+1]*g[...,None]
    p=q(i)*(1-f)[...,None]+q(i+1)*f[...,None]
    return np.stack([p[...,0]*np.where(u<0,-1,1),p[...,1],z],-1)
def surf_n(chart,u,z,e=.02):
    z=np.clip(z,ZC+e,Z1-e)
    s=half_arc(chart,z); u=np.clip(u,-s+e,s-e)
    a=surf(chart,u+e,z)-surf(chart,u-e,z); b=surf(chart,u,z+e)-surf(chart,u,z-e)
    n=np.cross(b,a) if chart=='lo' else np.cross(a,-b)
    n=n/np.linalg.norm(n,axis=-1,keepdims=True)
    # orient outward
    p=surf(chart,u,z); c=np.stack([p[...,0]*0,p[...,1]*0-.1,p[...,2]],-1)
    sg=np.where(((p-c)*n).sum(-1)<0,-1,1); return n*sg[...,None]
def u_from_y(z,y,side,chart='up'):
    G=surf(chart,np.linspace(0,half_arc(chart,z),400),z); 
    k=np.argmin(abs(G[:,1]-y)) if chart=='lo' else np.argmin(abs(G[:,1]-y))
    return side*np.linspace(0,half_arc(chart,z),400)[k]
def u_from_x(z,x,chart):
    us=np.linspace(0,half_arc(chart,z),400); G=surf(chart,us,z); return np.sign(x)*np.interp(abs(x),G[:,0],us)

# ---------------------------------------------------------------- atlas (metres -> uv)
ATLAS=4096; SC=203.0; AM=ATLAS/SC          # px per metre, atlas edge in metres
M_=0.06
CH={}
CH['lo']=(M_+SLMAX, M_, )                  # origin (u=0,v=0) position in atlas metres
CH['up']=(3*M_+2*SLMAX+SUMAX, M_)
XR=5*M_+2*SLMAX+2*SUMAX                    # start of the right strip
def uv(chart,u,v):
    ox,oy=CH[chart][:2]; return np.stack([(ox+np.asarray(u))/AM,(oy+np.asarray(v))/AM],-1)
# planar charts: name -> (origin atlas m, w, h)
def _strip():
    y=M_; x=XR
    W=AM-XR-M_
    def put(n,w,h):
        nonlocal y
        assert w<=W+1e-6,(n,w,W); CH[n]=(x,y,w,h); y+=h+M_
    for n in ('finR_out','finR_in','finL_out','finL_in'): put(n,3.62,2.06)
    put('cap',2.0,1.66)
    put('roof',2.3,2.55)
    # canopy facets, two per row
    yy=y
    for a,b in (('quarter_R','quarter_L'),('side_R','side_L')):
        CH[a]=(x,yy,1.45,1.9); CH[b]=(x+1.5,yy,1.45,1.9); yy+=1.95
    CH['centre']=(x,yy,1.5,1.9); yy+=1.95
    global STRIP_END; STRIP_END=yy
    y0=M_*2+VMAX+M_
    CH['flap_lo']=(M_,y0,4.8,AM-y0-M_); CH['flap_up']=(M_*2+4.8,y0,4.8,AM-y0-M_)
    CH['misc']=(M_*3+9.6,y0,5.0,AM-y0-M_)
_strip()

# ---------------------------------------------------------------- features
GROUND=-3.0
_m=np.array([-1.,1,1])
LEGS=[]   # hinge, ankle extended, ankle stowed, bay (x0,x1,z0,z1)
for i,(sx,fa) in enumerate(((-1,'f'),(1,'f'),(-1,'a'),(1,'a'))):
    m=np.array([sx,1.,1.])
    if fa=='f': H,A,S,B=(1.60,-0.96,-5.15),(2.72,-2.78,-5.45),(1.60,-1.04,-3.36),(1.16,2.05,-5.45,-2.86)
    else:       H,A,S,B=(2.14,-0.94, 5.25),(3.72,-2.78, 5.70),(2.14,-1.00, 3.20),(1.70,2.60, 2.70, 5.55)
    LEGS.append(dict(i=i,side=sx,fa=fa,H=np.array(H)*m,A=np.array(A)*m,S=np.array(S)*m,bay=B))
LIFT=[(-1.45,-2.2),(1.45,-2.2),(-1.5,1.65),(1.5,1.65)]; LIFT_R=0.46
CAPS=(-0.95,0.95,2.45,5.35)
HATCH=dict(z0=-3.76,z1=-2.76,y0=-0.40,y1=1.12)
ENG=[(-1.75,0.12),(0.0,0.24),(1.75,0.12)]; ENG_EXIT=9.5; ENG_R=0.76
RCS=[]   # name, chart, u, z, dir, r
def _rc():
    for s,L in ((-1,'L'),(1,'R')):
        d=lambda x,y,z=0: np.array([s*x,y,z])/np.linalg.norm([x,y,z])
        RCS.append((f'rcs_nose_{L}_side','up',u_from_y(-8.02,-.30,s),-8.02,d(1,.12),.095))
        RCS.append((f'rcs_nose_{L}_up','up',u_from_y(-7.66,-.18,s),-7.66,d(.5,.86),.095))
        RCS.append((f'rcs_nose_{L}_down','lo',u_from_y(-7.84,-.86,s,'lo'),-7.84,d(.62,-.78),.095))
        RCS.append((f'rcs_nosetop_{L}_fwd','up',s*.30,-8.74,d(.12,.42,-.9),.085))
        RCS.append((f'rcs_nosetop_{L}_up0','up',s*.27,-8.32,d(.16,.98,-.1),.085))
        RCS.append((f'rcs_nosetop_{L}_up1','up',s*.27,-8.04,d(.16,.98,-.1),.085))
        RCS.append((f'rcs_mid_{L}_up','up',u_from_y(2.92,.42,s),2.92,d(.55,.83),.095))
        RCS.append((f'rcs_mid_{L}_down','lo',u_from_y(2.35,-1.02,s,'lo'),2.35,d(.55,-.83),.095))
_rc()
RCS_POD=[]  # aft pods (mech part): name, exit position, dir
for s,L in ((-1,'L'),(1,'R')):
    RCS_POD+= [(f'rcs_aft_{L}_side',(s*3.03,.12,7.62),(s,0,0)),(f'rcs_aft_{L}_up',(s*2.80,.62,7.62),(s*.17,.985,0)),
               (f'rcs_aft_{L}_down',(s*2.80,-.42,7.62),(s*.17,-.985,0)),(f'rcs_aft_{L}_aft',(s*2.80,.12,8.02),(0,0,1))]
# raised shells on the hull: name, chart, u0,u1,z0,z1,height
SHELLS=[]
for s in (-1,1):
    for k in range(3):
        z0=-0.55+k*1.72
        a,b=sorted((s*.62,s*2.28)); SHELLS.append((f'rad{k}{"L" if s<0 else "R"}','up',a,b,z0,z0+1.62,.055))
DOCK=(0.0,-2.25)
LIGHT_LAND=[(-.62,-8.42),(.62,-8.42)]     # u on 'lo', z
SPINE=(-.40,.40,-1.05,6.9,.07)

if __name__=='__main__':
    dump_canopy()
    for k in ORDER:
        c=PANES[k]-EYE
        az=np.degrees(np.arctan2(c[:,0],-c[:,2])); el=np.degrees(np.arctan2(c[:,1],np.hypot(c[:,0],c[:,2])))
        print(k,np.round(c,2).tolist(),'az',az.round(),'el',el.round())
    for p in (P0,P1,P2): print('sill',p,'hull x',x_at(p[2],SILL),'yt',prof(p[2])[3])
    print('hull w at -5.3 y1.44',x_at(-5.3,1.3))

    n,d=PL['side_R']
    for z in (-6.3,-6,-5.7,-5.32):
        print(z,[(y,round((d-n[1]*y-n[2]*z)/n[0]-x_at(z,y),3)) for y in (.45,.55,.7,.9) if y<prof(z)[3]])
    n,d=PL['quarter_R']

    print('VMAX',VMAX,'SL',SLMAX,'SU',SUMAX,'AM',AM,'XR',XR,'strip end',STRIP_END, 'flap h',CH['flap_lo'])
    for r in RCS: 
        p=surf(r[1],r[2],r[3]); print(r[0],p.round(2),surf_n(r[1],r[2],r[3]).round(2))
