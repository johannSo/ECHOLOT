"""Englische Schilder der Requisiten, ohne alles neu zu backen: Die Bauskripte laufen bis zum Backen, gebacken wird nur die Farbe der Schildflächen,
einmal deutsch (Gegenprobe) und einmal englisch, auf dieselben UVs. Ergebnis: <PROPS_WORK>/out/<atlas>_lab_de.png und _lab_en.png.
usage: PROPS_WORK=<ordner mit dl/> labels_en.py knocker|lotcamp|nereus|capsule|station     danach tools/labels/overlay.py"""
import sys, os; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); WHAT = sys.argv[1]; sys.argv = [sys.argv[0]]
import hard; from hard import *
T = {
 'KORMORAN · TAUCHKAPSEL 1 · 45 MPa': 'KORMORAN · DIVING CAPSULE 1 · 45 MPa', 'HEIZRING  95 °C': 'HEAT RING  95 °C', 'RETTUNG': 'RESCUE', 'KEIN TRITT': 'NO STEP', 'ACRYL': 'ACRYLIC',
 'TIEFE  m': 'DEPTH  m', 'DRUCK  MPa': 'PRESS  MPa', 'HORCHER': 'LISTENER', 'HEIZRING': 'HEAT RING', 'LICHT': 'LIGHTS', 'SCHUB': 'THRUST', 'TRIMM': 'TRIM', 'NOTAUFSTIEG': 'EMERG ASCENT', 'LUKE': 'HATCH', 'L1   L2   L3   PUMPE   SONDE   FUNK': 'L1   L2   L3   PUMP    PROBE   RADIO',
 'LUKE NICHT ÖFFNEN': 'KEEP HATCH SHUT', 'VOR DEM ABSTIEG': 'BEFORE DESCENT', 'Luke  verriegelt': 'Hatch  locked', 'O2    20,9 %': 'O2    20.9%', 'CO2-Kalk  frisch': 'CO2 lime  fresh', 'Heizring  95 °C': 'Heat ring  95 °C', 'Leine  frei': 'Tether  clear',
 'KLOPFER': 'KNOCKER', 'Seismische Quelle  12 kg  0,8 m': 'Seismic source  12 kg  0.8 m', 'SCHLAGWERK': 'HAMMER', 'Hände weg': 'Hands clear', 'bei Betrieb': 'when running', 'EIN': 'ON', 'AUS': 'OFF',
 'Tauchkapsel  Seillast 2,4 t  Europa': 'Diving capsule  Cable load 2.4 t  Europa', 'OFFENER SCHACHT': 'OPEN SHAFT', 'Leine einhängen': 'Clip on tether', 'PROBEN': 'SAMPLES', 'nicht kippen': 'do not tilt', 'WÄRMEQUELLE': 'HEAT SOURCE', 'Abstand halten': 'Keep clear', 'SCHLEUSE': 'AIRLOCK',
 'KRYOBOT / HYDROBOT  Nr. 01': 'CRYOBOT / HYDROBOT  No. 01', 'START 2049   EUROPA': 'LAUNCH 2049   EUROPA', 'J. ARNDT  ·  PROJEKTLEITUNG': 'J. ARNDT  ·  PROJECT LEAD', 'HEISS': 'HOT', 'ACHTUNG  SCHMELZKOPF 90 °C': 'CAUTION  MELT HEAD 90 °C',
 'FERNSEITEN-OBSERVATORIUM  ·  NIEDERFREQUENZ-ARRAY': 'FAR SIDE OBSERVATORY  ·  LOW FREQUENCY ARRAY', '5,9° S   179,4° O      BETRIEB 2068–': '5.9° S   179.4° E      IN SERVICE 2068–', 'EMPFÄNGER E-1': 'RECEIVER E-1', 'SPEICHERKERN': 'MEMORY CORE', 'ZIEHEN BEI GRÜN': 'PULL WHEN GREEN', 'VORSICHT': 'CAUTION',
 'NICHT BERÜHREN  490 °C': 'DO NOT TOUCH  490 °C', 'LNF-ARRAY  STATION 1': 'LF ARRAY  STATION 1', 'Typ      EK-4/28': 'Type     EK-4/28', 'Serie    0007': 'Serial   0007', 'Masse    1640 kg': 'Mass     1640 kg', 'Bordnetz 28 V=': 'Bus      28 V DC', 'Wartung  2077-03': 'Service  2077-03', 'KERNWECHSEL': 'CORE EXCHANGE',
 '1 Klappe 110° öffnen': '1 Open hatch to 110°', '2 Anzeige GRÜN abwarten': '2 Wait for GREEN light', '3 Griff drehen, Kern ziehen': '3 Turn handle, pull core', '4 Klappe schließen': '4 Close hatch', 'KERN 03': 'CORE 03', '4,1 PB   -180…+90 °C': '4.1 PB   -180…+90 °C', 'EIGENTUM LNF-ARRAY': 'PROPERTY OF LF ARRAY', 'KORRELATOR': 'CORRELATOR',
 'TAKT  PLL  TEMP': 'CLK   PLL  TEMP', 'GLEICHSTR.': 'DC SUPPLY' }
SHEET = {}; _sheet, _bake = hard.label_sheet, bake
def english(rows):
    n = {}
    for k, r in rows.items():
        q = []
        for t, s, x, y, f, c in r.get('text', []):
            e = T.get(t, t); w = lambda z, u: ImageFont.truetype(FB if f == 'b' else FM, z).getlength(u); z = s; lim = max(w(s, t), r['rect'][2] - 2 * x)   # Platz: das Schild abzüglich beider Ränder
            while e != t and w(z, e) > lim: z -= 1
            q.append((e, z, x, y + round((s - z) * .6), f, c))
        n[k] = {**r, 'text': q}
    return n
def label_sheet(path, rows, *a, **k):
    for r in rows.values(): [print('unverändert:', t[0]) for t in r.get('text', []) if t[0] not in T]
    SHEET[path] = [r['rect'] for r in rows.values() if any(t[0] in T for t in r.get('text', []))]; _sheet(path + '.en.png', english(rows), *a, **k); return _sheet(path, rows, *a, **k)
def lab_bake(objs, prefix, size=2048, passes=('color', 'orm', 'normal'), samples=(4,), margin=8, **k):
    lb = [m for m in bpy.data.materials if m.use_nodes and any(n.type == 'TEX_IMAGE' and n.image and bpy.path.abspath(n.image.filepath) in SHEET for n in m.node_tree.nodes)]; dup = []; keep = [o.name for o in objs]
    for o in objs:
        ids = [i for i, s in enumerate(o.material_slots) if s.material in lb]
        if not ids or not any(p.material_index in ids for p in o.data.polygons): continue
        d = o.copy(); d.data = o.data.copy(); bpy.context.scene.collection.objects.link(d); dup.append(d)
        for ob, inv in ((d, False), (o, True)): bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.delete(bm, geom=[f for f in bm.faces if (f.material_index in ids) == inv], context='FACES'); bm.to_mesh(ob.data); bm.free()
    if dup:
        back = []
        for lang in ('de', 'en'):
            if lang == 'en':
                for m in lb:
                    for n in m.node_tree.nodes:
                        if n.type == 'TEX_IMAGE' and n.image and bpy.path.abspath(n.image.filepath) in SHEET:
                            p = bpy.path.abspath(n.image.filepath); a, b = Image.open(p), Image.open(p + '.en.png')
                            for x, y, w, h in SHEET[p]: a.paste(b.crop((x, y, x + w, y + h)), (x, y))
                            q = p[:-4] + '_en.png'; a.save(q); back.append((n, n.image)); n.image = bpy.data.images.load(q)
            im = _bake(dup, f'{prefix}_lab_{lang}', size, passes=('color',), samples=samples[:1], margin=margin); save(im['color'], f'{TMP}/{prefix}_lab_{lang}.png')
        for n, i in back: n.image = i
    return {p: new_image('leer', 8) for p in passes}
G = dict(label_sheet=label_sheet, bake=lab_bake, export=lambda *a, **k: None, compress=lambda *a, **k: None, DL=DL)
for k, v in G.items(): setattr(hard, k, v)
argv = dict(station=[], capsule=['ext', 'int'], nereus=['probe'], knocker=[], lotcamp=[])[WHAT]; f = f'{HERE}/build_{WHAT}.py'; sys.argv = [f] + argv; src = open(f).read()
if WHAT == 'station': src = src[:src.index('def calm(n):')]      # calm() folgt in labels_grade.py
try: exec(compile(src, f, 'exec'), {'__file__': f, '__name__': '__main__'})
except Exception as e: print('Abbruch nach dem Backen:', type(e).__name__, e) if any(x.endswith('_lab_en.png') for x in os.listdir(TMP)) else (_ for _ in ()).throw(e)
