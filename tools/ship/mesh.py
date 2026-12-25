"""small mesh toolkit (glTF axes) + bpy glue"""
import numpy as np
class M:
    def __init__(s): s.v=[]; s.f=[]; s.m=[]; s.lc=[]; s.uv={}; s.keep=set(); s.pre=set()      # uv: {(face,cornerindex):(u,v)}
    def add(s,v,f,mat,lc=None,uvs=None,keep=False):
        if keep: s.keep|=set(range(len(s.f),len(s.f)+len(f)))
        o=len(s.v); v=[np.asarray(p,float) for p in v]; s.v+=v; s.lc+=[np.asarray(p,float) for p in (lc if lc is not None else v)]
        for k,q in enumerate(f):
            if uvs is not None: s.uv[len(s.f)]=uvs[k]
            s.f.append([o+i for i in q]); s.m.append(mat)
        return s
def frame(d):
    d=np.asarray(d,float); d=d/np.linalg.norm(d); a=np.array([0,1.,0]) if abs(d[1])<.9 else np.array([1.,0,0])
    x=np.cross(a,d); x/=np.linalg.norm(x); return x,np.cross(d,x),d
def lathe(m,prof,o,axis,seg,mat,mats=None,a0=0,a1=2*np.pi,lcs=1.0,flip=False,auto=True,keep=True):
    """prof: list of (r, h) along axis from o"""
    if auto and sum((a[0]+b[0])**2*(b[1]-a[1]) for a,b in zip(prof,prof[1:]))<0: flip=True
    x,y,d=frame(axis); o=np.asarray(o,float); full=abs(a1-a0-2*np.pi)<1e-6; n=seg if full else seg+1
    v=[];lc=[]; L=0; pr=None; ring=[]
    for r,h in prof:
        if pr is not None: L+=np.hypot(r-pr[0],h-pr[1])
        pr=(r,h)
        if r<1e-6: ring.append([len(v)]); v.append(o+d*h); lc.append((0,L,r)); continue
        ring.append(list(range(len(v),len(v)+n)))
        for i in range(n):
            a=a0+(a1-a0)*i/seg; v.append(o+d*h+(x*np.cos(a)+y*np.sin(a))*r); lc.append((r*np.cos(a),r*np.sin(a),L))
    f=[];mm=[];uu=[]
    # uv: strips for walls, planar rings for discs; new section when radius/slope changes a lot
    sec=[];cur=None; hh=0
    for k in range(len(prof)-1):
        r0,h0=prof[k];r1,h1=prof[k+1]; l=max(1e-9,np.hypot(r1-r0,h1-h0)); disc=abs(r1-r0)/l>.80 and min(r0,r1)<.55*max(r0,r1); rr=(r0+r1)/2
        slope=abs(r1-r0)/l>.8
        if cur is None or cur['d']!=disc or cur['m']!=(mats[k] if mats else mat) or (not disc and not slope and (rr>cur['r']*1.35 or rr<cur['r']/1.35)): cur=dict(d=disc,m=mats[k] if mats else mat,r=max(rr,1e-3),i=len(uvsec)); uvsec.append(1)
        sec.append(cur)
    lens=np.r_[0,np.cumsum([np.hypot(b_[0]-a_[0],b_[1]-a_[1]) for a_,b_ in zip(prof,prof[1:])])]
    for k in range(len(ring)-1):
        A,B=ring[k],ring[k+1]; mt=mats[k] if mats else mat; s_=sec[k]; off=s_['i']*50.
        def uvp(kk,i):
            r=prof[kk][0]
            if s_['d']: an=a0+(a1-a0)*i/seg; return (off+r*np.cos(an),r*np.sin(an))
            return (off+(a1-a0)*i/seg*s_['r'],lens[kk])
        for i in range(seg):
            j=(i+1)%n
            if len(A)==1 and len(B)==1: continue
            if len(A)==1: q=[A[0],B[j],B[i]]; t=[uvp(k,i+.5),uvp(k+1,i+1),uvp(k+1,i)]
            elif len(B)==1: q=[A[i],A[j],B[0]]; t=[uvp(k,i),uvp(k,i+1),uvp(k+1,i+.5)]
            else: q=[A[i],A[j],B[j],B[i]]; t=[uvp(k,i),uvp(k,i+1),uvp(k+1,i+1),uvp(k+1,i)]
            f.append(q[::-1] if flip else q); uu.append(t[::-1] if flip else t); mm.append(mt)
    b=len(m.f); m.add(v,f,mat,lc,uvs=uu); m.m[b:]=mm
    if keep: m.keep|=set(range(b,len(m.f)))
    m.pre|=set(range(b,len(m.f)))
    return m
uvsec=[]
def tube(m,pts,r,seg,mat,cap=True):
    pts=[np.asarray(p,float) for p in pts]; n=len(pts); v=[];lc=[]
    t=[pts[min(i+1,n-1)]-pts[max(i-1,0)] for i in range(n)]; x,y,_=frame(t[0]); L=0
    rr=r if np.iterable(r) else [r]*n
    for i in range(n):
        d=t[i]/np.linalg.norm(t[i]); x=x-d*(x@d); x/=np.linalg.norm(x); y=np.cross(d,x)
        if i: L+=np.linalg.norm(pts[i]-pts[i-1])
        k=1.0
        if 0<i<n-1:
            a=pts[i]-pts[i-1];b=pts[i+1]-pts[i]; k=1/max(.6,np.sqrt((1+a@b/np.linalg.norm(a)/np.linalg.norm(b))/2))
        for j in range(seg):
            a=2*np.pi*j/seg; v.append(pts[i]+(x*np.cos(a)+y*np.sin(a))*rr[i]*k); lc.append((j/seg,L,rr[i]))
    f=[[i*seg+j,i*seg+(j+1)%seg,(i+1)*seg+(j+1)%seg,(i+1)*seg+j] for i in range(n-1) for j in range(seg)]
    Ls=np.r_[0,np.cumsum([np.linalg.norm(b_-a_) for a_,b_ in zip(pts,pts[1:])])]; uu=[]; ci=0; c0=0
    for i in range(n-1):
        if i==0 or Ls[i+1]-c0>1.0: uvsec.append(1); ci=len(uvsec)-1; c0=Ls[i]
        for j in range(seg):
            w=2*np.pi*rr[i]/seg; uu.append([(ci*50.+j*w,Ls[i]),(ci*50.+(j+1)*w,Ls[i]),(ci*50.+(j+1)*w,Ls[i+1]),(ci*50.+j*w,Ls[i+1])])
    b0=len(m.f); m.pre|=set(range(b0,b0+len(f)))
    if cap:
        for idx,rw,rev in ((range(seg),rr[0],True),(range((n-1)*seg,n*seg),rr[-1],False)):
            uvsec.append(1); q=list(idx); t=[((len(uvsec)-1)*50.+rw*np.cos(2*np.pi*k/seg),rw*np.sin(2*np.pi*k/seg)) for k in range(seg)]
            f.append(q[::-1] if rev else q); uu.append(t[::-1] if rev else t)
        m.pre|={b0+len(f)-2,b0+len(f)-1}
    return m.add(v,f,mat,lc,uvs=uu,keep=True)
def bend(pts,r=.05,n=4):
    """round polyline corners"""
    pts=[np.asarray(p,float) for p in pts]; out=[pts[0]]
    for a,b,c in zip(pts,pts[1:],pts[2:]):
        u=a-b;w=c-b; q=min(r,np.linalg.norm(u)*.45,np.linalg.norm(w)*.45); p0=b+u/np.linalg.norm(u)*q; p1=b+w/np.linalg.norm(w)*q
        for k in range(n+1): t=k/n; out.append((1-t)**2*p0+2*t*(1-t)*b+t*t*p1)
    return out+[pts[-1]]
def cbox(m,c,size,mat,ch=.01,R=None):
    """chamfered box; R columns = local axes"""
    c=np.asarray(c,float); h=np.asarray(size,float)/2; ch=min(ch,h.min()*.9); R=np.eye(3) if R is None else np.asarray(R,float)
    v=[];ix={}
    for a in range(3):
        for sx in (-1,1):
            for sy in (-1,1):
                for sz in (-1,1):
                    s=np.array([sx,sy,sz],float); p=s*(h-ch); p[a]=s[a]*h[a]; ix[(a,sx,sy,sz)]=len(v); v.append(p)
    f=[]
    S=(-1,1)
    for a in range(3):
        b,d=(a+1)%3,(a+2)%3
        for s in S:
            q=[]
            for tb,td in ((-1,-1),(1,-1),(1,1),(-1,1)):
                k=[0,0,0];k[a]=s;k[b]=tb;k[d]=td; q.append(ix[(a,*k)])
            f.append(q if s>0 else q[::-1])
    for a in range(3):           # edges along axis a between faces b,d
        b,d=(a+1)%3,(a+2)%3
        for sb in S:
            for sd in S:
                k0=[0,0,0];k0[a]=-1;k0[b]=sb;k0[d]=sd; k1=list(k0);k1[a]=1
                q=[ix[(b,*k0)],ix[(b,*k1)],ix[(d,*k1)],ix[(d,*k0)]]; f.append(q if sb*sd<0 else q[::-1])
    for sx in S:
        for sy in S:
            for sz in S:
                q=[ix[(0,sx,sy,sz)],ix[(1,sx,sy,sz)],ix[(2,sx,sy,sz)]]; f.append(q if sx*sy*sz>0 else q[::-1])
    w=[c+R@p for p in v]
    if np.linalg.det(R)<0: f=[q[::-1] for q in f]
    return m.add(w,f,mat,keep=True)
def polyhedron(m,planes,mat,mats=None):
    """convex solid from half spaces n.x<=d"""
    N=np.array([p[0]/np.linalg.norm(p[0]) for p in planes]);D=np.array([p[1]/np.linalg.norm(p[0]) for p in planes]); P=[];own=[]
    from itertools import combinations
    for c in combinations(range(len(N)),3):
        A=N[list(c)]
        if abs(np.linalg.det(A))<1e-6: continue
        p=np.linalg.solve(A,D[list(c)])
        if (N@p<=D+1e-6).all():
            if not any(np.linalg.norm(p-q)<1e-6 for q in P): P.append(p)
    P=np.array(P); f=[];mm=[]
    for i in range(len(N)):
        idx=np.where(abs(P@N[i]-D[i])<1e-5)[0]
        if len(idx)<3: continue
        x,y,_=frame(N[i]); c=P[idx].mean(0); a=np.arctan2((P[idx]-c)@y,(P[idx]-c)@x); f.append(list(idx[np.argsort(a)])); mm.append(mats[i] if mats else mat)
    b=len(m.f); m.add(P,f,mat); m.m[b:]=mm; return m
def prism(m,poly,rings,mat):
    """poly (n,3) ccw seen from +n; rings: list of (offset vector/array per vertex)"""
    poly=np.asarray(poly,float); n=len(poly); v=[p+o for off in rings for p,o in zip(poly,np.broadcast_to(off,poly.shape))]; f=[]
    for k in range(len(rings)-1):
        for i in range(n): j=(i+1)%n; f.append([k*n+i,(k+1)*n+i,(k+1)*n+j,k*n+j])
    f+=[list(range(n)),[(len(rings)-1)*n+i for i in range(n)][::-1]]; return m.add(v,f,mat)

# ------------------------------------------------------------ bpy
import bpy,bmesh
def g2b(p): p=np.asarray(p,float); return np.stack([p[...,0],-p[...,2],p[...,1]],-1)
def b2g(p): p=np.asarray(p,float); return np.stack([p[...,0],p[...,2],-p[...,1]],-1)
def mat(name):
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)
def to_obj(m,name,joint='',recalc=False,coll=None):
    me=bpy.data.meshes.new(name); me.from_pydata([tuple(p) for p in g2b(np.array(m.v))],[],m.f)
    names=sorted(set(m.m)); 
    for n in names: me.materials.append(mat(n))
    me.polygons.foreach_set('material_index',[names.index(x) for x in m.m])
    a=me.attributes.new('lc','FLOAT_VECTOR','POINT'); a.data.foreach_set('vector',np.array(m.lc,dtype=np.float32).ravel())
    a=me.attributes.new('keep','INT','FACE'); a.data.foreach_set('value',[1 if i in m.keep else 0 for i in range(len(m.f))])
    a=me.attributes.new('pre','INT','FACE'); a.data.foreach_set('value',[1 if i in m.pre else 0 for i in range(len(m.f))])
    if m.uv:
        u=me.uv_layers.new(name='UVMap'); k=0
        for fi,f in enumerate(m.f):
            for c in range(len(f)): u.data[k].uv=m.uv[fi][c] if fi in m.uv else (0,0); k+=1
    me.validate(); 
    if recalc:
        b=bmesh.new(); b.from_mesh(me); bmesh.ops.recalc_face_normals(b,faces=b.faces); b.to_mesh(me); b.free()
    o=bpy.data.objects.new(name,me); (coll or bpy.context.scene.collection).objects.link(o); o['joint']=joint; return o
def boolean(a,b,op='DIFFERENCE',solver='EXACT'):
    md=a.modifiers.new('b','BOOLEAN'); md.operation=op; md.object=b; md.solver=solver
    try: md.material_mode='TRANSFER'
    except Exception: pass
    if solver=='EXACT':
        md.use_self=False
    dg=bpy.context.evaluated_depsgraph_get(); me=bpy.data.meshes.new_from_object(a.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg)
    a.modifiers.clear(); old=a.data; a.data=me; bpy.data.meshes.remove(old); bpy.data.objects.remove(b)
