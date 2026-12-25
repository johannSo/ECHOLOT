"""Glättet Kompressionsblöcke in den Normalkarten der Goldfolien (Spiegelungen machten sie sichtbar) und speichert sie feiner.
python3 -I tools/props/deblock_normals.py datei.glb [sigma]   (ändert die Datei an Ort und Stelle; Farbbild und Normalkarte gleicher Aufteilung)"""
import sys, json, struct, io
import numpy as np
from PIL import Image
def gaussian_filter(a, s):
    r = int(3 * s + 1); k = np.exp(-.5 * (np.arange(-r, r + 1) / s) ** 2); k = (k / k.sum()).astype(np.float32)
    for ax in (0, 1):
        p = np.pad(a, [(r, r) if i == ax else (0, 0) for i in (0, 1)], 'edge'); o = np.zeros_like(a)
        for i, w in enumerate(k): o += w * (p[i:i + a.shape[0]] if ax == 0 else p[:, i:i + a.shape[1]])
        a = o
    return a
f = sys.argv[1]; sig = float(sys.argv[2]) if len(sys.argv) > 2 else 2.2
b = open(f, 'rb').read(); n = struct.unpack('<I', b[12:16])[0]; j = json.loads(b[20:20 + n]); off = 20 + n + 8; bv = [v.get('extensions', {}).get('EXT_meshopt_compression', v) for v in j['bufferViews']]; assert all(v.get('buffer', 0) == 0 for v in bv)  # meshopt: Daten stehen in der Erweiterung
blob = [b[off + v.get('byteOffset', 0):off + v.get('byteOffset', 0) + v['byteLength']] for v in bv]
def src(ti): t = j['textures'][ti]; return t.get('extensions', {}).get('EXT_texture_webp', {}).get('source', t.get('source'))
done = 0
for m in j['materials']:
    nt = m.get('normalTexture'); bt = m.get('pbrMetallicRoughness', {}).get('baseColorTexture')
    if not nt or not bt: continue
    ni, ci = j['images'][src(nt['index'])], j['images'][src(bt['index'])]; N = Image.open(io.BytesIO(blob[ni['bufferView']])).convert('RGB'); C = np.asarray(Image.open(io.BytesIO(blob[ci['bufferView']])).convert('RGB').resize(N.size), np.float32) / 255
    gold = ((C[..., 0] - C[..., 2]) > 0.2).astype(np.float32); area = gaussian_filter(gold, 12) > 0.45; w = gaussian_filter(area.astype(np.float32), 2)[..., None]
    a = np.asarray(N, np.float32) / 255 * 2 - 1; lum = area.astype(np.float32) + 1e-4; s = np.stack([gaussian_filter(a[..., k] * lum, sig) / gaussian_filter(lum, sig) for k in (0, 1)], -1)
    gain = np.sqrt((a[..., :2][area] ** 2).mean() / max(1e-9, (s[area] ** 2).mean())) if area.any() else 1; xy = a[..., :2] * (1 - w) + np.clip(s * min(gain, 1.6), -.9, .9) * w
    z = np.sqrt(np.clip(1 - (xy ** 2).sum(-1), .02, 1)); o = Image.fromarray(np.uint8(np.clip((np.concatenate([xy, z[..., None]], -1) * .5 + .5) * 255 + .5, 0, 255)))
    if not area.any(): continue
    r = io.BytesIO(); o.save(r, 'WEBP', quality=96, method=6, use_sharp_yuv=True); print(ni.get('name'), N.size, 'Folie %.1f%%' % (100 * area.mean()), 'Verstärkung %.2f' % gain, len(blob[ni['bufferView']]), '->', len(r.getvalue())); blob[ni['bufferView']] = r.getvalue(); done += 1
if done:
    out = b''
    for v, d in zip(bv, blob):
        while len(out) % 4: out += b'\0'
        v['byteOffset'] = len(out); v['byteLength'] = len(d); out += d
    while len(out) % 4: out += b'\0'
    j['buffers'][0]['byteLength'] = len(out); js = json.dumps(j, separators=(',', ':'), ensure_ascii=False).encode(); js += b' ' * (-len(js) % 4)
    open(f, 'wb').write(struct.pack('<III', 0x46546C67, 2, 28 + len(js) + len(out)) + struct.pack('<II', len(js), 0x4E4F534A) + js + struct.pack('<II', len(out), 0x004E4942) + out)
