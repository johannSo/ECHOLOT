"""Light map: R = daylight through the windows (white, radiance 1 outside), G = flood lamps, B = displays. One Cycles bake, grey albedo.
usage: bake.py <work> [res=1024] [spp=64]"""
import sys,numpy as np,bpy,time
W=sys.argv[1]; RES=int(sys.argv[2]) if len(sys.argv)>2 else 1024; SPP=int(sys.argv[3]) if len(sys.argv)>3 else 64; t0=time.time()
d=np.load(W+'/mesh.npz'); V,tri,uv1,mat,node,col,host,small=[d[k] for k in ('V','tri','uv1','mat','node','col','host','small')]
bpy.ops.wm.read_factory_settings(use_empty=True); sc=bpy.context.scene; g2b=lambda p:np.stack([p[...,0],-p[...,2],p[...,1]],-1)
def M(n,rgb=None,em=None):
    m=bpy.data.materials.new(n); m.use_nodes=True; t=m.node_tree; t.nodes.clear(); o=t.nodes.new('ShaderNodeOutputMaterial')
    if em: s=t.nodes.new('ShaderNodeEmission'); s.inputs[0].default_value=(*em[0],1); s.inputs[1].default_value=em[1]
    else: s=t.nodes.new('ShaderNodeBsdfDiffuse'); s.inputs[0].default_value=(rgb,)*3+(1,)
    t.links.new(s.outputs[0],o.inputs[0]); return m
lum=col@np.array([.2126,.7152,.0722]); alb=dict(atlas=.12,paint=.80,quilt=.03,blanket=.75,canvas=.75); a=np.array([alb.get(m,.1) for m in mat])*np.where(mat=='atlas',1,lum); q=np.clip(np.round(a*12),0,10).astype(int)
def obj(n,sel,mats,mi,uv=None):
    iv,ix=np.unique(tri[sel],return_inverse=True); ix=ix.reshape(-1,3); me=bpy.data.meshes.new(n); me.from_pydata([tuple(p) for p in g2b(V[iv])],[],[list(map(int,t)) for t in ix]); [me.materials.append(m) for m in mats]; me.polygons.foreach_set('material_index',mi)
    if uv is not None: u=me.uv_layers.new(name='UVMap'); w=uv.copy(); w[...,1]=1-w[...,1]; u.data.foreach_set('uv',w.astype(np.float32).ravel())
    o=bpy.data.objects.new(n,me); sc.collection.objects.link(o); return o
grey=[M('g%d'%i,max(.02,i/12)) for i in range(11)]; img=bpy.data.images.new('lm',RES,RES,float_buffer=True,alpha=False); img.colorspace_settings.name='Non-Color'
for m in grey: n=m.node_tree.nodes.new('ShaderNodeTexImage'); n.image=img; m.node_tree.nodes.active=n
H=np.flatnonzero(host); T=obj('host',H,grey,q[H],uv1[H])
# medium sized details as occluders, small ones are covered by painted contact shadows
O=np.flatnonzero(~host&~small&~np.isin(mat,['glass','screen','flood_lamps'])&~np.char.startswith(mat.astype(str),'btn')); obj('occ',O,grey,q[O])
E1=np.flatnonzero(mat=='flood_lamps'); obj('flood',E1,[M('fl',em=((0,1,0),55.))],np.zeros(len(E1),int)); E2=np.flatnonzero(mat=='screen'); obj('scr',E2,[M('sc',em=((0,0,1),6.))],np.zeros(len(E2),int))
G=np.flatnonzero(mat=='glass'); vg=V[tri[G]]; n=np.cross(vg[:,1]-vg[:,0],vg[:,2]-vg[:,0]); n/=np.linalg.norm(n,axis=1,keepdims=True); p=bpy.data.meshes.new('win'); c=(vg-n[:,None]*0+(-n[:,None])*.004); p.from_pydata([tuple(x) for x in g2b(c.reshape(-1,3))],[],[[i*3,i*3+1,i*3+2] for i in range(len(G))]); p.materials.append(M('win',em=((1,0,0),1.))); sc.collection.objects.link(bpy.data.objects.new('win',p))
# general cabin flood: soft panel lights at the overhead edges, eyebrow strip onto the seat
def area(loc,to,sx,sy,w):
    l=bpy.data.lights.new('a','AREA'); l.shape='RECTANGLE'; l.size=sx; l.size_y=sy; l.energy=w; l.color=(0,1,0); o=bpy.data.objects.new('a',l); from mathutils import Vector; a=Vector(g2b(np.array(loc,float))); b=Vector(g2b(np.array(to,float))); o.location=a; o.rotation_euler=(b-a).to_track_quat('-Z','Y').to_euler(); sc.collection.objects.link(o)
area((0,.375,-.49),(0,-.9,-.25),.7,.03,3.2); area((-.475,.40,.1),(.1,-1.,.0),.03,.8,1.8); area((.475,.40,.1),(-.1,-1.,.0),.03,.8,1.8); area((0,-.17,-.72),(0,.45,-.45),.75,.02,.55); area((0,-.50,-1.25),(0,-1.2,-1.0),.6,.02,.7)
w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(0,0,0,1) if 'Background' in w.node_tree.nodes else None
sc.render.engine='CYCLES'; cy=sc.cycles; cy.device='CPU'; cy.samples=SPP; cy.max_bounces=5; cy.diffuse_bounces=5; cy.caustics_reflective=False; cy.sample_clamp_indirect=4; cy.use_adaptive_sampling=False; sc.render.bake.margin=6; sc.render.bake.use_pass_direct=True; sc.render.bake.use_pass_indirect=True; sc.render.bake.use_pass_color=False
bpy.context.view_layer.objects.active=T; T.select_set(True); bpy.ops.object.bake(type='DIFFUSE',pass_filter={'DIRECT','INDIRECT'}); a=np.empty(RES*RES*4,np.float32); img.pixels.foreach_get(a); a=a.reshape(RES,RES,4)[::-1,:,:3]; np.save(W+'/lm.npy',a); print('bake %.0fs'%(time.time()-t0),[np.percentile(a[...,k][a[...,k]>0],[5,50,95,99.5]).round(3) for k in range(3)])
