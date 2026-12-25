"""Tiny GLB writer (numpy) with skins, morphs, animations."""
import json, struct, numpy as np
class Glb:
    def __init__(s, gen='echolot astronaut pipeline'):
        s.j = dict(asset=dict(version='2.0', generator=gen), scene=0, scenes=[dict(name='Mika', nodes=[])], nodes=[], meshes=[], accessors=[], bufferViews=[], materials=[], textures=[], images=[], samplers=[dict(magFilter=9729, minFilter=9987, wrapS=33071, wrapT=33071)], buffers=[], animations=[], skins=[]); s.b = bytearray()
    def view(s, raw, target=None):
        while len(s.b) % 4: s.b.append(0)
        v = dict(buffer=0, byteOffset=len(s.b), byteLength=len(raw)); s.b += raw
        if target: v['target'] = target
        s.j['bufferViews'].append(v); return len(s.j['bufferViews']) - 1
    def acc(s, a, typ, target=None, mm=False):
        a = np.ascontiguousarray(a); ct = {np.dtype('f4'): 5126, np.dtype('u4'): 5125, np.dtype('u2'): 5123, np.dtype('u1'): 5121}[a.dtype]; d = dict(bufferView=s.view(a.tobytes(), target), componentType=ct, count=len(a), type=typ)
        if mm: d['min'], d['max'] = np.atleast_1d(a.min(0)).tolist(), np.atleast_1d(a.max(0)).tolist()
        s.j['accessors'].append(d); return len(s.j['accessors']) - 1
    def image(s, path, name):
        mime = 'image/webp' if path.endswith('webp') else 'image/png' if path.endswith('png') else 'image/jpeg'
        s.j['images'].append(dict(name=name, mimeType=mime, bufferView=s.view(open(path, 'rb').read()))); s.j['textures'].append(dict(sampler=0, source=len(s.j['images']) - 1)); return len(s.j['textures']) - 1
    def node(s, name, parent=None, **k):
        s.j['nodes'].append(dict(name=name, **k)); i = len(s.j['nodes']) - 1
        if parent is None: s.j['scenes'][0]['nodes'].append(i)
        else: s.j['nodes'][parent].setdefault('children', []).append(i)
        return i
    def mat(s, name, **k): s.j['materials'].append(dict(name=name, **k)); return len(s.j['materials']) - 1
    def mesh(s, name, P, N, UV, I, mat, joints=None, weights=None, morphs=None):
        at = dict(POSITION=s.acc(P.astype('f4'), 'VEC3', 34962, True), NORMAL=s.acc(N.astype('f4'), 'VEC3', 34962))
        if UV is not None: at['TEXCOORD_0'] = s.acc(UV.astype('f4'), 'VEC2', 34962)
        if joints is not None: at['JOINTS_0'] = s.acc(joints.astype('u1'), 'VEC4', 34962); at['WEIGHTS_0'] = s.acc(weights.astype('f4'), 'VEC4', 34962)
        pr = dict(attributes=at, indices=s.acc(I.astype('u4').ravel(), 'SCALAR', 34963), material=mat); m = dict(name=name, primitives=[pr])
        if morphs: pr['targets'] = [dict(POSITION=s.acc(d.astype('f4'), 'VEC3', None, True)) for d in morphs.values()]; m['extras'] = dict(targetNames=list(morphs)); m['weights'] = [0.] * len(morphs)
        s.j['meshes'].append(m); return len(s.j['meshes']) - 1
    def anim(s, name, times, chans):
        """chans: [(node, 'rotation'|'translation'|'weights', array)]"""
        t = s.acc(np.asarray(times, 'f4'), 'SCALAR', None, True); a = dict(name=name, samplers=[], channels=[])
        for n, path, v in chans:
            v = np.asarray(v, 'f4'); o = s.acc(v.reshape(-1) if path == 'weights' else v, {'rotation': 'VEC4', 'translation': 'VEC3', 'weights': 'SCALAR'}[path]); a['samplers'].append(dict(input=t, output=o, interpolation='LINEAR')); a['channels'].append(dict(sampler=len(a['samplers']) - 1, target=dict(node=n, path=path)))
        s.j['animations'].append(a)
    def save(s, path):
        while len(s.b) % 4: s.b.append(0)
        s.j['buffers'] = [dict(byteLength=len(s.b))]
        if any(i['mimeType'] == 'image/webp' for i in s.j['images']):
            s.j['extensionsUsed'] = sorted(set(s.j.get('extensionsUsed', []) + ['EXT_texture_webp'])); s.j['extensionsRequired'] = ['EXT_texture_webp']
            for t in s.j['textures']:
                if s.j['images'][t['source']]['mimeType'] == 'image/webp': t['extensions'] = {'EXT_texture_webp': dict(source=t.pop('source'))}
        j = {k: v for k, v in s.j.items() if v not in ([], None)}; h = json.dumps(j, separators=(',', ':')).encode(); h += b' ' * (-len(h) % 4)
        with open(path, 'wb') as f: f.write(struct.pack('<4sII', b'glTF', 2, 12 + 8 + len(h) + 8 + len(s.b)) + struct.pack('<I4s', len(h), b'JSON') + h + struct.pack('<I4s', len(s.b), b'BIN\0') + bytes(s.b))
