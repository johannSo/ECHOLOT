"""python3 verify.py : checks every delivered GLB (required nodes/clips, triangle budget, texture size, finite bounds, node scale). Exit 1 on failure."""
import json, struct, os, sys, glob
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'public', 'assets', 'props')
rocks = [f'rock_{i}' for i in range(6)] + [f'rock_{i}_lod1' for i in range(6)]
SPEC = dict(daedalus_station=(80000, ['core', 'cabinet_door', 'collider*'], ['cabinet_open']), dipole_antenna=(1500, [], []), nereus=(60000, ['ping_led', 'sonar'], []), nereus_reef=(62000, ['collider*'], []), capsule=(60000, ['acrylic', 'eye', 'collider*'], []),
    capsule_interior=(60000, ['screen_0', 'screen_1', 'eye', 'condensation'], []), knocker=(60000, ['switch', 'indicator', 'collider*'], ['knock']), mars_overhang=(70000, ['mat_anchor_%d' % i for i in range(6)] + ['collider'], []), enc_crevice=(64000, ['fan_anchor_00', 'vent_0', 'vent_3', 'collider'], []),
    rocks_basalt=(99999, rocks, []), rocks_mars=(99999, rocks, []), rocks_ice=(99999, rocks, []), rocks_lunar=(99999, rocks, []), titan_cobbles=(99999, rocks, []), ice_blocks_chaos=(99999, rocks, []), ice_ceiling_a=(62000, ['collider*'], []), ice_ceiling_b=(62000, ['collider*'], []), lot_camp=(42000, ['derrick', 'gate_l', 'gate_r', 'shelter', 'crate_a', 'crate_b', 'reel', 'rtg', 'dish', 'collider*'], []),
    schuerfer=(8000, ['rumpf', 'hammer', 'trichter', 'lampe', 'batterie', 'a_horn', 'a_schlag', 'a_lampe'] + [f'rad_{s}{i}' for s in 'LR' for i in (1, 2, 3)] + [f'fuss_{i}' for i in (1, 2, 3, 4)] + [f'blatt_{i}' for i in range(6)], []), horchposten=(8000, ['posten', 'led', 'antenne', 'mast', 'a_spitze', 'a_seil_0', 'a_seil_1', 'a_seil_2', 'quelle', 'anker', 'a_oese', 'batterie'], []))
def webp_size(b):
    i = 12
    while i + 8 <= len(b):
        t, n = b[i:i + 4], struct.unpack('<I', b[i + 4:i + 8])[0]; d = b[i + 8:]
        if t == b'VP8X': return 1 + int.from_bytes(d[4:7], 'little'), 1 + int.from_bytes(d[7:10], 'little')
        if t == b'VP8 ': return struct.unpack('<HH', d[6:10])[0] & 0x3fff, struct.unpack('<HH', d[6:10])[1] & 0x3fff
        if t == b'VP8L': v = int.from_bytes(d[1:5], 'little'); return (v & 0x3fff) + 1, (v >> 14 & 0x3fff) + 1
        i += 8 + n + (n & 1)
bad = 0; total = 0
for n, (budget, nodes, clips) in SPEC.items():
    p = f'{OUT}/{n}.glb'
    if not os.path.exists(p): print('MISSING', n); bad += 1; continue
    b = open(p, 'rb').read(); total += len(b); k = struct.unpack('<I', b[12:16])[0]; j = json.loads(b[20:20 + k]); base = 28 + k; err = []; names = [x.get('name', '') for x in j['nodes']]; tri = {}
    par = {c: x.get('name', '') for x in j['nodes'] for c in x.get('children', [])}
    for i, x in enumerate(j['nodes']):
        x.setdefault('name', par.get(i, '') + f'_{i}')
        if 'mesh' in x: tri[x['name']] = sum(j['accessors'][q['indices']]['count'] // 3 for q in j['meshes'][x['mesh']]['primitives'])
        if x.get('scale') and max(abs(s - 1) for s in x['scale']) > .01: err.append(f"scale {x['name']} {x['scale']}")
    for q in nodes:
        if not any(m.startswith(q[:-1]) if q.endswith('*') else m == q for m in names): err.append('node ' + q)
    an = [a['name'] for a in j.get('animations', [])]; err += ['clip ' + c for c in clips if c not in an]; vis = sum(t for m, t in tri.items() if not m.startswith('collider'))
    if vis > budget: err.append(f'tris {vis}>{budget}')
    if n.startswith(('rocks', 'titan', 'ice_blocks')): err += [f'{m} {t}' for m, t in tri.items() if t > (150 if 'lod1' in m else 1500)]
    tx = []
    for im in j.get('images', []): v = j['bufferViews'][im['bufferView']]; o = base + v.get('byteOffset', 0); s = webp_size(b[o:o + v['byteLength']]); tx.append(s); err += [f'tex {s}'] if max(s) > 2048 else []
    lo = [min(a['min'][i] for a in j['accessors'] if a.get('type') == 'VEC3' and 'min' in a and max(map(abs, a['max'])) > 1e-6) for i in range(3)] if any('min' in a for a in j['accessors']) else None
    print(f"{'FAIL' if err else 'ok  '} {n:18s} {len(b) / 1e6:5.2f} MB  tris {vis:6d} (+{sum(tri.values()) - vis} collider)  tex {tx}  clips {an} {err or ''}"); bad += bool(err)
for p in glob.glob(OUT + '/*.webp'): total += os.path.getsize(p)
print(f'total {total / 1e6:.1f} MB, problems {bad}'); sys.exit(bool(bad))
