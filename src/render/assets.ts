import { DataArrayTexture, LinearFilter, LinearMipmapLinearFilter, LoadingManager, NoColorSpace, RepeatWrapping, RGBAFormat, SRGBColorSpace, Texture, TextureLoader, UnsignedByteType, WebGLRenderer, ClampToEdgeWrapping, Object3D, Mesh } from 'three';
import { GLTF, GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { KTX2Loader } from 'three/examples/jsm/loaders/KTX2Loader.js';
import { MeshoptDecoder } from 'three/examples/jsm/libs/meshopt_decoder.module.js';
import type { GridData, SiteData } from '../world/height'; import { EN, L } from '../core/i18n'; import { labelled } from './labelsEn';
/** Zentraler Asset-Lader mit Cache und Fortschritt. Pfade relativ zu public/assets/. */
/** Pfad aus dem Manifest (relativ zu bodies/, assets/ oder nur Dateiname) → relativ zu assets/ */
export const bodyPath = (id: string, n: string) => { n = n.replace(/^\/?(assets\/)?(bodies\/)?/, ''); return 'bodies/' + (n.includes('/') ? n : `${id}/${n}`); };
export class Assets {
  readonly base = `${import.meta.env.BASE_URL}assets/`; private ktx: KTX2Loader; readonly gltf: GLTFLoader; private tl: TextureLoader; private cache = new Map<string, Promise<any>>(); readonly manager = new LoadingManager(); aniso = 8;
  constructor(r: WebGLRenderer) { this.aniso = Math.min(8, r.capabilities.getMaxAnisotropy()); this.ktx = new KTX2Loader(this.manager).setTranscoderPath(`${import.meta.env.BASE_URL}basis/`).setWorkerLimit(2).detectSupport(r); this.gltf = new GLTFLoader(this.manager).setMeshoptDecoder(MeshoptDecoder).setKTX2Loader(this.ktx); this.tl = new TextureLoader(this.manager); }
  private once<T>(k: string, f: () => Promise<T>): Promise<T> { let p = this.cache.get(k); if (!p) { p = f().catch((e) => { this.cache.delete(k); throw e; }); this.cache.set(k, p); } return p; }
  forget(k: string) { this.cache.delete(k); }
  json<T = any>(path: string): Promise<T> { return this.once(path, async () => { const r = await fetch(this.base + path); if (!r.ok) throw new Error(`${path}: ${r.status}`); return r.json(); }); }
  /** Farbtextur (KTX2 oder WebP), Standard: sRGB, horizontal wiederholend */
  texture(path: string, o: { srgb?: boolean; repeat?: boolean; aniso?: number } = {}): Promise<Texture> { return this.once(path, async () => { const t: Texture = path.endsWith('.ktx2') ? await this.ktx.loadAsync(this.base + path) : await this.tl.loadAsync(this.base + path); t.colorSpace = o.srgb === false ? NoColorSpace : SRGBColorSpace; t.wrapS = RepeatWrapping; t.wrapT = o.repeat ? RepeatWrapping : ClampToEdgeWrapping; t.anisotropy = o.aniso ?? this.aniso; if (!path.endsWith('.ktx2')) { t.minFilter = LinearMipmapLinearFilter; t.magFilter = LinearFilter; } t.needsUpdate = true; return t; }); }
  /** GLB; jede Verwendung bekommt das geteilte Original – zum Vervielfältigen selbst clone() / SkeletonUtils.clone() */
  model(path: string): Promise<GLTF> { return this.once(path, () => { const g = this.gltf.loadAsync(this.base + path); return EN ? labelled(path, this.base, g) : g; }); }
  async gunzip(path: string): Promise<ArrayBuffer> { const r = await fetch(this.base + path); if (!r.ok) throw new Error(`${path}: ${r.status}`); const b = new Uint8Array(await r.arrayBuffer()); if (b[0] !== 0x1f || b[1] !== 0x8b) return b.buffer; return new Response(new Blob([b]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer(); }
  async bodyHeights(id: string): Promise<{ global: GridData; sites: SiteData[]; seaLevel?: number }> {
    const m = (await this.json('bodies/manifest.json'))[id] ?? (await this.json('bodies/manifest.json')).bodies?.[id]; if (!m) throw new Error('keine Höhendaten: ' + id); const f = (n: string) => bodyPath(id, n);
    const [g, ...s] = await Promise.all([this.gunzip(f(m.height.file)), ...(m.sites ?? []).map((t: any) => this.gunzip(f(t.file ?? `site_${t.name}.bin`)))]);
    return { global: { w: m.height.w, h: m.height.h, scale: m.height.scale, offset: m.height.offset, data: new Int16Array(g) }, sites: (m.sites ?? []).map((t: any, i: number) => ({ name: t.name, lat: t.lat, lon: t.lon, sizeMeters: t.sizeMeters, res: t.res ?? t.w, scale: t.scale, offset: t.offset, data: new Int16Array(s[i]) })), seaLevel: m.seaLevel ?? (m.sites ?? []).find((t: any) => t.seaLevel !== undefined)?.seaLevel };
  }
  /** Mehrere Bilder zu einem Texturarray (gleiche Größe wird erzwungen) */
  async array(paths: string[], size: number, srgb: boolean, alphaFrom?: (string | null)[], alphaCh = 0): Promise<DataArrayTexture> {
    const cv = new OffscreenCanvas(size, size), c = cv.getContext('2d', { willReadFrequently: true })!, out = new Uint8Array(size * size * 4 * paths.length);
    const read = async (p: string) => { const b = await createImageBitmap(await (await fetch(this.base + p)).blob(), { premultiplyAlpha: 'none', colorSpaceConversion: 'none' }); c.clearRect(0, 0, size, size); c.drawImage(b, 0, 0, size, size); b.close(); return c.getImageData(0, 0, size, size).data; };
    for (let i = 0; i < paths.length; i++) { const d = await read(paths[i]), o = i * size * size * 4; out.set(d, o); const a = alphaFrom?.[i]; if (a) { const e = await read(a); for (let k = 0; k < size * size; k++) out[o + k * 4 + 3] = e[k * 4 + alphaCh]; } }
    const t = new DataArrayTexture(out, size, size, paths.length); t.format = RGBAFormat; t.type = UnsignedByteType; t.colorSpace = srgb ? SRGBColorSpace : NoColorSpace; t.wrapS = t.wrapT = RepeatWrapping; t.minFilter = LinearMipmapLinearFilter; t.magFilter = LinearFilter; t.generateMipmaps = true; t.anisotropy = this.aniso; t.needsUpdate = true; return t;
  }
  /** Grafikspeicher eines geteilten Modells freigeben (Geometrien und Texturen, nicht die Materialien). Die Daten bleiben im Hauptspeicher, three lädt sie beim nächsten Zeichnen neu hoch. */
  static release(o: Object3D) { o.traverse((m) => { const q = m as Mesh; q.geometry?.dispose(); for (const x of ([] as any[]).concat((q.material as any) ?? [])) for (const k in x) if (x[k]?.isTexture) x[k].dispose(); }); }
}
/** Hinweis nach wiederholten Ladefehlern */ export const OFFLINE = L('Spieldaten nicht erreichbar. Läuft das Startfenster noch?', 'Game data unavailable. Is the launcher window still running?');
