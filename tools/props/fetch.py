"""python3 fetch.py : downloads every external source of the prop pipeline into $PROPS_WORK/dl (public domain / CC0 only, see credits/props.md).
Then: npm deps of the repo + Blender's bpy, scikit-image, scipy -> `python build_<x>.py`, finally `python3 verify.py`."""
import json, os, urllib.request, zipfile, io, time
DL = os.path.join(os.environ.get('PROPS_WORK', os.path.join(os.path.dirname(os.path.abspath(__file__)), '.work')), 'dl')
def get(u):
    time.sleep(.3); return urllib.request.urlopen(urllib.request.Request(u, headers={'User-Agent': 'props-pipeline/1.0'}), timeout=300).read()
def put(p, u):
    if os.path.exists(p) and os.path.getsize(p): return
    os.makedirs(os.path.dirname(p), exist_ok=True); b = get(u); open(p, 'wb').write(b)
def unzip(b, d, flat):
    os.makedirs(d, exist_ok=True); z = zipfile.ZipFile(io.BytesIO(b))
    for i in z.infolist():
        if not i.is_dir(): open(os.path.join(d, os.path.basename(i.filename)), 'wb').write(z.read(i))   # basename only: archive paths are untrusted
A3D = 'https://ares-a3d.s3.us-gov-east-1.amazonaws.com/samples/'
for k in '12019-0 14316-0 14321-1404 15016-0 15556-0 60639-0 67016-2 70017-8 70175-0'.split():
    d = f'{DL}/apollo/{k}'
    if os.path.isdir(d): continue
    m = json.loads(get(f'{A3D}{k}/{k}_A3D_EXPLORER_metadata.json')); unzip(get(f"{A3D}{k}/{m['mesh_foldername']}/{m['mesh_filename'].split('.')[0]}.zip"), d, True); print(k)
for n in 'moon_rock_01 moon_rock_02 moon_rock_03 moon_rock_05 moon_rock_06 moon_rock_07 boulder_01 namaqualand_boulder_03 namaqualand_boulder_04 namaqualand_boulder_05 namaqualand_boulder_06 rock_07'.split():
    f = json.loads(get('https://api.polyhaven.com/files/' + n))['gltf']; g = f['1k' if '1k' in f else sorted(f)[0]]['gltf']; put(f'{DL}/ph/{n}/{n}.gltf', g['url']); print(n)
    for k, v in g['include'].items():
        assert '..' not in k; put(f'{DL}/ph/{n}/{k}', v['url'])
for n in 'cliff_side sandstone_cracks red_sand snow_02'.split():
    f = {k.lower(): v for k, v in json.loads(get('https://api.polyhaven.com/files/' + n)).items()}; col = next(f[k] for k in ('diffuse', 'col_01', 'col_1', 'col1') if k in f); print(n)
    for t, m in (('diffuse', col), ('nor_gl', f['nor_gl'])): put(f'{DL}/pt/{n}/{t}.jpg', m['2k']['jpg']['url'])
for n in ('Ice003', 'Scratches003'):
    if not os.path.isdir(f'{DL}/tex/{n}'): unzip(get(f'https://ambientcg.com/get?file={n}_1K-JPG.zip'), f'{DL}/tex/{n}', True); print(n)
