"""Mesh toolkit for the Kormoran cockpit. glTF axes (X starboard, Y up, -Z forward), metres, origin = pilot eye.
Faces carry: material, node, uv0 (or box projection), linear vertex colour, host flag (own light-map area)."""
import numpy as np
from contextlib import contextmanager
A=lambda *p:np.array(p,float)
def nrm(v): v=np.asarray(v,float); return v/np.linalg.norm(v)
def lin(c):
    """sRGB hex/int triple -> linear"""
    if isinstance(c,str): c=[int(c[i:i+2],16) for i in (1,3,5)]
    c=np.asarray(c,float)/255; return np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4)
def basis(d,up=None):
    d=nrm(d); a=A(0,1,0) if abs(d[1])<.9 else A(1,0,0)
    if up is not None: a=np.asarray(up,float)
    x=nrm(np.cross(a,d)); return np.stack([x,np.cross(d,x),d],1)     # columns: x,y,normal
def rot(axis,a):
    x,y,z=nrm(axis); c,s=np.cos(a),np.sin(a); return np.array([[c+x*x*(1-c),x*y*(1-c)-z*s,x*z*(1-c)+y*s],[y*x*(1-c)+z*s,c+y*y*(1-c),y*z*(1-c)-x*s],[z*x*(1-c)-y*s,z*y*(1-c)+x*s,c+z*z*(1-c)]])
SW={}            # swatch name -> (u0,v0,size) in atlas px, filled by atlas.py
TILE={'paint':1.0,'quilt':2.2,'blanket':1.35,'canvas':4.0}      # uv per metre
class Geo:
    def __init__(s): s.v=[]; s.f=[]; s.mat=[]; s.node=[]; s.uv=[]; s.col=[]; s.host=[]; s.part=[]; s.np=0; s.R=np.eye(3); s.t=np.zeros(3); s.cur='static'; s.defhost=None; s.tint=None
    @contextmanager
    def at(s,t=(0,0,0),R=None,node=None,host=None):
        o=(s.R,s.t,s.cur,s.defhost); s.t=s.t+s.R@np.asarray(t,float); s.R=s.R@(np.eye(3) if R is None else R); s.cur=node or s.cur; s.defhost=host if host is not None else s.defhost
        yield s
        s.R,s.t,s.cur,s.defhost=o
    def add(s,v,f,mat,uv=None,col=None,host=False,uvloc=None,fcol=None):
        """mat: 'paint' | 'quilt' | 'blanket' | 'canvas' (tiles) | 'sw:<name>' (atlas swatch) | 'atlas' (uv given in atlas px) | others verbatim
        uvloc: local coordinates used for box projection (default v)"""
        v=np.asarray(v,float); o=len(s.v); s.v+=list(v@s.R.T+s.t); L=v if uvloc is None else np.asarray(uvloc,float); s.np+=1; h=s.defhost if s.defhost is not None else host
        c=lin(col) if col is not None else A(1,1,1); one=None
        if uv is None and mat.startswith('sw:') and np.linalg.norm(np.ptp(L,0))<.075: ex=np.ptp(L,0); one=[(2,1),(0,2),(0,1)][int(np.argmin(ex))]; J=L[:,one]+L[:,[int(np.argmin(ex))]]*.6; jm=(J.max(0)+J.min(0))/2; js=max(np.ptp(J,0).max()*1900,1e-6)
        for k,q in enumerate(f):
            p=L[q]; 
            if uv is not None: t=[tuple(x) for x in uv[k]]; m='atlas' if mat=='atlas' or mat.startswith('sw:') else mat
            else:
                n=np.zeros(3)
                for i in range(1,len(q)-1): n+=np.cross(p[i]-p[0],p[i+1]-p[0])
                a=int(np.argmax(abs(n))); w=p[:,[(2,1),(0,2),(0,1)][a]].copy(); 
                if one is not None: u0,v0,sz=SW[mat[3:]]; k_=min(1,(sz-8)/js); t=[tuple(x) for x in (J[q]-jm)*1900*k_+[u0+sz/2,v0+sz/2]]; m='atlas'
                elif mat.startswith('sw:'):
                    u0,v0,sz=SW[mat[3:]]; w=w*1900; r=np.ptp(w,0); mid=(w.max(0)+w.min(0))/2; k_=min(1,(sz-8)/max(r.max(),1e-9)); off=np.array([((s.np*37)%17)/16-.5,((s.np*53)%13)/12-.5])*np.maximum(0,sz-8-r*k_); t=[tuple(x) for x in (w-mid)*k_+off+[u0+sz/2,v0+sz/2]]; m='atlas'
                else: w=w*TILE.get(mat,1)+[(s.np*.37)%1,(s.np*.61)%1]; t=[tuple(x) for x in w]; m=mat
            s.f.append([o+i for i in q]); s.mat.append(m); s.node.append(s.cur); s.uv.append(t); s.col.append(c if fcol is None else lin(fcol[k]) if not isinstance(fcol[k],np.ndarray) else fcol[k]); s.host.append(h); s.part.append(s.np)
        return s
    # ---------------------------------------------------------------- primitives
    def box(s,c,size,mat,ch=.003,R=None,col=None,edge=None,host=False,skip=()):
        """chamfered box; edge = colour of the chamfer (worn paint); skip: faces like '-y'"""
        c=np.asarray(c,float); h=np.asarray(size,float)/2; ch=min(ch,h.min()*.9); v=[];ix={}; S=(-1,1)
        nm={(a,sg):('-' if sg<0 else '+')+'xyz'[a] for a in range(3) for sg in S}
        if ch<=0:
            for i in range(8): v.append(np.array([(i&1)*2-1,(i>>1&1)*2-1,(i>>2&1)*2-1])*h)
            f=[[0,4,6,2],[1,3,7,5],[0,1,5,4],[2,6,7,3],[0,2,3,1],[4,5,7,6]]; keys=['-x','+x','-y','+y','-z','+z']; f=[q for q,k in zip(f,keys) if k not in skip]; ec=[False]*len(f)
        else:
            for a in range(3):
                for sx in S:
                    for sy in S:
                        for sz in S: g=np.array([sx,sy,sz],float); p=g*(h-ch); p[a]=g[a]*h[a]; ix[(a,sx,sy,sz)]=len(v); v.append(p)
            f=[];ec=[]
            for a in range(3):
                b,d=(a+1)%3,(a+2)%3
                for sg in S:
                    if nm[(a,sg)] in skip: continue
                    q=[]
                    for tb,td in ((-1,-1),(1,-1),(1,1),(-1,1)): k=[0,0,0];k[a]=sg;k[b]=tb;k[d]=td; q.append(ix[(a,*k)])
                    f.append(q if sg>0 else q[::-1]); ec.append(False)
            for a in range(3):
                b,d=(a+1)%3,(a+2)%3
                for sb in S:
                    for sd in S:
                        if nm[(b,sb)] in skip or nm[(d,sd)] in skip: continue
                        k0=[0,0,0];k0[a]=-1;k0[b]=sb;k0[d]=sd;k1=list(k0);k1[a]=1; q=[ix[(b,*k0)],ix[(b,*k1)],ix[(d,*k1)],ix[(d,*k0)]]; f.append(q if sb*sd<0 else q[::-1]); ec.append(True)
            for sx in S:
                for sy in S:
                    for sz in S:
                        if nm[(0,sx)] in skip or nm[(1,sy)] in skip or nm[(2,sz)] in skip: continue
                        q=[ix[(0,sx,sy,sz)],ix[(1,sx,sy,sz)],ix[(2,sx,sy,sz)]]; f.append(q if sx*sy*sz>0 else q[::-1]); ec.append(True)
        R=np.eye(3) if R is None else R; base=col or '#ffffff'
        return s.add([c+R@p for p in v],f,mat,host=host,uvloc=v,fcol=[edge if (e and edge) else base for e in ec])
    def lathe(s,prof,mat,seg=12,o=(0,0,0),d=(0,1,0),mats=None,col=None,host=False,a0=0,a1=2*np.pi,phase=0):
        """prof (r,h) along d, normals outwards when h increases"""
        B=basis(d); o=np.asarray(o,float); full=abs(a1-a0-2*np.pi)<1e-6; n=seg if full else seg+1; v=[];rg=[];lc=[]
        for r,h in prof:
            if r<1e-7: rg.append([len(v)]); v.append(o+B@A(0,0,h)); lc.append((0,0,h)); continue
            rg.append(list(range(len(v),len(v)+n)))
            for i in range(n): a=phase+a0+(a1-a0)*i/seg; p=A(r*np.cos(a),r*np.sin(a),h); v.append(o+B@p); lc.append(p)
        groups={}
        for k in range(len(prof)-1):
            P,Q=rg[k],rg[k+1]
            for i in range(seg):
                j=(i+1)%n
                if len(P)==1 and len(Q)==1: continue
                q=[P[0],Q[j],Q[i]] if len(P)==1 else [P[i],P[j],Q[0]] if len(Q)==1 else [P[i],P[j],Q[j],Q[i]]
                groups.setdefault(mats[k] if mats else mat,[]).append(q)
        for m,f in groups.items(): s.add(v,f,m,col=col,host=host,uvloc=lc)
        return s
    def tube(s,pts,r,mat,seg=8,cap=True,col=None,host=False,flat=1.0,up=None):
        """swept tube, flat<1 squashes the profile (straps, flat bar)"""
        P=[np.asarray(p,float) for p in pts]; n=len(P); t=[P[min(i+1,n-1)]-P[max(i-1,0)] for i in range(n)]; x=basis(t[0],up)[:,0]; v=[];uv=[]; L=0; Ls=[0]
        for i in range(1,n): Ls.append(Ls[-1]+np.linalg.norm(P[i]-P[i-1]))
        rr=r if np.iterable(r) else [r]*n; k_=TILE.get(mat,1)
        for i in range(n):
            d=nrm(t[i]); x=nrm(x-d*(x@d)); y=np.cross(d,x); k=1.
            if 0<i<n-1: a=nrm(P[i]-P[i-1]);b=nrm(P[i+1]-P[i]); k=1/max(.6,np.sqrt((1+a@b)/2))
            for j in range(seg): an=2*np.pi*(j+.5)/seg; v.append(P[i]+(x*np.cos(an)+y*np.sin(an)*flat)*rr[i]*k)
        f=[];tt=[]; per=2*np.pi*np.mean(rr)
        for i in range(n-1):
            for j in range(seg): f.append([i*seg+j,i*seg+(j+1)%seg,(i+1)*seg+(j+1)%seg,(i+1)*seg+j]); tt.append([(j/seg*per,Ls[i]),((j+1)/seg*per,Ls[i]),((j+1)/seg*per,Ls[i+1]),(j/seg*per,Ls[i+1])])
        if cap:
            for rg,rev in ((range(seg),True),(range((n-1)*seg,n*seg),False)): q=list(rg); f.append(q[::-1] if rev else q); tt.append([(0,0)]*seg)
        if mat.startswith('sw:'):
            u0,v0,sz=SW[mat[3:]]; q=(sz-10); uv=[[(u0+5+(a/max(per,1e-6))*min(q,per*1900),v0+5+(b/max(Ls[-1],1e-6))*min(q,Ls[-1]*1900)) for a,b in w] for w in tt]
        else: uv=[[(a*k_,b*k_) for a,b in w] for w in tt]
        return s.add(v,f,mat,uv=uv,col=col,host=host)
    def ribbon(s,pts,nor,w,mat,col=None,th=.0022,host=False,v0=0):
        """webbing strap: pts centre line, nor normals"""
        n=len(pts); P=[np.asarray(p,float) for p in pts]; N=[nrm(a) for a in nor]; v=[]; L=[0]; k_=TILE.get(mat,1)
        for i in range(1,n): L.append(L[-1]+np.linalg.norm(P[i]-P[i-1]))
        for i in range(n):
            t=nrm(P[min(i+1,n-1)]-P[max(i-1,0)]); x=nrm(np.cross(N[i],t)); N_=np.cross(t,x); wi=w[i] if np.iterable(w) else w
            v+=[P[i]-x*wi/2,P[i]+x*wi/2,P[i]+x*wi/2+N_*th,P[i]-x*wi/2+N_*th]
        f=[];uv=[]; w0=w if not np.iterable(w) else np.mean(w)
        for i in range(n-1):
            for j,(a,b) in enumerate(((0,1),(1,2),(2,3),(3,0))): f.append([i*4+b,i*4+a,(i+1)*4+a,(i+1)*4+b]); y0,y1=(v0+L[i])*k_,(v0+L[i+1])*k_; u=(0,w0*k_) if j in(0,2) else (0,.002); uv.append([(u[1],y0),(u[0],y0),(u[0],y1),(u[1],y1)])
        f+=[[0,1,2,3],[(n-1)*4+i for i in (3,2,1,0)]]; uv+=[[(0,0)]*4]*2
        f=[q[::-1] for q in f]; uv=[q[::-1] for q in uv]; return s.add(v,f,mat,uv=uv,col=col,host=host)
    def cushion(s,c,size,r,mat,n=(8,8,3),puff=.0,R=None,col=None,host=True,sag=None):
        """soft rounded box with own box projection; puff bulges the faces; sag: function(p)->dp"""
        c=np.asarray(c,float); h=np.asarray(size,float)/2; R=np.eye(3) if R is None else R; vd={};v=[];f=[]
        def vid(p):
            k=tuple(np.round(p,6)); 
            if k not in vd: vd[k]=len(v); v.append(p)
            return vd[k]
        def grid(m,hh):       # denser near borders
            t=np.linspace(-1,1,m+1); return hh*np.sign(t)*(1-(1-abs(t))**1.35)
        for a in range(3):
            b,d=(a+1)%3,(a+2)%3; gb,gd=grid(n[b],h[b]),grid(n[d],h[d])
            for sg in (-1,1):
                for i in range(n[b]):
                    for j in range(n[d]):
                        q=[]
                        for x,y in ((i,j),(i+1,j),(i+1,j+1),(i,j+1)): p=np.zeros(3);p[a]=sg*h[a];p[b]=gb[x];p[d]=gd[y]; q.append(vid(p))
                        f.append(q if sg>0 else q[::-1])
        out=[]
        for p in v:
            i=np.clip(p,-(h-r),h-r); e=p-i; q=i+(nrm(e)*r if np.linalg.norm(e)>1e-9 else 0)
            if puff: w=1-(p/h)**2; q=q+np.sign(p)*np.array([w[1]*w[2]*(abs(p[0])>=h[0]-1e-9),w[0]*w[2]*(abs(p[1])>=h[1]-1e-9),w[0]*w[1]*(abs(p[2])>=h[2]-1e-9)])*puff
            if sag: q=q+sag(q)
            out.append(q)
        return s.add([c+R@q for q in out],f,mat,uvloc=v,col=col,host=host)
    def poly(s,P,mat,uv=None,col=None,host=True,flip=False):
        P=[np.asarray(p,float) for p in P]; q=list(range(len(P)))
        if flip is None: w=np.cross(P[1]-P[0],P[2]-P[1]); flip=not (w@(A(0,-.4,.35)-sum(P)/len(P))>0)
        q=q[::-1] if flip else q; return s.add(P,[q],mat,uv=[uv[::-1] if flip else uv] if uv is not None else None,col=col,host=host)
    def loft(s,rings,mat,col=None,host=True,closed=False,flip=False,sub=1):
        """quads between equally long point rows"""
        n=len(rings[0]); v=[np.asarray(p,float) for r in rings for p in r]; f=[]
        if flip is None:      # face the cabin centre
            a=v[0];b=v[n//2 if n>2 else 1];c=v[(len(rings)-1)*n]; w=np.cross(b-a,c-a); flip=not (w@(A(0,-.4,.35)-(a+b+c)/3)>0)
        for i in range(len(rings)-1):
            for j in range(n if closed else n-1): k=(j+1)%n; q=[i*n+j,i*n+k,(i+1)*n+k,(i+1)*n+j]; f.append(q[::-1] if flip else q)
        return s.add(v,f,mat,col=col,host=host)
def bend(pts,r=.03,n=4):
    P=[np.asarray(p,float) for p in pts]; o=[P[0]]
    for a,b,c in zip(P,P[1:],P[2:]):
        u=a-b;w=c-b; q=min(r,np.linalg.norm(u)*.45,np.linalg.norm(w)*.45); p0=b+nrm(u)*q; p1=b+nrm(w)*q
        for k in range(n+1): t=k/n; o.append((1-t)**2*p0+2*t*(1-t)*b+t*t*p1)
    return o+[P[-1]]
def spline(pts,n=6):
    """Catmull-Rom through points"""
    P=[np.asarray(p,float) for p in pts]; P=[2*P[0]-P[1]]+P+[2*P[-1]-P[-2]]; o=[]
    for a,b,c,d in zip(P,P[1:],P[2:],P[3:]):
        for k in range(n): t=k/n; o.append(.5*((2*b)+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t**3))
    return o+[P[-2]]
def rrect(w,h,r,n=5):
    """rounded rectangle ccw, centred"""
    o=[]
    for cx,cy,a in ((w/2-r,h/2-r,0),(-w/2+r,h/2-r,90),(-w/2+r,-h/2+r,180),(w/2-r,-h/2+r,270)):
        for k in range(n+1): t=np.radians(a+90*k/n); o.append((cx+r*np.cos(t),cy+r*np.sin(t)))
    return np.array(o)
def roundpoly(P,r,n=5):
    """round corners of planar 3D polygon"""
    P=[np.asarray(p,float) for p in P]; o=[]; m=len(P)
    for i in range(m):
        a,b,c=P[i-1],P[i],P[(i+1)%m]; u=nrm(a-b);w=nrm(c-b); th=np.arccos(np.clip(u@w,-1,1)); q=r/np.tan(th/2); p0=b+u*q;p1=b+w*q; ce=b+nrm(u+w)*r/np.sin(th/2)
        x=nrm(p0-ce); z=nrm(np.cross(p0-ce,p1-ce)); y=np.cross(z,x); an=np.pi-th
        for k in range(n+1): t=an*k/n; o.append(ce+(x*np.cos(t)+y*np.sin(t))*r)
    return o
def inset(P,d,nrml):
    """offset planar polygon inwards by d (list of 3D points ccw about nrml)"""
    P=[np.asarray(p,float) for p in P]; m=len(P); o=[]
    for i in range(m):
        a,b,c=P[i-1],P[i],P[(i+1)%m]; e0=nrm(b-a);e1=nrm(c-b); n0=np.cross(nrml,e0);n1=np.cross(nrml,e1); k=d/(1+n0@n1); o.append(b+(n0+n1)*k)
    return o
