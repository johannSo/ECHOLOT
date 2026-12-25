"""bodies/manifest_sky.json. usage: 45_manifest.py <scratch> <project>"""
import sys, json, os, glob
from PIL import Image
S,P=sys.argv[1:3]; B=P+'/public/assets/bodies/'; R=json.load(open(S+'/out/rings.json'))
def f(path,enc,note=''):
    p=B+path; d=dict(file=path,bytes=os.path.getsize(p),encoding=enc)
    if path.endswith(('webp','png')): d['size']=list(Image.open(p).size)
    if path.endswith('ktx2'):
        import struct; h=open(p,'rb').read(48); d['size']=list(struct.unpack('<II',h[20:28])); d['levels']=struct.unpack('<I',h[40:44])[0]
    if note: d['note']=note
    return d
band=lambda n,a,b,t: dict(name=n,innerKm=a,outerKm=b,medianTau=t)
M=dict(
 general=dict(projection='equirectangular, longitude -180..180 left to right (centre = 0 E), north up',uv='u = lonEast/360+0.5, v(top=0) = 0.5-lat/180; engine dir=(cos(lat)cos(lon), sin(lat), -cos(lat)sin(lon)) = SphereGeometry default UV rotated: lon = atan2(-dir.z, dir.x)',
  ktx2='Basis ETC1S with mipmaps. Needs KTX2Loader plus basis_transcoder.js/.wasm from three/examples/jsm/libs/basis served by the game. KTX2 rows are stored top row first: CompressedTexture ignores flipY, so sample with v = 0.5-lat/180 (= 1-uv.y of a SphereGeometry). WebP via TextureLoader keeps the usual flipY=true.',
  colour='srgb = set SRGBColorSpace; linear = NoColorSpace. Colour maps are albedo-like (no limb darkening, no shading).'),
 earth=dict(radiusEquatorKm=6378.1,radiusPolarKm=6356.8,meanRadiusKm=6371.0,obliquityDeg=23.44,maps=dict(
  day=f('earth/day.ktx2','srgb','cloud-free surface colour; deep ocean nearly uniform, use water map for gloss'),night=f('earth/night.webp','srgb','emission; multiply with ~0.02-0.05 of sunlit white, only for sunDot<0'),
  clouds=f('earth/clouds.ktx2','linear','single channel (R) opacity/thickness'),water=f('earth/water.webp','linear','single channel: 1 = water (glossy), 0 = land'),
  height=dict(file='earth/height_i16_2048x1024.bin.gz',bytes=os.path.getsize(B+'earth/height_i16_2048x1024.bin.gz'),size=[2048,1024],encoding='gzip, Int16LE metres, row-major, first row = north, first column = lon -180; bathymetry negative (min -9966, max 6233 after area averaging)'))),
 venus=dict(radiusEquatorKm=6051.8,cloudTopKm=70,obliquityDeg=177.36,maps=dict(color=f('venus/color.webp','srgb','visible light: almost featureless cream, contrast about 3 percent'),uv=f('venus/clouds_uv.webp','linear','single channel UV contrast around 0.5 (365 nm look). Use as faint modulation (<=0.05) for visible light, full strength for a UV instrument view'))),
 jupiter=dict(radiusEquatorKm=71492,radiusPolarKm=66854,obliquityDeg=3.13,maps=dict(color=f('jupiter/color.ktx2','srgb','8192 px natural colour, poles beyond about 70 deg synthesised (cyclone field after Juno)'),color2k=f('jupiter/color_2k.webp','srgb','far LOD / fallback')),
  greatRedSpot='centre lat -20, lon east -48, measured in this map (map longitudes are image based, December 2000)',
  rings=dict(note='Main ring 122500-129000 km tau 5e-6, halo 92000-122500 km tau 1e-6, Amalthea gossamer to 181350 km and Thebe gossamer to 221900 km tau 1e-7. Invisible in front lighting, only faint red-brown in strong forward scatter: draw analytically or omit.',bands=[band('halo',92000,122500,1e-6),band('main',122500,129000,5e-6),band('Amalthea gossamer',129000,181350,1e-7),band('Thebe gossamer',129000,221900,3e-8)])),
 saturn=dict(radiusEquatorKm=60268,radiusPolarKm=54364,obliquityDeg=26.73,maps=dict(color=f('saturn/color.webp','srgb','hexagon at 78 N')),
  rings=dict(innerKm=R['innerKm'],outerKm=R['outerKm'],u='u=(r-innerKm)/(outerKm-innerKm), linear in radius',lit=f('saturn/rings.png','srgb','RGB = particle reflectance (not premultiplied), A = 1-exp(-tau) at normal incidence (linear). For slant angle B: alpha = 1-pow(1-A, 1/sin|B|)'),
   unlit=f('saturn/rings_unlit.png','srgb','brightness of the side facing away from the Sun: dense B ring is dark, C ring and Cassini division glow'),tau=dict(file='saturn/rings_tau.f32.bin',bytes=os.path.getsize(B+'saturn/rings_tau.f32.bin'),encoding='Float32LE x4096, normal optical depth (Cassini UVIS occultations)'),
   bands=[band('D',66900,74490,R['medianTau']['D']),band('C',74660,91975,R['medianTau']['C']),band('B',91975,117570,R['medianTau']['B']),band('Cassini division',117570,122340,R['medianTau']['Cassini division']),band('A',122340,136770,R['medianTau']['A']),band('Encke gap',133426,133751,0),band('F',139930,140430,R['medianTau']['F'])])),
 uranus=dict(radiusEquatorKm=25559,radiusPolarKm=24973,obliquityDeg=97.77,maps=dict(color=f('uranus/color.webp','srgb','true colour after Irwin et al. 2024; paler hood over the pole at map south')),
  rings=dict(innerKm=41500,outerKm=51500,u='linear in radius',map=f('uranus/rings.png','srgb','charcoal-grey, A linear. Ring widths narrower than 5 km are widened to 5 km with opacity conserved'),rings=[dict(name=n,radiusKm=r,widthKm=w,tau=t) for n,r,w,t in [('6',41837,1.5,.3),('5',42234,2,.5),('4',42571,2.5,.3),('alpha',44718,7.5,.4),('beta',45661,8,.3),('eta',47176,1.6,.3),('gamma',47627,2.5,.9),('delta',48300,5,.5),('lambda',50024,2,.05),('epsilon',51149,58,1.0)]])),
 neptune=dict(radiusEquatorKm=24764,radiusPolarKm=24341,obliquityDeg=28.32,maps=dict(color=f('neptune/color.webp','srgb','true colour after Irwin et al. 2024: only slightly bluer than Uranus; dark vortex and cirrus are an invented weather state for 2080')),
  rings=dict(innerKm=40500,outerKm=63500,u='linear in radius',map=f('neptune/rings.png','srgb','A is exaggerated x60 for visibility; divide by 60 for real opacity'),alphaExaggeration=60,rings=[dict(name=n,radiusKm=r,widthKm=w,tau=t) for n,r,w,t in [('Galle',42000,2000,8e-5),('Le Verrier',53200,110,.002),('Lassell',55200,4000,1.5e-4),('Arago',57200,100,2e-4),('Adams',62932,35,.0045)]],
   adamsArcs=dict(note='longitudes relative to Courage leading arc; tau about 0.1',arcs=[dict(name='Fraternite',centerDeg=0,lengthDeg=9.6),dict(name='Egalite 2',centerDeg=10,lengthDeg=3),dict(name='Egalite 1',centerDeg=14,lengthDeg=1),dict(name='Liberte',centerDeg=25,lengthDeg=4.1),dict(name='Courage',centerDeg=34,lengthDeg=1)]))),
 sun=dict(radiusEquatorKm=695700,obliquityDeg=7.25,temperatureK=5772,maps=dict(photosphere=f('sun/photosphere.webp','linear','relative intensity /1.06 (1/1.06 = quiet Sun): spots of a real magnetogram, Carrington rotation 2149, 2014'),faculae=f('sun/faculae.webp','linear','plage mask: brighten only near the limb: I *= 1 + 0.12*f*(1-mu)'),granulation=f('sun/granulation.webp','linear','tileable, 1024 px = about 30000 km, relative intensity /1.12; contrast is real close-up level, fade out with distance')),
  limbDarkening='I(mu)=1-u*(1-mu) per channel (linear RGB): u=(0.47,0.60,0.75)'))
M['neptune']['rings']['adamsArcs']['note']='centre longitudes relative to Fraternite, rotating with the ring; tau about 0.1'
for k,v in M.items():
    if 'maps' in v: v['color']=dict(v['maps'].get('color') or v['maps'].get('day') or v['maps']['photosphere'])      # flat alias read by src/render
    if k=='jupiter': v['color_lo']=dict(v['maps']['color2k'])
json.dump(M,open(B+'manifest_sky.json','w'),indent=1); print('manifest ok')
