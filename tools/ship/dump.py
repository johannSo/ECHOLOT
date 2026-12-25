"""writes geometry buffers for pack.mjs. usage: dump.py <work> [lod]"""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from mesh import *; from hull import *; from kin import *
import json
W=sys.argv[1]; LOD=len(sys.argv)>2 and sys.argv[2]=='lod'
bpy.ops.wm.open_mainfile(filepath=W+'/geo_uv.blend')
# palette uv for emissive lights (4x1): red, green, white, warm / screens
PAL={'nav_red':.125,'nav_green':.375,'nav_white':.625,'ig_warm':.125,'ig_scr':.625}
G={}      # group -> list of arrays
JN=['root']+list(PIV)
def smooth(o,ang):
    me=o.data; me.polygons.foreach_set('use_smooth',[True]*len(me.polygons)); me.set_sharp_from_angle(angle=np.radians(ang))
def add(gr,p,n,uv,tri,j):
    G.setdefault(gr,[]).append((p,n,uv,tri,j))
def chart_of(uvm):
    """inverse atlas lookup: returns (chart code 0 none,1 lo,2 up), u, z"""
    a=uvm*AM; code=np.zeros(len(a),int); u=np.zeros(len(a)); z=np.zeros(len(a))
    inv=(a[:,1]>M_-.02)&(a[:,1]<M_+VMAX+.02)
    k=inv&(abs(a[:,0]-CH['lo'][0])<SLMAX+.02); code[k]=1; u[k]=a[k,0]-CH['lo'][0]
    k=inv&(abs(a[:,0]-CH['up'][0])<SUMAX+.02); code[k]=2; u[k]=a[k,0]-CH['up'][0]
    z=z_of(a[:,1]-M_); return code,u,z
for o in list(bpy.data.objects):
    if o.type!='MESH': continue
    if LOD:
        nm=o.name; r=os.environ
        if nm in('interior_dummy','interior_glow') or nm.startswith(('mv_ladder','mv_capsule')) or 'act' in nm: continue
        n=len(o.data.loop_triangles) or (o.data.calc_loop_triangles() or len(o.data.loop_triangles))
        ratio={'hull':.30,'shells':.30,'fins':.38,'mech_static':.045}.get(nm,.085 if 'eng' in nm else .11 if 'lift' in nm else .13 if nm.startswith('mv_gear') else .3)
        if nm.startswith('mech_') and ('podnoz' in nm or 'bay' in nm) : continue
        if nm not in('canopy_glass','light_nav'):
            if nm=='mech_static':     # drop tiny loose parts first
                b=bmesh.new(); b.from_mesh(o.data); seen=set(); kill=[]
                for f0 in b.faces:
                    if f0.index in seen: continue
                    st=[f0]; seen.add(f0.index); isl=[]
                    while st:
                        f=st.pop(); isl.append(f)
                        for e in f.edges:
                            for g_ in e.link_faces:
                                if g_.index not in seen: seen.add(g_.index); st.append(g_)
                    vs={v for f in isl for v in f.verts}; c=np.array([v.co for v in vs]); q=b2g(c.mean(0))
                    if abs(q[0])<.1 and abs(q[2]-6.35)<.1 and q[1]>1.6: continue     # dish mast
                    if np.linalg.norm(np.ptp(c,axis=0))<.45 or b2g(c.mean(0))[0]<-.6 and -4<b2g(c.mean(0))[2]<-2.5 and b2g(c.mean(0))[1]<1.3: kill+=isl
                bmesh.ops.delete(b,geom=kill,context='FACES'); b.to_mesh(o.data); b.free()
            md=o.modifiers.new('d','DECIMATE'); md.ratio=ratio; md.delimit={'UV','MATERIAL'}
            dg=bpy.context.evaluated_depsgraph_get(); o.data=bpy.data.meshes.new_from_object(o.evaluated_get(dg),depsgraph=dg); o.modifiers.clear()
    smooth(o,30 if o.name in('hull','fins') else 36); me=o.data; me.calc_loop_triangles(); nl=len(me.loops)
    co=np.empty(len(me.vertices)*3); me.vertices.foreach_get('co',co); co=b2g(co.reshape(-1,3))
    li=np.empty(nl,int); me.loops.foreach_get('vertex_index',li); cn=np.empty(nl*3); me.corner_normals.foreach_get('vector',cn); cn=b2g(cn.reshape(-1,3))
    uvl=me.uv_layers.get('UVMap'); uvm=np.zeros((nl,2)); 
    if uvl: q=np.empty(nl*2); uvl.uv.foreach_get('vector',q); uvm=q.reshape(-1,2).copy()
    T=np.empty(len(me.loop_triangles)*3,int); me.loop_triangles.foreach_get('loops',T); T=T.reshape(-1,3); tp=np.empty(len(T),int); me.loop_triangles.foreach_get('polygon_index',tp)
    mi=np.empty(len(me.polygons),int); me.polygons.foreach_get('material_index',mi); fn=np.empty(len(me.polygons)*3); me.polygons.foreach_get('normal',fn); fn=b2g(fn.reshape(-1,3)); names=[m.name for m in me.materials]
    lp=np.empty(nl,int); ls=np.empty(len(me.polygons),int); lt=ls.copy(); me.polygons.foreach_get('loop_start',ls); me.polygons.foreach_get('loop_total',lt); lp=np.repeat(np.arange(len(ls)),lt)
    p=co[li]
    # analytic normals on the loft
    if 'H' in names and o.name!='fins':
        isH=mi[lp]==names.index('H'); code,u,z=chart_of(uvm)
        for c,ch in ((1,'lo'),(2,'up')):
            k=isH&(code==c)&(p[:,2]>ZC+.25)
            if k.any():
                n=surf_n(ch,u[k],z[k]); ok=(n*fn[lp[k]]).sum(1)>.86; q=cn[k]; q[ok]=n[ok]; cn[k]=q
    j=JN.index(o['joint']) if o.get('joint') else 0; nm=o.name
    for m_i,mn in enumerate(names):
        t=T[mi[tp]==m_i]
        if not len(t): continue
        mv='moving' if j else 'static'
        if mn=='H': gr=f'hull_{mv}'
        elif mn.startswith('m_'): gr='interior_dummy' if nm=='interior_dummy' else f'mech_{mv}'
        elif mn=='glow': gr='engine_glow'
        elif mn=='land': gr='light_land'
        elif mn=='glass': gr='canopy_glass'
        elif mn.startswith('nav_'): gr='light_nav'
        elif mn.startswith('ig_'): gr='interior_glow'
        else: print('??',mn); continue
        uq=uvm.copy()
        if mn in PAL: uq[:]=(PAL[mn],.5)
        used,ix=np.unique(t,return_inverse=True); add(gr,p[used],cn[used],uq[used],ix.reshape(-1,3),np.full(len(used),j))
out={'groups':{},'joints':[],'empties':json.load(open(W+'/empties.json'))}
buf=bytearray(); tot=0
for g,L in G.items():
    P_,N_,U_,T_,J_=[],[],[],[],[]; off=0
    for p,n,u,t,j in L: P_.append(p);N_.append(n);U_.append(u);T_.append(t+off);J_.append(j); off+=len(p)
    P_,N_,U_,T_,J_=[np.concatenate(x) for x in (P_,N_,U_,T_,J_)]; N_/=np.maximum(np.linalg.norm(N_,axis=1),1e-9)[:,None]
    ar=T_[:,0]; a=np.linalg.norm(np.cross(P_[T_[:,1]]-P_[T_[:,0]],P_[T_[:,2]]-P_[T_[:,0]]),axis=1); T_=T_[a>1e-9]
    # weld
    key=np.round(np.c_[P_*1e5,N_*2e3,U_*2e5,J_]).astype(np.int64); _,fi,inv=np.unique(key,axis=0,return_index=True,return_inverse=True); inv=inv.ravel(); P_,N_,U_,J_=P_[fi],N_[fi],U_[fi],J_[fi]; T_=inv[T_]; T_=T_[(T_[:,0]!=T_[:,1])&(T_[:,1]!=T_[:,2])&(T_[:,0]!=T_[:,2])]
    e={'tris':len(T_),'verts':len(P_)}
    for k,x in (('pos',P_.astype(np.float32)),('nrm',N_.astype(np.float32)),('uv',U_.astype(np.float32)),('idx',T_.astype(np.uint32)),('joint',J_.astype(np.uint16))): e[k]=[len(buf),x.size]; buf+=x.tobytes(); buf+=b'\0'*(-len(buf)%4)
    out['groups'][g]=e; tot+=len(T_); print(g,len(T_),len(P_))
print('total tris',tot)
def quat(R):
    from mathutils import Matrix as Mx
    q=Mx(R.tolist()).to_quaternion(); return [q.x,q.y,q.z,q.w]
def trs(M,p): return (M[:3,:3]@p+M[:3,3]).tolist(),quat(M[:3,:3])
rest=pose(1,0,0)
for n,p in PIV.items():
    t,q=trs(rest[n],p); out['joints'].append({'name':n,'pivot':np.asarray(p,float).tolist(),'t':t,'q':q})
def clip(name,T,keys,fn):
    tm=np.linspace(0,1,keys); tr={}
    for n,p in PIV.items():
        if not fn(n): continue
        ts,qs=[],[]
        for x in tm:
            a=dict(gear=1.,hatch=0.,caps=0.); a[name if name!='capsule' else 'caps']=x; t,q=trs(pose(**a)[n],p)
            if qs and np.dot(q,qs[-1])<0: q=[-v for v in q]
            ts.append(t); qs.append(q)
        tr[n]={'t':ts,'q':qs}
    return {'name':name,'times':(tm*T).tolist(),'tracks':tr}
out['clips']=[clip('gear',T_GEAR,61,lambda n:n.startswith('gear')),clip('hatch',T_HATCH,61,lambda n:n.startswith(('hatch','ladder'))),clip('capsule',T_CAPS,31,lambda n:n.startswith('capsule'))]
s='_lod' if LOD else ''; open(f'{W}/geo{s}.bin','wb').write(buf); json.dump(out,open(f'{W}/geo{s}.json','w'))
