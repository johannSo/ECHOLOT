import type { Mesh, Texture } from 'three'; import type { GLTF } from 'three/examples/jsm/loaders/GLTFLoader.js';
/** Englische Schilder: Die GLBs tragen deutsche Beschriftung in ihren Texturen. Nur in der englischen Fassung lädt assets.ts dazu eine Auflage aus
 *  assets/labels_en/ (gleiche Größe und UV, erzeugt von tools/labels/overlay.py) und zeichnet sie über das Bild, bevor irgendjemand die Textur sieht oder verkleinert.
 *  Eintrag: Texturname im GLB → Datei; '=' ersetzt das Bild ganz. Das muss bei panel_base sein: Dort liegt im Alphakanal die Leuchtmaske, und eine Zeichenfläche würde Farbe mit Alpha verrechnen. */
const SUIT = { suit_hard_color: 'suit_hard_color', suit_hard_normal: 'suit_hard_normal' };
const T: Record<string, Record<string, string>> = {
  'ship/cockpit.glb': { panel_base: '=panel_base' }, 'ship/ship.glb': { hull_base: 'hull_base', hull_orm: 'hull_orm' }, 'ship/ship_lod1.glb': { hull_base_lod: 'hull_base_lod' },
  'astronaut/astronaut.glb': { ...SUIT, suit_display: '=suit_display' }, 'astronaut/astronaut_fp.glb': SUIT, 'astronaut/astronaut_lod1.glb': { suit_hard_color: 'suit_hard_color_1k', suit_hard_normal: 'suit_hard_normal_1k', suit_display: '=suit_display' },
  'astronaut/scanner.glb': { suit_scan_color: 'suit_scan_color', scanner_screen: '=scanner_screen' },
  'props/capsule.glb': { capsule_color: 'capsule_color' }, 'props/capsule_interior.glb': { capint_color: 'capint_color' }, 'props/daedalus_station.glb': { daedalus_graded: 'daedalus_graded', cabinet_graded: 'cabinet_graded' },
  'props/lot_camp.glb': { lotcamp_color: 'lotcamp_color' }, 'props/nereus.glb': { nereus_color: 'nereus_color' }, 'props/knocker.glb': { knocker_color: 'knocker_color' },
};
/** Modell laden und beschriften; Auflagen und GLB laden gleichzeitig. Fehlt eine Auflage, bleibt das deutsche Schild stehen. */
export async function labelled(path: string, base: string, load: Promise<GLTF>): Promise<GLTF> {
  const t = T[path]; if (!t) return load;
  const get = async (f: string) => { try { const r = await fetch(`${base}labels_en/${f}.webp`); if (!r.ok) throw new Error(String(r.status)); return await createImageBitmap(await r.blob(), { premultiplyAlpha: 'none', colorSpaceConversion: 'none' }); } catch (e) { console.warn('Schildauflage fehlt:', f, e); return null; } };
  const im = Promise.all(Object.entries(t).map(async ([n, f]) => [n, f[0] === '=', await get(f.replace('=', ''))] as const)), g = await load, by = new Map<string, Set<Texture>>();
  g.scene.traverse((o) => { for (const m of ([] as any[]).concat((o as Mesh).material ?? [])) for (const k in m) { const x = m[k]; if (x?.isTexture && x.name in t) { let s = by.get(x.name); if (!s) by.set(x.name, (s = new Set())); s.add(x); } } });
  for (const [n, whole, b] of await im) {
    if (!b) continue; const s = by.get(n); if (!s) { console.warn('Schildauflage ohne Textur:', path, n); b.close(); continue; }
    for (const src of new Set<{ data: any }>([...s].map((x) => x.source as any))) {
      const a: any = src.data; if (whole) src.data = b; else { const c = new OffscreenCanvas(a.width, a.height), x = c.getContext('2d', { alpha: false })!; x.drawImage(a, 0, 0); x.drawImage(b, 0, 0, a.width, a.height); src.data = c.transferToImageBitmap(); } a.close?.();
    }
    for (const x of s) x.needsUpdate = true; if (!whole) b.close();
  }
  return g;
}
