"""quick look render: python clay.py <work> <out prefix> gear hatch caps view[,view...] [w h spp] """
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import bpy,json,numpy as np
from mathutils import Matrix,Vector
from kin import pose
W,OUT=sys.argv[1:3]; g,h,c=map(float,sys.argv[3:6]); views=sys.argv[6].split(',')
w_,h_,spp=(list(map(int,sys.argv[7:10]))+[800,450,16][len(sys.argv[7:10]):])
bpy.ops.wm.open_mainfile(filepath=W+'/geo.blend')
B=np.array([[1,0,0,0],[0,0,-1,0],[0,1,0,0],[0,0,0,1.]])
P=pose(g,h,c)
for o in bpy.data.objects:
    j=o.get('joint','')
    if j: o.matrix_world=Matrix((B@P[j]@B.T).tolist())
COL=dict(H=(.35,.35,.36),m_white=(.7,.7,.68),m_gold=(.8,.5,.1),m_silver=(.6,.6,.62),m_dark=(.04,.04,.045),m_grey=(.3,.3,.3),m_alu=(.55,.55,.56),m_ti=(.3,.28,.26),m_bell=(.35,.32,.3),m_bellin=(.1,.08,.07),m_chrome=(.7,.7,.7),m_rail=(.7,.5,.1),m_cabin=(.5,.52,.5),m_bay=(.45,.5,.4),m_gasket=(.03,.03,.03),glow=(1,.5,.2),glass=(.1,.12,.14),m_sensor=(.02,.02,.03),m_foot=(.6,.45,.15),nav_red=(1,0,0),nav_green=(0,1,0))
for m in bpy.data.materials:
    m.use_nodes=True; b=m.node_tree.nodes.get('Principled BSDF')
    if b is None: continue
    b.inputs['Base Color'].default_value=(*COL.get(m.name,(.4,.4,.4)),1); b.inputs['Roughness'].default_value=.5
    if m.name in('m_gold','m_silver','m_alu','m_ti','m_chrome','m_bell','m_foot'): b.inputs['Metallic'].default_value=.9; b.inputs['Roughness'].default_value=.35
    if os.environ.get('BF'):
        nt=m.node_tree; ge=nt.nodes.new('ShaderNodeNewGeometry'); mx=nt.nodes.new('ShaderNodeMixShader'); em=nt.nodes.new('ShaderNodeEmission'); em.inputs[0].default_value=(1,0,1,1)
        nt.links.new(ge.outputs['Backfacing'],mx.inputs[0]); nt.links.new(b.outputs[0],mx.inputs[1]); nt.links.new(em.outputs[0],mx.inputs[2]); nt.links.new(mx.outputs[0],nt.nodes['Material Output'].inputs[0])
for o in bpy.data.objects:
    if o.type=='MESH':
        o.data.polygons.foreach_set('use_smooth',[True]*len(o.data.polygons)); o.data.set_sharp_from_angle(angle=.6)
s=bpy.context.scene; s.render.engine='CYCLES'; s.cycles.samples=spp; s.cycles.use_denoising=True; s.cycles.max_bounces=4; s.render.threads_mode='FIXED'; s.render.threads=3
wd=bpy.data.worlds.new('w'); s.world=wd; wd.use_nodes=True; wd.node_tree.nodes['Background'].inputs[0].default_value=(.35,.4,.5,1); wd.node_tree.nodes['Background'].inputs[1].default_value=.35
sun=bpy.data.lights.new('s','SUN'); sun.energy=4; sun.angle=.01; so=bpy.data.objects.new('s',sun); s.collection.objects.link(so)
cam=bpy.data.cameras.new('c'); co=bpy.data.objects.new('c',cam); s.collection.objects.link(co); s.camera=co
# view: name:(eye, target, fov, sun direction (towards sun))
V=dict(front34=((-11,4.5,-15),(0,-.3,-.6),42,(-.6,.7,-.5)),side=((-26,0,0),(0,0,0),44,(-.7,.7,-.2)),top=((0,26,0.01),(0,0,0),44,(-.6,.7,-.3)),belly=((-7,-9,-12),(0,-.5,-.5),48,(-.5,-.7,-.4)),
 rear=((7,4,17),(0,-.2,3),42,(.5,.6,.7)),front=((0,.6,-22),(0,-.3,0),32,(-.5,.7,-.6)),gear=((-7.5,-1.6,-9),(-1.9,-1.9,-4.8),34,(-.7,.6,-.6)),hatch=((-8.5,-.4,-5.5),(-2.3,-.7,-3.2),40,(-.9,.5,-.3)),
 canopy=((-3.8,3.0,-10.5),(0,.9,-6.2),36,(-.6,.7,-.5)),engines=((3.5,1.5,14),(0,0,7.6),44,(.4,.6,.8)),bellyn=((-3,-7,-9),(0,-1,-3),50,(-.5,-.7,-.4)),nose=((-3.4,.9,-13.4),(0,-.3,-8.3),32,(-.7,.6,-.5)),dock=((-4,5.5,-5.5),(0,1.8,-2.2),42,(-.7,.6,-.4)),fin=((9,3,2),(3,.6,5.5),44,(.8,.5,-.2)),bellyr=((3,-7,9),(0,-1,3),52,(.5,-.7,.4)),underlow=((-9,-2.2,-10),(0,-1.2,0),40,(-.7,.45,-.5)))
f=lambda p:Vector((p[0],-p[2],p[1]))
for v in views:
    e,t,fov,sd=V[v]; co.location=f(e); d=f(t)-f(e); co.rotation_euler=d.to_track_quat('-Z','Y').to_euler(); cam.angle=np.radians(fov)
    if v=='top': co.rotation_euler=(0,0,0)
    so.rotation_euler=f(sd).to_track_quat('Z','Y').to_euler()
    s.render.resolution_x,s.render.resolution_y=w_,h_; s.render.filepath=f'{OUT}_{v}.png'; bpy.ops.render.render(write_still=True)
