"""saves tools/ship/kormoran.blend with the baked textures packed at reduced size (reference/editing file)"""
import sys,os,bpy; from PIL import Image
W=sys.argv[1]; D=os.path.dirname(os.path.abspath(__file__)); bpy.ops.wm.open_mainfile(filepath=W+'/geo_uv.blend')
im={}
for k in ('hull','mech'):
    for c in ('base','normal','orm'):
        f=f'{W}/{k}_{c}_bl.webp'; Image.open(f'{W}/{k}_{c}.png').transpose(Image.FLIP_TOP_BOTTOM).resize((2048,2048),Image.LANCZOS).save(f,quality=85); i=bpy.data.images.load(f); i.pack(); i.name=f'{k}_{c}'; im[k,c]=i
        if c!='base': i.colorspace_settings.name='Non-Color'
for m in bpy.data.materials:
    k='hull' if m.name=='H' else 'mech' if m.name.startswith('m_') else None
    m.use_nodes=True
    if not k: continue
    nt=m.node_tree; nt.nodes.clear(); N=nt.nodes.new; L=nt.links.new; o=N('ShaderNodeOutputMaterial'); b=N('ShaderNodeBsdfPrincipled'); L(b.outputs[0],o.inputs[0]); t={}
    for c in ('base','normal','orm'): t[c]=N('ShaderNodeTexImage'); t[c].image=im[k,c]
    s=N('ShaderNodeSeparateColor'); L(t['orm'].outputs[0],s.inputs[0]); L(s.outputs[1],b.inputs['Roughness']); L(s.outputs[2],b.inputs['Metallic']); L(t['base'].outputs[0],b.inputs['Base Color'])
    n=N('ShaderNodeNormalMap'); L(t['normal'].outputs[0],n.inputs['Color']); L(n.outputs[0],b.inputs['Normal'])
bpy.ops.wm.save_as_mainfile(filepath=D+'/kormoran.blend',compress=True); print('blend',os.path.getsize(D+'/kormoran.blend')/1e6,'MB')
