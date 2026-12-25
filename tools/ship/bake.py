"""UV-packs all mechanical parts into one atlas and bakes procedural PBR materials + AO with Cycles CPU.
usage: bake.py <work> [size=2048] [spp=16] ; writes mech_*.npy/png, ao_hull.npy, geo_uv.blend"""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from mesh import *; from hull import *; from kin import *
from mathutils import Matrix
from PIL import Image
W=sys.argv[1]; SZ=int(sys.argv[2]) if len(sys.argv)>2 else 2048; SPP=int(sys.argv[3]) if len(sys.argv)>3 else 16; ONLY=os.environ.get('PASSES','base,rm,normal,ao,hull').split(',')
REUSE=os.environ.get('REUSE'); bpy.ops.wm.open_mainfile(filepath=W+('/geo_uv.blend' if REUSE else '/geo.blend')); sc=bpy.context.scene
B=np.array([[1,0,0,0],[0,0,-1,0],[0,1,0,0],[0,0,0,1.]])
obs=[o for o in bpy.data.objects if o.type=='MESH']
ismech=lambda n:n.startswith('m_')
# ------------------------------------------------------------------ unique source set
src=[];seen={}; copies=[]
for o in obs:
    if not any(ismech(m.name) for m in o.data.materials): continue
    g=o.get('inst')
    if g and g in seen: copies.append((o,seen[g])); continue
    if g: seen[g]=o
    src.append(o)
P=pose(1,1,1)
def world(o,P): 
    j=o.get('joint',''); v=np.empty(len(o.data.vertices)*3); o.data.vertices.foreach_get('co',v); v=b2g(v.reshape(-1,3))
    return v@P[j][:3,:3].T+P[j][:3,3] if j else v
UV0=[];PRE=[];V=[];F_=[];MI=[];LC=[];OWN=[];off=0; mats=[]
for o in src:
    me=o.data; v=world(o,P); lc=np.empty(len(v)*3); me.attributes['lc'].data.foreach_get('vector',lc); V.append(v); LC.append(lc.reshape(-1,3))
    ul=me.uv_layers.get('UVMap'); pa=me.attributes.get('pre')
    for p in me.polygons:
        n=me.materials[p.material_index].name
        if not ismech(n): continue
        if n not in mats: mats.append(n)
        F_.append([off+i for i in p.vertices]); MI.append(mats.index(n)); OWN.append((o.name,p.index)); pr_=bool(pa and pa.data[p.index].value and ul); PRE.append(pr_); UV0.append([tuple(ul.data[l].uv) for l in p.loop_indices] if pr_ else None)
    off+=len(v)
V=np.concatenate(V);LC=np.concatenate(LC)
used=np.unique(np.concatenate([np.array(f) for f in F_])); rm=-np.ones(len(V),int); rm[used]=np.arange(len(used))
me=bpy.data.meshes.new('mechbake'); me.from_pydata([tuple(p) for p in g2b(V[used])],[],[[int(rm[i]) for i in f] for f in F_])
for n in mats: me.materials.append(mat(n))
me.polygons.foreach_set('material_index',MI); a=me.attributes.new('lc','FLOAT_VECTOR','POINT'); a.data.foreach_set('vector',LC[used].astype(np.float32).ravel()); me.uv_layers.new(name='UVMap')
T=bpy.data.objects.new('mechbake',me); sc.collection.objects.link(T)
me.polygons.foreach_set('use_smooth',[True]*len(me.polygons)); me.set_sharp_from_angle(angle=np.radians(38))
bpy.ops.object.select_all(action='DESELECT'); T.select_set(True); bpy.context.view_layer.objects.active=T
if REUSE:
    ud=me.uv_layers['UVMap'].data
    for p in me.polygons:
        o=bpy.data.objects[OWN[p.index][0]].data; ul=o.uv_layers['UVMap'].data
        for l,l2 in zip(p.loop_indices,o.polygons[OWN[p.index][1]].loop_indices): ud[l].uv=ul[l2].uv
    uvd=ud
else:
    sel=np.array([not x for x in PRE]); me.polygons.foreach_set('select',sel); me.vertices.foreach_set('select',[False]*len(me.vertices)); me.edges.foreach_set('select',[False]*len(me.edges))
    bpy.context.tool_settings.mesh_select_mode=(False,False,True)
    for p in me.polygons: p.select=bool(sel[p.index])
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.uv.smart_project(angle_limit=np.radians(62),island_margin=.001,area_weight=0,correct_aspect=True,scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT'); ud=me.uv_layers['UVMap'].data
    for p in me.polygons:
        if PRE[p.index]:
            for l,q in zip(p.loop_indices,UV0[p.index]): ud[l].uv=(q[0]+100,q[1])
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT'); bpy.ops.uv.average_islands_scale(); bpy.ops.object.mode_set(mode='OBJECT')
    LOW={'m_cabin':.35,'m_bay':.38,'m_heat':.5,'m_fabric':.3,'m_bell':.72,'m_bellin':.6,'m_gold':.8,'m_gasket':.6,'m_dark':.8}
    uvd=me.uv_layers['UVMap'].data; u=np.empty(len(uvd)*2); uvd.foreach_get('uv',u); u=u.reshape(-1,2)
    for p,(on,pi) in zip(me.polygons,OWN):
        f=LOW.get(mats[p.material_index],1.0)
        if on=='interior_dummy': f=.3
        if on.startswith(('mv_hatch','mv_ladder','mv_gear')) and 'door' not in on: f=1.15
        u[p.loop_start:p.loop_start+p.loop_total]*=f
    uvd.foreach_set('uv',u.ravel())
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.uv.select_all(action='SELECT')
    try: bpy.ops.uv.pack_islands(rotate=True,scale=True,margin_method='FRACTION',margin=3.0/SZ,shape_method='CONCAVE')
    except Exception as e: print('pack',e); bpy.ops.uv.pack_islands(margin=.0015)
    bpy.ops.object.mode_set(mode='OBJECT'); uvd=me.uv_layers['UVMap'].data; uvd.foreach_get('uv',u.ravel()) if False else None
u=np.empty(len(uvd)*2); uvd.foreach_get('uv',u); u=u.reshape(-1,2); print('uv range',u.min(0),u.max(0))
# coverage + density
ar=0;wa=0
for p in me.polygons:
    q=u[p.loop_start:p.loop_start+p.loop_total]; ar+=abs(np.sum(q[:,0]*np.roll(q[:,1],-1)-q[:,1]*np.roll(q[:,0],-1)))/2; wa+=p.area
print('coverage %.2f  world %.1f m2  density %.0f px/m'%(ar,wa,np.sqrt(ar/wa)*SZ))
am={}
for p in me.polygons: k=(mats[p.material_index],OWN[p.index][0]); am[k]=am.get(k,0)+p.area
print(sorted(((round(v,1),)+k for k,v in am.items()),reverse=True)[:24])
dn={}
for p,(on,pi) in zip(me.polygons,OWN):
    q=u[p.loop_start:p.loop_start+p.loop_total]; a_=abs(np.sum(q[:,0]*np.roll(q[:,1],-1)-q[:,1]*np.roll(q[:,0],-1)))/2; e=dn.setdefault((mats[p.material_index],on),[0,0]); e[0]+=a_; e[1]+=p.area
for k,e in sorted(dn.items(),key=lambda t:-t[1][0])[:16]: print('D',k,'uvshare %.3f dens %.0f'%(e[0],np.sqrt(e[0]/max(e[1],1e-9))*SZ))
# write back to sources + copies
tab={}
for p,(on,pi) in zip(me.polygons,OWN): tab.setdefault(on,{})[pi]={}
inv=used
for p,(on,pi) in zip(me.polygons,OWN):
    d=tab[on][pi]; o=bpy.data.objects[on]
    for k,li in enumerate(p.loop_indices): d[k]=u[li]
bad=[]
def assign(o,t):
    m=o.data; ul=m.uv_layers.get('UVMap') or m.uv_layers.new(name='UVMap'); so=bpy.data.objects[t].data
    for pi,d in tab[t].items():
        p=m.polygons[pi]; sp=so.polygons[pi]; order=list(sp.vertices)
        vs=list(p.vertices)
        for k,li in enumerate(p.loop_indices): ul.data[li].uv=d[order.index(vs[k])] if vs[k] in order else bad.append(o.name) or (0,0)
for o in src: assign(o,o.name)
for o,s in copies: 
    if len(o.data.polygons)!=len(s.data.polygons): print('TOPOLOGY MISMATCH',o.name,s.name); continue
    assign(o,s.name)
print('bad loops',len(bad),set(bad)); bpy.data.objects.remove(T); REUSE or bpy.ops.wm.save_as_mainfile(filepath=W+'/geo_uv.blend',compress=True)
T=bpy.data.objects.new('mechbake',me); sc.collection.objects.link(T)
if ONLY==['uv']: sys.exit()
# ------------------------------------------------------------------ materials
def L_(*c): c=np.array(c,float)/255; return tuple(np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4))
SPEC={ # col, rough, metal, edge wear colour(metal) amount, dirt amount, bump kind
 'm_white':(L_(205,203,197),.48,0,.55,.55,'paint'),'m_grey':(L_(118,120,122),.5,0,.6,.6,'paint'),'m_alu':((.52,.52,.53),.36,1,.2,.45,'brushed'),'m_ti':((.36,.33,.30),.40,1,.25,.55,'brushed'),
 'm_bell':((.34,.30,.27),.42,1,.1,.6,'tubes240'),'m_bell_s':((.32,.29,.26),.42,1,.1,.6,'tubes110'),'m_bellin':((.085,.075,.068),.55,.6,0,.08,'tubes240'),'m_bellin_s':((.085,.075,.068),.55,.6,0,.08,'tubes110'),
 'm_gold':((.80,.46,.13),.24,1,0,.35,'mli'),'m_silver':((.70,.70,.70),.24,1,0,.35,'mli'),'m_foot':((.62,.52,.38),.40,1,.2,.6,'mlisoft'),'m_dark':((.030,.030,.032),.52,.0,.35,.3,'paint'),'m_rubber':((.02,.02,.02),.85,0,0,.4,'paint'),
 'm_rail':(L_(196,150,58),.45,0,.75,.45,'paint'),'m_cabin':(L_(196,196,190),.55,0,.3,.14,'panel'),'m_bay':(L_(150,155,140),.55,0,.4,.45,'panel'),'m_gasket':((.018,.018,.018),.6,0,0,.2,'paint'),
 'm_rcsin':((.075,.068,.062),.5,.7,0,.6,'paint'),'m_heat':((.20,.17,.15),.45,.9,.1,.8,'brushed'),'m_sensor':((.012,.012,.016),.06,0,0,.0,'none'),'m_chrome':((.62,.62,.63),.14,1,0,.25,'none'),'m_hose':((.40,.38,.35),.42,1,0,.6,'hose'),'m_fabric':(L_(58,64,74),.9,0,0,.3,'fabric')}
def build(name):
    col,ro,me_,ew,di,bk=SPEC[name]; m=bpy.data.materials[name]; m.use_nodes=True; nt=m.node_tree; nt.nodes.clear(); N=nt.nodes.new; Lk=nt.links.new
    def node(t,**k):
        n=N(t)
        for a,b in k.items(): setattr(n,a,b)
        return n
    def math_(op,a,b=None,c=None,clamp=False):
        n=node('ShaderNodeMath',operation=op,use_clamp=clamp)
        for i,x in enumerate((a,b,c)):
            if x is None: continue
            if isinstance(x,(int,float)): n.inputs[i].default_value=x
            else: Lk(x,n.inputs[i])
        return n.outputs[0]
    def mix(f,a,b):
        n=node('ShaderNodeMix',data_type='RGBA'); 
        for s,x in ((0,f),(6,a),(7,b)):
            if isinstance(x,(int,float)): n.inputs[s].default_value=x
            elif isinstance(x,tuple): n.inputs[s].default_value=(*x,1)
            else: Lk(x,n.inputs[s])
        return n.outputs[2]
    geo=node('ShaderNodeNewGeometry'); pos=geo.outputs['Position']
    def noise_(scale,det=4,vec=pos,dist=0,stretch=None):
        if stretch:
            mp=node('ShaderNodeMapping'); mp.inputs['Scale'].default_value=stretch; Lk(vec,mp.inputs[0]); vec=mp.outputs[0]
        n=node('ShaderNodeTexNoise'); n.inputs['Scale'].default_value=scale; n.inputs['Detail'].default_value=det; n.inputs['Distortion'].default_value=dist; Lk(vec,n.inputs['Vector']); return n.outputs[0]
    def ramp_(x,a,b): n=node('ShaderNodeMapRange',interpolation_type='SMOOTHSTEP'); Lk(x,n.inputs[0]); n.inputs[1].default_value=a; n.inputs[2].default_value=b; return n.outputs[0]
    n1=noise_(6,5); n2=noise_(38,4); n3=noise_(1.3,4)
    # dirt from AO
    ao=node('ShaderNodeAmbientOcclusion',samples=6); ao.inputs['Distance'].default_value=.16; crev=math_('SUBTRACT',1,ao.outputs['AO'])
    dirt=math_('MULTIPLY',ramp_(math_('ADD',math_('MULTIPLY',crev,.9),math_('MULTIPLY',n1,.35)),.30,.80),di,clamp=True)
    # edge wear
    bev=node('ShaderNodeBevel',samples=4); bev.inputs[0].default_value=.007; dp=node('ShaderNodeVectorMath',operation='DOT_PRODUCT'); Lk(bev.outputs[0],dp.inputs[0]); Lk(geo.outputs['True Normal'],dp.inputs[1])
    edge=math_('MULTIPLY',ramp_(math_('ADD',math_('SUBTRACT',1,dp.outputs['Value']),math_('MULTIPLY',math_('SUBTRACT',n2,.5),.16)),.05,.16),ew,clamp=True)
    # base
    tone=mix(ramp_(n3,.3,.7),tuple(c*.86 for c in col),tuple(min(1,c*1.08) for c in col)); tone=mix(math_('MULTIPLY',ramp_(n2,.45,.75),.12),tone,tuple(c*.72 for c in col))
    if name in('m_gold',): tone=mix(math_('MULTIPLY',ramp_(noise_(3.5,3),.42,.72),.45),tone,(.66,.31,.07))
    if name in('m_bell','m_bell_s','m_ti','m_heat'):         # heat tint
        t=noise_(3.0,4); tone=mix(math_('MULTIPLY',ramp_(t,.50,.72),.55),tone,(.30,.21,.13)); tone=mix(math_('MULTIPLY',ramp_(t,.30,.42),.0),tone,(.2,.22,.33))
    if name.startswith('m_bell') and not name.startswith('m_bellin'):
        sp=node('ShaderNodeSeparateXYZ'); at=node('ShaderNodeAttribute',attribute_name='lc'); Lk(at.outputs['Vector'],sp.inputs[0]); z=sp.outputs[2]; mx=2.1 if name=='m_bell' else .66
        tone=mix(math_('MULTIPLY',ramp_(z,mx*.30,mx*.0),.55),tone,(.20,.16,.20)); tone=mix(math_('MULTIPLY',ramp_(z,mx*.72,mx),.45),tone,(.42,.33,.22))
    if name.startswith('m_bellin'):
        sp=node('ShaderNodeSeparateXYZ'); at=node('ShaderNodeAttribute',attribute_name='lc'); Lk(at.outputs['Vector'],sp.inputs[0]); z=sp.outputs[2]; mx=1.9 if name=='m_bellin' else .6
        tone=mix(ramp_(z,mx*.05,mx*.75),(.17,.15,.135),tone); an_=math_('ARCTAN2',sp.outputs[1],sp.outputs[0]); cv=node('ShaderNodeCombineXYZ'); Lk(math_('MULTIPLY',math_('COSINE',an_),14 if name=='m_bellin' else 7),cv.inputs[0]); Lk(math_('MULTIPLY',math_('SINE',an_),14 if name=='m_bellin' else 7),cv.inputs[1]); Lk(math_('MULTIPLY',z,.9),cv.inputs[2])
        stk=noise_(1.0,5,vec=cv.outputs[0]); tone=mix(math_('MULTIPLY',ramp_(stk,.42,.68),.55),tone,(.032,.030,.028)); tone=mix(math_('MULTIPLY',ramp_(stk,.42,.25),.35),tone,(.20,.17,.145)); n1=stk; n2=stk
    base=mix(edge,tone,(.45,.44,.42)); metal=math_('ADD',me_*1.0,math_('MULTIPLY',edge,1-me_),clamp=True) if me_<1 else None
    dcol=(.055,.046,.037); base=mix(dirt,base,dcol)
    # regolith dust on low parts
    sp2=node('ShaderNodeSeparateXYZ'); Lk(pos,sp2.inputs[0]); hh=sp2.outputs[2]
    nz=node('ShaderNodeSeparateXYZ'); Lk(geo.outputs['Normal'],nz.inputs[0])
    du=math_('ADD',ramp_(hh,-2.25,-2.98),math_('MULTIPLY',ramp_(nz.outputs[2],.2,.9),ramp_(hh,-1.6,-2.8))); dust=math_('MULTIPLY',ramp_(math_('ADD',math_('MULTIPLY',du,.55),math_('MULTIPLY',n1,.7)),.50,.95),.88,clamp=True)
    base=mix(dust,base,(.165,.150,.132))
    rough=math_('ADD',ro,math_('ADD',math_('MULTIPLY',math_('SUBTRACT',n1,.5),.30),math_('MULTIPLY',dirt,.30)),clamp=True); rough=math_('ADD',math_('MULTIPLY',rough,math_('SUBTRACT',1,dust)),math_('MULTIPLY',dust,.93),clamp=True)
    met=metal if metal is not None else me_; met=math_('MULTIPLY',math_('MULTIPLY',met,math_('SUBTRACT',1,math_('MULTIPLY',dirt,.75))),math_('SUBTRACT',1,dust))
    # bump
    h=None; dist=.004
    if bk=='mli' or bk=='mlisoft':
        w=node('ShaderNodeTexNoise'); w.inputs['Scale'].default_value=7; w.inputs['Detail'].default_value=3; Lk(pos,w.inputs['Vector']); vm=node('ShaderNodeVectorMath',operation='MULTIPLY_ADD'); Lk(w.outputs[1],vm.inputs[0]); vm.inputs[1].default_value=(.10,)*3; Lk(pos,vm.inputs[2])
        hs=None
        for sc_,am in ((4.2,1.0),(10,.40),(24,.13)):
            vo=node('ShaderNodeTexVoronoi',feature='F1',distance='MINKOWSKI' if False else 'EUCLIDEAN'); vo.inputs['Scale'].default_value=sc_; Lk(vm.outputs[0],vo.inputs['Vector']); q=math_('MULTIPLY',vo.outputs['Distance'],am); hs=q if hs is None else math_('ADD',hs,q)
        h=hs; dist=.060 if bk=='mli' else .016
    elif bk.startswith('tubes'):
        sp=node('ShaderNodeSeparateXYZ'); at=node('ShaderNodeAttribute',attribute_name='lc'); Lk(at.outputs['Vector'],sp.inputs[0]); an=math_('ARCTAN2',sp.outputs[1],sp.outputs[0]); h=math_('ABSOLUTE',math_('SINE',math_('MULTIPLY',an,int(bk[5:])/2))); dist=.006 if bk=='tubes240' else .005
    elif bk=='brushed': h=noise_(120,2,stretch=(1,1,.15)); dist=.0010
    elif bk=='paint': h=math_('ADD',noise_(60,3),math_('MULTIPLY',edge,-1.5)); dist=.0012
    elif bk=='panel':
        br=node('ShaderNodeTexBrick'); br.inputs['Scale'].default_value=1; br.inputs['Mortar Size'].default_value=.006; br.inputs['Brick Width'].default_value=.48; br.inputs['Row Height'].default_value=.36; br.inputs['Color1'].default_value=(1,1,1,1); br.inputs['Color2'].default_value=(1,1,1,1); br.inputs['Mortar'].default_value=(0,0,0,1)
        cb=node('ShaderNodeCombineXYZ'); s3=node('ShaderNodeSeparateXYZ'); Lk(pos,s3.inputs[0]); Lk(math_('ADD',s3.outputs[0],s3.outputs[1]),cb.inputs[0]); Lk(s3.outputs[2],cb.inputs[1]); Lk(cb.outputs[0],br.inputs['Vector']); h=br.outputs[0]; dist=.004
        base=mix(math_('MULTIPLY',math_('SUBTRACT',1,h),.6),base,(.05,.05,.045))
    elif bk=='hose': 
        at=node('ShaderNodeAttribute',attribute_name='lc'); s3=node('ShaderNodeSeparateXYZ'); Lk(at.outputs['Vector'],s3.inputs[0]); h=math_('SINE',math_('MULTIPLY',s3.outputs[1],420)); dist=.002
    elif bk=='fabric': h=noise_(200,2); dist=.002
    pr=node('ShaderNodeBsdfPrincipled'); 
    if h is not None: bp=node('ShaderNodeBump'); bp.inputs['Strength'].default_value=1; bp.inputs['Distance'].default_value=dist; Lk(h,bp.inputs['Height']); Lk(bev.outputs[0],bp.inputs['Normal']); Lk(bp.outputs[0],pr.inputs['Normal'])
    else: Lk(bev.outputs[0],pr.inputs['Normal'])
    out=node('ShaderNodeOutputMaterial'); em=node('ShaderNodeEmission'); cb=node('ShaderNodeCombineXYZ')
    for i,x in ((0,rough),(1,met)):
        if isinstance(x,(int,float)): cb.inputs[i].default_value=x
        else: Lk(x,cb.inputs[i])
    im=node('ShaderNodeTexImage',name='BAKE'); nt.nodes.active=im
    return dict(nt=nt,pr=pr,out=out,em=em,base=base,rm=cb.outputs[0],im=im)
MT_={n:build(n) for n in mats}
# occluders: everything else
occ=[]
for o in obs:
    o.hide_render=o.name in('canopy_glass','engine_glow','interior_glow','light_land','light_nav'); j=o.get('joint','')
    if j: o.matrix_world=Matrix((B@P[j]@B.T).tolist())
    if o in src:        # keep only its H faces as occluder
        if any(m.name=='H' for m in o.data.materials):
            b=bmesh.new(); b.from_mesh(o.data); hi=[k for k,m in enumerate(o.data.materials) if m.name=='H']; bmesh.ops.delete(b,geom=[f for f in b.faces if f.material_index not in hi],context='FACES'); nm=o.data.copy(); b.to_mesh(nm); b.free(); o.data=nm
        else: o.hide_render=True
sc.render.engine='CYCLES'; cy=sc.cycles; cy.device='CPU'; cy.samples=SPP; cy.max_bounces=1; cy.use_denoising=False; sc.render.threads_mode='FIXED'; sc.render.threads=3
sc.render.bake.margin=6; sc.render.bake.use_clear=True
wd=bpy.data.worlds.new('w'); sc.world=wd; wd.light_settings.distance=1.2
bpy.ops.object.select_all(action='DESELECT'); T.select_set(True); bpy.context.view_layer.objects.active=T
me.polygons.foreach_set('use_smooth',[True]*len(me.polygons)); me.set_sharp_from_angle(angle=np.radians(38))
uvb=np.empty(len(me.uv_layers['UVMap'].data)*2,np.float32); me.uv_layers['UVMap'].uv.foreach_get('vector',uvb); uvb=uvb.reshape(-1,2)
def bake(kind,typ,q=1):
    """q>1: bakes the atlas in q x q tiles of SZ px (final size q*SZ) to keep memory low; finished tiles are kept (resume)"""
    for ty in range(q):
        for tx in range(q):
            fn=f'{W}/tile_{kind}_{tx}{ty}.npy'
            if os.path.exists(fn): continue
            me.uv_layers['UVMap'].uv.foreach_set('vector',((uvb*q)-np.array([tx,ty])).astype(np.float32).ravel()); me.update()
            im=bpy.data.images.new(kind,SZ,SZ,alpha=False,float_buffer=True); im.colorspace_settings.name='Non-Color'
            for d in MT_.values():
                d['im'].image=im; nt=d['nt']
                if typ=='EMIT': nt.links.new(d[kind],d['em'].inputs[0]); nt.links.new(d['em'].outputs[0],d['out'].inputs[0])
                else: nt.links.new(d['pr'].outputs[0],d['out'].inputs[0])
            bpy.ops.object.bake(type=typ); a=np.empty(SZ*SZ*4,np.float32); im.pixels.foreach_get(a); np.save(fn,a.reshape(SZ,SZ,4)[...,:3].astype(np.float16)); bpy.data.images.remove(im); print('baked',kind,tx,ty,flush=True)
    np.save(f'{W}/mech_{kind}.npy',np.concatenate([np.concatenate([np.load(f'{W}/tile_{kind}_{x}{y}.npy') for x in range(q)],1) for y in range(q)],0))
for k,t in (('rm','EMIT'),('ao','AO'),('base','EMIT'),('normal','NORMAL')):
    if k in ONLY: bake(k,t,int(os.environ.get('Q_'+k,1)))
# ------------------------------------------------------------------ hull AO (all doors closed)
if 'hull' in ONLY:
    HS=1024; Hm=bpy.data.materials['H']; Hm.use_nodes=True; im=bpy.data.images.new('aoh',HS,HS,alpha=False,float_buffer=True); n=Hm.node_tree.nodes.new('ShaderNodeTexImage'); n.image=im; Hm.node_tree.nodes.active=n
    P0=pose(0,0,0); T.hide_render=True
    bpy.ops.wm.open_mainfile(filepath=W+'/geo_uv.blend'); sc=bpy.context.scene; sc.render.engine='CYCLES'; sc.cycles.samples=48; sc.render.threads_mode='FIXED'; sc.render.threads=3; wd=bpy.data.worlds.new('w'); sc.world=wd; wd.light_settings.distance=1.5; sc.render.bake.margin=8
    im=bpy.data.images.new('aoh',HS,HS,alpha=False,float_buffer=True); im.colorspace_settings.name='Non-Color'
    for m in bpy.data.materials:
        m.use_nodes=True; n=m.node_tree.nodes.new('ShaderNodeTexImage'); n.image=im if m.name=='H' else bpy.data.images.new('dummy',8,8); m.node_tree.nodes.active=n
    sel=[]
    for o in bpy.data.objects:
        if o.type!='MESH': continue
        j=o.get('joint',''); o.hide_render=o.name in('engine_glow','interior_glow') or ('leg' in j or 'oleo' in j or 'foot' in j or 'act' in j)
        if j: o.matrix_world=Matrix((B@P0[j]@B.T).tolist())
        if any(m.name=='H' for m in o.data.materials): sel.append(o)
        o.data.polygons.foreach_set('use_smooth',[True]*len(o.data.polygons)); o.data.set_sharp_from_angle(angle=.6)
    bpy.ops.object.select_all(action='DESELECT'); 
    sc.render.bake.use_clear=False
    for o in sel:
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active=o; bpy.ops.object.bake(type='AO')
    a=np.empty(HS*HS*4,np.float32); im.pixels.foreach_get(a); a=a.reshape(HS,HS,4)[...,0]; np.save(W+'/ao_hull.npy',a); print('hull ao',a.mean())
