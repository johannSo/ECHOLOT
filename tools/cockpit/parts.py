"""Instrument components: every call paints on the panel canvas AND adds the geometry on top of it."""
from atlas import *
g=Geo()
def quaduv(c,x,y,w,h): return [c.uv(x-w/2,y-h/2),c.uv(x+w/2,y-h/2),c.uv(x+w/2,y+h/2),c.uv(x-w/2,y+h/2)]
_cap={}
def cap(t,w,h,bg=(28,29,30),fg=LEG,size=None,f='C',rough=.45,line=None,leg=255,px=2100,key=None):
    """small legend tile, cached"""
    k=(t,w,h,bg,fg,key)
    if k in _cap: return _cap[k]
    c=Canvas(w,h,px=px,bg=bg,rough=rough,wear=.6)
    if line: c.rect(0,0,w*.86,h*.86,line=line,lw=.0005,r=.001)
    n=len(t.split('\n')); s=size or min(h*.62/n,.006)
    while c.tw(t,s,f)>w*.88: s*=.94
    if t: c.text(0,0,t,s,f=f,col=fg,leg=leg)
    c.done(); _cap[k]=quaduv(c,0,0,w-.0004,h-.0004); return _cap[k]
def key(x,y,z,w,h,d,uv,mat='sw:black',tap=.0012,node=None,topmat='atlas'):
    a,b=w/2,h/2; v=[(x-a,y-b,z),(x+a,y-b,z),(x+a,y+b,z),(x-a,y+b,z)]; a-=tap;b-=tap; v+=[(x-a,y-b,z+d),(x+a,y-b,z+d),(x+a,y+b,z+d),(x-a,y+b,z+d)]
    g.add(v,[[0,1,5,4],[1,2,6,5],[2,3,7,6],[3,0,4,7]],mat)
    with g.at((0,0,0),node=node): g.add(v[4:],[[0,1,2,3]],topmat,uv=[uv])
class Panel(Canvas):
    def __init__(s,name,w,h,o,R,**k): super().__init__(w,h,name=name,**k); s.o=np.asarray(o,float); s.Rm=np.asarray(R,float); s.pl=[]
    def fr(s,z=0,**k): return g.at(s.o+s.Rm@A(0,0,z),s.Rm,**k)
    def z(s,x,y): return max([q[4] for q in s.pl if abs(x-q[0])<=q[2]/2 and abs(y-q[1])<=q[3]/2],default=0.)
    def face(s,screws=True,d=.006,mat='sw:grey',n=None):
        w,h=s.w,s.h
        if s.name in ('haupt',) or s.name.startswith('fluegel'):
            with s.fr(): g.box((0,0,-d/2),(w,h,d),mat,0,host=True)
            return s
        with s.fr():
            g.add([(-w/2,-h/2,0),(w/2,-h/2,0),(w/2,h/2,0),(-w/2,h/2,0)],[[0,1,2,3]],'atlas',uv=[quaduv(s,0,0,w,h)],host=True)
            if d: v=[(x,y,z) for z in (-d,0) for x,y in ((-w/2,-h/2),(w/2,-h/2),(w/2,h/2),(-w/2,h/2))]; g.add(v,[[0,1,5,4],[1,2,6,5],[2,3,7,6],[3,0,4,7]],mat)
        if screws:
            m=.007; nx=max(2,int(round(w/.13))+1); ny=max(2,int(round(h/.13))+1)
            for i in range(nx):
                for j in range(ny):
                    x,y=-w/2+m+(w-2*m)*i/(nx-1),-h/2+m+(h-2*m)*j/(ny-1)
                    if (i in(0,nx-1) or j in(0,ny-1)) and not any(abs(x-q[0])<q[2]/2+.005 and abs(y-q[1])<q[3]/2+.005 for q in s.pl): s.screw(x,y,.0033,2)
        return s
    def plate(s,x,y,w,h,z=.0018,title=None,tone=0,screws=True,ts=.0058):
        c=tuple(int(q+tone) for q in PG); s.shader(x,y-.0012,w+.004,h+.004,.45); s.unshade(x,y,w,h); s.rect(x,y,w,h,fill=c,r=.0008); s.pl.append((x,y,w,h,z))
        with s.fr():
            a,b=w/2,h/2; v=[(x+p,y+q,zz) for zz in (0,z) for p,q in ((-a,-b),(a,-b),(a,b),(-a,b))]; g.add(v,[[0,1,5,4],[1,2,6,5],[2,3,7,6],[3,0,4,7]],'sw:grey'); g.add(v[4:],[[0,1,2,3]],'atlas',uv=[quaduv(s,x,y,w,h)])
        s.rect(x,y,w,h,line=(128,134,135),lw=.0005)
        if screws:
            for p in (-1,1):
                for q in (-1,1): s.screw(x+p*(w/2-.0055),y+q*(h/2-.0055),.0026,2)
        if title: s.text(x,y+h/2-.0066,title,ts,'CB')
        return s
    def label(s,x,y,t,top=True,size=.0047):
        n=len(t.split('\n')); s.text(x,y+(1 if top else -1)*(.0150+.0021*(n-1)),t,size)
    # ---- switches
    def toggle(s,x,y,up='',dn='',st=1,mid=None,cover=False,tip='white'):
        z=s.z(x,y); s.shade(x,y-.002,.0098,.0098,.42); s.circ(x,y,.0068,fill=(52,54,54))
        if up: s.label(x,y,up)
        if dn: s.label(x,y,dn,False)
        if mid: s.text(x-.011,y,mid,.003,anchor='rm')
        with s.fr(z):
            g.lathe([(.0062,0),(.0062,.003),(.0038,.0044),(0,.0046)],'sw:steel',6,(x,y,0),(0,0,1),phase=rng.random())
            a=.33*st; d=A(0,np.sin(a),np.cos(a)); g.lathe([(.0017,.003),(.0026,.0165),(.0031,.0195),(.0021,.0222),(0,.0227)],None,6,(x,y,0),d,mats=['sw:chrome','sw:'+tip,'sw:'+tip,'sw:'+tip])
            if cover:
                w,h,q=.0165,.027,.0245; op=st>0
                R=np.eye(3) if not op else rot((1,0,0),-1.75); 
                with g.at((x,y+.0145,.002),R):
                    v=[(-w/2,-h,0),(w/2,-h,0),(w/2,0,0),(-w/2,0,0),(-w/2,-h*.93,q*.72),(w/2,-h*.93,q*.72),(w/2,-.002,q),(-w/2,-.002,q)]
                    g.add(v,[[0,1,5,4],[1,2,6,5],[2,3,7,6],[3,0,4,7],[4,5,6,7]],'sw:red'); g.add([(a_*.86,b_*.94-.001,c_*.93) for a_,b_,c_ in v],[[4,5,1,0],[5,6,2,1],[6,7,3,2],[7,4,0,3],[7,6,5,4]],'sw:red')
                g.box((x,y+.0155,.003),(.017,.005,.006),'sw:steel',.001)
    def loops(s,xs,y,h=.0115,d=.0215):
        """chrome wicket guards standing between the switches of a row"""
        z=s.z(np.mean(xs),y)
        for x in xs:
            s.shader(x,y,.004,2*h+.004,.55)
            with s.fr(z): g.tube([(x,y+a,b) for a,b in ((-h,0),(-h,d*.62),(-h*.62,d*.97),(h*.62,d*.97),(h,d*.62),(h,0))],.00155,'sw:chrome',4,cap=False)
    def row(s,x,y,items,dx=.031,title=None,guard=True,ty=.0285,ts=.0050):
        """items: (kind,up,down,state) ; kind t toggle, c covered, n toggle without guards"""
        xs=[x+i*dx for i in range(len(items))]
        for q,xx in zip(items,xs):
            if q is None: continue
            k,u,d,*st=q; s.toggle(xx,y,u,d,st[0] if st else 1,cover=k=='c',tip=st[1] if len(st)>1 else 'white')
        if guard:
            l=set(); 
            for q,xx in zip(items,xs):
                if q is not None and q[0]=='t': l|={round(xx-dx/2,5),round(xx+dx/2,5)}
            if l: s.loops(sorted(l),y)
        if title: s.bracket(xs[0]-dx*.45,xs[-1]+dx*.45,y+ty,title,ts)
    def breaker(s,x,y,t='',st=1,amp='3'):
        z=s.z(x,y); s.shade(x,y,.0085,.0085,.42); s.circ(x,y,.0072,fill=(38,39,40))
        if t: s.text(x,y+.0118,t,.0040)
        with s.fr(z):
            h=.0072 if st else .0125; g.lathe([(.0066,0),(.0066,.0022),(.0046,.0028)],'sw:steel',7,(x,y,0),(0,0,1)); pr=[(.0040,.002),(.0040,h),(.0033,h+.0012),(0,h+.0012)]; m=['sw:black']*3
            if not st: pr=[(.0040,.002),(.0040,.0062),(.0040,h),(.0033,h+.0012),(0,h+.0012)]; m=['sw:white','sw:black','sw:black','sw:black']
            g.lathe(pr,None,7,(x,y,0),(0,0,1),mats=m)
    def knob(s,x,y,t='',pos=(),a=0.,r=.0105,size=.0050):
        z=s.z(x,y); s.shade(x,y-.002,r*1.45,r*1.45,.42); n=len(pos)
        if t: s.text(x,y+r+.0165,t,size)
        for i,p in enumerate(pos):
            an=np.radians(90+(i-(n-1)/2)*-(270/max(n-1,1) if n>5 else 38)); c,q=np.cos(an),np.sin(an); s.line([(x+c*(r+.0025),y+q*(r+.0025)),(x+c*(r+.005),y+q*(r+.005))]); s.text(x+c*(r+.0092),y+q*(r+.0088),p,.0040)
        with s.fr(z):
            g.lathe([(r,0),(r,.004),(r*.80,.0065),(r*.76,.0155),(r*.70,.017),(0,.017)],'sw:knob',14,(x,y,0),(0,0,1)); R=rot((0,0,1),-a)
            g.box(np.array([x,y,.0135])+R@A(0,r*.18,0),(r*.52,r*1.75,.013),'sw:knob',.0012,R=R); g.box(np.array([x,y,.0203])+R@A(0,r*.66,0),(.0012,r*.7,.0004),'sw:white',0,R=R)
    def button(s,x,y,t,w=.017,h=.014,bg=(28,29,30),fg=LEG,node=None,d=.006,line=None,frame=True,size=None):
        z=s.z(x,y); s.shader(x,y-.0008,w+.005,h+.005,.42); s.rect(x,y,w+.0024,h+.0024,fill=(18,18,19),r=.0008)
        with s.fr(z):
            key(x,y,0,w,h,d,cap(t,w,h,bg,fg,line=line,size=size),node=node,topmat='atlas' if not node else 'btn:'+node)
            if frame: q=w/2+.0022;r=h/2+.0022; [g.box((x+a*q,y,.0025),(.0016,2*r+.0016,.005),'sw:bezel',0,skip=('-z',)) for a in (-1,1)]; [g.box((x,y+a*r,.0025),(2*q,.0016,.005),'sw:bezel',0,skip=('-z',)) for a in (-1,1)]
    def lamp(s,x,y,t,w=.019,h=.0095,col=(44,40,34),fg=(122,112,92)):
        s.shader(x,y,w+.002,h+.002,.6); s.rect(x,y,w,h,fill=(16,16,16),height=-20,rough=.3); s.rect(x,y,w-.0014,h-.0014,fill=col,height=-12,rough=.25,r=.0005); n=len(t.split('\n')); q=min(.0046,(h-.002)/n)
        while s.tw(t,q)>w-.003: q*=.94
        s.text(x,y,t,q,col=fg,leg=0)
    def matrix(s,x,y,rows,w=.0205,h=.0105):
        """unlit caution & warning annunciator block"""
        n,m=len(rows),len(rows[0]); s.rect(x,y,m*w+.004,n*h+.004,fill=(20,20,21),r=.001,rough=.4,height=-16)
        for j,r in enumerate(rows):
            for i,t in enumerate(r): s.lamp(x+(i-(m-1)/2)*w,y+((n-1)/2-j)*h,t,w-.0012,h-.0012)
        z=s.z(x,y); W_,H_=m*w+.006,n*h+.006
        with s.fr(z): frame2d(W_+.006,H_+.006,W_,H_,.006,'sw:bezel',o=(x,y,0))
    def meter(s,x,y,t,unit,ticks,val,h=.062,w=.0185,green=(.35,.75)):
        """vertical tape gauge as on the Shuttle F-panels, printed scale, pointer geometry"""
        s.rect(x,y,w,h,fill=(14,14,15),r=.001,rough=.18,height=-24); s.text(x,y+h/2+.0065,t,.0043); s.text(x,y-h/2-.0046,unit,.0038); H=h-.010; n=len(ticks)
        s.rect(x+w*.30,y-H/2+H*(green[0]+green[1])/2,.0016,H*(green[1]-green[0]),fill=(70,150,78))
        for i,q in enumerate(ticks):
            yy=y-H/2+H*i/(n-1); s.line([(x+w*.12,yy),(x+w*.38,yy)],lw=.0004); s.text(x-w*.02,yy,q,.0036,f='M',anchor='rm')
            if i<n-1: 
                for k in range(1,5): s.line([(x+w*.22,yy+H/(n-1)*k/5),(x+w*.38,yy+H/(n-1)*k/5)],lw=.0002,leg=90)
        z=s.z(x,y); yy=y-H/2+H*val
        with s.fr(z):
            frame2d(w+.007,h+.007,w,h,.0065,'sw:bezel',o=(x,y,0)); g.add([(x+w*.05,yy,.0012),(x+w*.46,yy-.0024,.0012),(x+w*.46,yy+.0024,.0012)],[[0,1,2]],'sw:white')
    def velcro(s,x,y,w,h,mat='#54749a',a=0.):
        z=s.z(x,y); velcro(s.o+s.Rm@A(x,y,z+.0004),s.Rm@rot((0,0,1),a),w,h,mat)
    def clearlabel(s): pass
def frame2d(W,H,w,h,d,mat,o=(0,0,0),r=.002,rin=None,uvc=None,bevel=.0015,n=2,z0=0.,topmat=None,host=False,back=None):
    """rectangular frame: outer W x H, opening w x h, depth d. uvc=canvas used for the front ring"""
    O=rrect(W,H,r+.002,n);Oi=rrect(W-2*bevel,H-2*bevel,r+.001,n);I=rrect(w+2*bevel*.7,h+2*bevel*.7,(rin or r)+.0006,n);J=rrect(w,h,rin or r,n); m=len(O); f=lambda P,z:[(p[0],p[1],z) for p in P]
    with g.at(o):
        g.loft([f(O,z0),f(O,d-bevel*.7),f(Oi,d)],mat,closed=True,host=host)
        v=f(Oi,d)+f(I,d); q=[[i,(i+1)%m,m+(i+1)%m,m+i] for i in range(m)]; g.add(v,q,topmat or mat,uv=[[uvc.uv(v[k][0],v[k][1]) for k in b] for b in q] if uvc else None,host=host)
        g.loft([f(I,d),f(J,d-bevel*.7),f(J,z0 if back is None else back)],mat,closed=True,host=host)
def velcro(o,R,w,h,col='#54749a'):
    with g.at(o,R):
        t=.0011; v=[(x,y,z) for z in (0,t) for x,y in ((-w/2,-h/2),(w/2,-h/2),(w/2,h/2),(-w/2,h/2))]; j=np.array(v); j[4:]*=[.985,.985,1]; g.add(j,[[0,1,5,4],[1,2,6,5],[2,3,7,6],[3,0,4,7],[4,5,6,7]],'canvas',col=col,uvloc=np.array(v)*1.6)
def decal(c,o,R,z=.0006,curl=0.,host=False):
    """canvas as thin sheet; curl lifts the upper corners"""
    w,h=c.w,c.h; n=6 if curl else 1; v=[];uv=[]
    for i in range(n+1):
        for x in (-w/2,w/2): y=-h/2+h*i/n; v.append((x,y,z+curl*(i/n)**2.5)); uv.append(c.uv(x,y))
    f=[[2*i,2*i+1,2*i+3,2*i+2] for i in range(n)]; g_=lambda q:[uv[k] for k in q]
    with g.at(o,R):
        g.add(v,f,'atlas',uv=[g_(q) for q in f],host=host)
        if curl: g.add([(a,b,c_-.0002) for a,b,c_ in v],[q[::-1] for q in f],'sw:paper')
def bezel(p,x,y,node,title,sw=.240,sh=.186,W=.266,H=.240,d=.014,keys=('','','','','',''),dy=.012,tone=(60,63,65)):
    """MDU: machined frame, recessed glass, six edge keys, two knobs. adds node screen_i with planar 0..1 uv"""
    c=Canvas(W,H,bg=tone,rough=.52); sy=dy; c.rect(0,sy,sw+.004,sh+.004,fill=(8,8,9)); yk=-H/2+.0145
    c.text(-W/2+.0125,H/2-.0062,title,.0060,'CB',anchor='lm',col=(188,186,176)); c.text(W/2-.0125,H/2-.0062,'MFA-%d'%(int(node[-1])+1),.0050,'M',anchor='rm',col=(150,150,144))
    for a in (-1,1):
        for b in (-1,1): c.screw(a*(W/2-.0062),b*(H/2-.0062)+(-.0002 if b>0 else 0),.0026,1)
    n=len(keys); xs=[(i-(n-1)/2)*.0345 for i in range(n)]
    for i,k in enumerate(keys): c.shader(xs[i],yk,.019,.013,.4); c.text(xs[i],yk+.0095,'',.003)
    for a in (-1,1): c.shade(a*(W/2-.017),yk,.0098,.0098,.45); c.text(a*(W/2-.017),yk+.0112,'HELL' if a<0 else 'KONTR',.0042,col=(170,168,160))
    c.done()
    with p.fr(p.z(x,y)):
        with g.at((x,y,0)):
            O=rrect(W,H,.006,3);Oi=rrect(W-.004,H-.004,.0045,3); f=lambda P,z,oy=0:[(q[0],q[1]+oy,z) for q in P]; I=rrect(sw+.004,sh+.004,.003,3);J=rrect(sw,sh,.0015,3); m=len(O)
            g.loft([f(O,0),f(O,d-.0015),f(Oi,d)],'sw:bezel',closed=True)
            v=f(Oi,d)+f(I,d,sy); q=[[i,(i+1)%m,m+(i+1)%m,m+i] for i in range(m)]; g.add(v,q,'atlas',uv=[[c.uv(v[k][0],v[k][1]) for k in b] for b in q],host=True)
            g.loft([f(I,d,sy),f(J,.0085,sy)],'sw:black',closed=True)
            with g.at((0,sy,.0088),node=node): g.add([(-sw/2,-sh/2,0),(sw/2,-sh/2,0),(sw/2,sh/2,0),(-sw/2,sh/2,0)],[[0,1,2,3]],'screen',uv=[[(0,1),(1,1),(1,0),(0,0)]])
            for i,k in enumerate(keys): key(xs[i],yk,d,.0165,.0105,.0032,cap(k,.0165,.0105,(34,35,36),line=(96,96,92)))
            for a in (-1,1): g.lathe([(.0072,d),(.0072,d+.003),(.0066,d+.011),(.0058,d+.012),(0,d+.012)],'sw:black',14,(a*(W/2-.017),yk,0),(0,0,1)); g.box((a*(W/2-.017),yk+.004,d+.0122),(.0009,.005,.0004),'sw:white',0)
def keypad(p,x,y,rows,kw=.0162,kh=.0142,gap=.0022):
    n,m=len(rows),len(rows[0]); W,H=m*(kw+gap)+.006,n*(kh+gap)+.006; p.rect(x,y,W,H,fill=(26,27,28),r=.0012); z=p.z(x,y)
    with p.fr(z): frame2d(W+.005,H+.005,W,H,.0045,'sw:bezel',o=(x,y,0))
    for j,r in enumerate(rows):
        for i,t in enumerate(r):
            with p.fr(z): key(x+(i-(m-1)/2)*(kw+gap),y+((n-1)/2-j)*(kh+gap),0,kw,kh,.0052,cap(t,kw,kh,(33,34,35),size=.0068 if len(t)<2 else None,f='C'),tap=.0014)
def screwhead(o,n,r=.0045,mat='sw:steel'):
    near=np.linalg.norm(g.t+g.R@np.asarray(o,float))<1.12; g.lathe([(r,0),(r*.93,.0011),(r*.6,.0016),(r*.42,.0006),(0,.0006)] if near else [(r,0),(r*.86,.0014),(0,.0015)],mat,7 if near else 6,o,n)
def handhold(a,b,n,h=.045,r=.0095,col='sw:yellow',mat=None):
    """D-shaped grab rail with feet"""
    a,b,n=map(lambda q:np.asarray(q,float),(a,b,n)); n=nrm(n); u=nrm(b-a); m=mat or col
    g.tube(bend([a,a+n*h,b+n*h,b],.028,4),r,m,8,cap=False)
    for q in (a,b): g.lathe([(r*2.1,0),(r*2.1,.004),(r*1.25,.0075),(r*1.05,.009)],'sw:alu',10,q,n); [screwhead(q+n*.004+u*sg*r*1.65,n,.0032) for sg in (-1,1)]
