"""Cycles preview of the raw build (no browser needed). usage: preview.py <work> <out-prefix> view,view [w h spp]"""
import sys,numpy as np,bpy
from mathutils import Euler,Vector
W,OUT,VS=sys.argv[1:4]; RW,RH,SPP=[int(x) for x in (sys.argv[4:7] or (800,450,24))]
d=np.load(W+'/mesh.npz'); V,tri,uv0,N,mat,node,col=[d[k] for k in ('V','tri','uv0','N','mat','node','col')]; mat=mat.astype(str)
bpy.ops.wm.read_factory_settings(use_empty=True); sc=bpy.context.scene; g2b=lambda p:np.stack([p[...,0],-p[...,2],p[...,1]],-1)
def M(n):
    m=bpy.data.materials.new(n); m.use_nodes=True; t=m.node_tree; b=t.nodes.get('Principled BSDF') or t.nodes.new('ShaderNodeBsdfPrincipled'); k={'atlas':'panel'}.get(n,n)
    if n in('atlas','paint','quilt','blanket','canvas') or n.startswith('btn'):
        k='panel' if n.startswith('btn') else k; i=t.nodes.new('ShaderNodeTexImage'); i.image=bpy.data.images.load(f'{W}/{"panel_rgb" if k=="panel" else k+"_base"}.png'); o=t.nodes.new('ShaderNodeTexImage'); o.image=bpy.data.images.load(f'{W}/{k}_orm.png'); o.image.colorspace_settings.name='Non-Color'; s=t.nodes.new('ShaderNodeSeparateColor'); t.links.new(o.outputs[0],s.inputs[0]); t.links.new(s.outputs[1],b.inputs['Roughness']); t.links.new(s.outputs[2],b.inputs['Metallic']); v=t.nodes.new('ShaderNodeVertexColor'); v.layer_name='Col'; x=t.nodes.new('ShaderNodeMix'); x.data_type='RGBA'; x.blend_type='MULTIPLY'; x.inputs['Factor'].default_value=1; t.links.new(i.outputs[0],x.inputs[6]); t.links.new(v.outputs[0],x.inputs[7]); t.links.new(x.outputs[2],b.inputs['Base Color'])
    elif n=='flood_lamps': b.inputs['Emission Color'].default_value=(1,.8,.6,1); b.inputs['Emission Strength'].default_value=30
    elif n=='screen': b.inputs['Base Color'].default_value=(.01,.01,.01,1); b.inputs['Emission Color'].default_value=(.3,.45,.6,1); b.inputs['Emission Strength'].default_value=.5
    return m
for n in sorted(set(mat)):
    if n=='glass': continue
    s=np.flatnonzero(mat==n); iv,ix=np.unique(tri[s],return_inverse=True); ix=ix.reshape(-1,3); me=bpy.data.meshes.new(n); me.from_pydata([tuple(p) for p in g2b(V[iv])],[],[list(map(int,t)) for t in ix]); me.materials.append(M(n)); u=uv0[s].copy(); u=u/4096 if n=='atlas' or n.startswith('btn') else u; u[...,1]=1-u[...,1]; l=me.uv_layers.new(name='UVMap'); l.data.foreach_set('uv',u.astype(np.float32).ravel()); a=me.color_attributes.new('Col','FLOAT_COLOR','CORNER'); c=np.ones((len(s)*3,4),np.float32); c[:,:3]=np.repeat(col[s],3,0); a.data.foreach_set('color',c.ravel()); me.polygons.foreach_set('use_smooth',[True]*len(s)); me.normals_split_custom_set([tuple(q) for q in g2b(N[s]).reshape(-1,3)]); sc.collection.objects.link(bpy.data.objects.new(n,me))
l=bpy.data.lights.new('s','SUN'); l.energy=6; l.angle=.01; o=bpy.data.objects.new('s',l); sc.collection.objects.link(o); w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; bg=[n for n in w.node_tree.nodes if n.type=='BACKGROUND'][0]; bg.inputs[0].default_value=(.30,.36,.46,1); bg.inputs[1].default_value=1.
D=np.pi/180; VW=dict(fwd=(0,0,62),down=(0,-52,62),up=(0,52,62),up2=(35,62,62),left=(75,-22,62),right=(-75,-22,62),back=(150,-8,62),backr=(-145,-10,62),left2=(60,25,62),room=((1.0,.3,1.25),(-.2,-.5,-.6),80),door=((.5,-.1,.2),(-.34,-.6,1.5),62),stick=((.15,-.1,.1),(.42,-.42,-.27),45),ped=((0,-.45,-.35),(0,-1.1,-1.1),70),seat=((.1,.25,-.5),(0,-.6,.1),75),port=((.2,.1,.9),(-1.3,-.8,.9),70),draw=((.35,-.1,-.15),(.86,-.37,-.36),30))
cam=bpy.data.cameras.new('c'); co=bpy.data.objects.new('c',cam); sc.collection.objects.link(co); sc.camera=co; cam.sensor_fit='VERTICAL'; cam.clip_start=.02
sc.render.engine='CYCLES'; sc.cycles.samples=SPP; sc.cycles.max_bounces=4; sc.cycles.use_denoising=True; sc.render.resolution_x=RW; sc.render.resolution_y=RH; sc.view_settings.view_transform='AgX'; sc.view_settings.exposure=1.2; sc.render.image_settings.file_format='JPEG'
sd=Vector(g2b(np.array([.55,.5,-.62]))); o.rotation_euler=(-sd).to_track_quat('-Z','Y').to_euler()
for v in VS.split(','):
    a,b,f=VW[v]; cam.angle=f*D
    if isinstance(a,tuple): p=Vector(g2b(np.array(a,float))); co.location=p; co.rotation_euler=(Vector(g2b(np.array(b,float)))-p).to_track_quat('-Z','Y').to_euler()
    else: co.location=(0,0,0); co.rotation_euler=Euler((np.pi/2+b*D,0,a*D),'XYZ')
    sc.render.filepath=OUT+v+'.jpg'; bpy.ops.render.render(write_still=True)
