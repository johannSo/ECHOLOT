"""Tiny GLB writer: write_glb(path, [(name, {ATTR: ndarray}, faces)])"""
import json, struct, numpy as np
def write_glb(path, meshes):
    buf = bytearray(); acc = []; views = []; ms = []
    def add(a, target, typ, ct, mm=False):
        b = a.tobytes(); views.append(dict(buffer=0, byteOffset=len(buf), byteLength=len(b), target=target)); buf.extend(b + b'\0' * (-len(b) % 4))
        e = dict(bufferView=len(views) - 1, componentType=ct, count=len(a), type=typ)
        if mm: e.update(min=a.min(0).tolist(), max=a.max(0).tolist())
        acc.append(e); return len(acc) - 1
    T = {1: 'SCALAR', 2: 'VEC2', 3: 'VEC3', 4: 'VEC4'}
    for name, at, f in meshes:
        d = {k: add(np.asarray(v, 'f4'), 34962, T[np.asarray(v).shape[1]], 5126, k == 'POSITION') for k, v in at.items()}
        ms.append(dict(name=name, primitives=[dict(attributes=d, indices=add(np.asarray(f, 'u4').reshape(-1), 34963, 'SCALAR', 5125))]))
    j = json.dumps(dict(asset=dict(version='2.0', generator='echolot tools/creatures'), scene=0, scenes=[dict(nodes=list(range(len(ms))))], nodes=[dict(mesh=i, name=m['name']) for i, m in enumerate(ms)], meshes=ms, accessors=acc, bufferViews=views, buffers=[dict(byteLength=len(buf))])).encode()
    j += b' ' * (-len(j) % 4)
    open(path, 'wb').write(struct.pack('<III', 0x46546C67, 2, 28 + len(j) + len(buf)) + struct.pack('<II', len(j), 0x4E4F534A) + j + struct.pack('<II', len(buf), 0x004E4942) + bytes(buf))
