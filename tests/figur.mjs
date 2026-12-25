// Figuren der Mitspieler ohne Bild: echtes Netz und echte Bewegungen (public/assets/astronaut), nur ohne Texturen. Für crewsim.mjs
import path from 'node:path'; import fs from 'node:fs'; import { Matrix4, Vector3 } from 'three'; import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js'; import { MeshoptDecoder } from 'three/examples/jsm/libs/meshopt_decoder.module.js'; import { HOME } from './baseline/env.mjs';
const DIR = path.join(HOME, 'public/assets/');
/** Modell laden, Bilder vorher herausnehmen: Node kann sie nicht lesen */
function glb(url) {
  const b = fs.readFileSync(DIR + url), n = b.readUInt32LE(12), j = JSON.parse(b.subarray(20, 20 + n).toString()); delete j.images; delete j.textures; delete j.samplers; for (const m of j.materials ?? []) { const p = m.pbrMetallicRoughness ?? {}; m.pbrMetallicRoughness = { baseColorFactor: p.baseColorFactor, metallicFactor: p.metallicFactor, roughnessFactor: p.roughnessFactor }; for (const k of ['normalTexture', 'occlusionTexture', 'emissiveTexture', 'extensions']) delete m[k]; } for (const k of ['extensionsUsed', 'extensionsRequired']) if (j[k]) j[k] = j[k].filter((x) => !/texture_webp|KHR_materials/.test(x));
  let s = Buffer.from(JSON.stringify(j)); s = Buffer.concat([s, Buffer.alloc((4 - (s.length % 4)) % 4, 32)]); const h = Buffer.alloc(20), rest = b.subarray(20 + n); h.write('glTF', 0); h.writeUInt32LE(2, 4); h.writeUInt32LE(20 + s.length + rest.length, 8); h.writeUInt32LE(s.length, 12); h.write('JSON', 16); const a = Buffer.concat([h, s, rest]), L = new GLTFLoader(); L.setMeshoptDecoder(MeshoptDecoder); return new Promise((ok, no) => L.parse(a.buffer.slice(a.byteOffset, a.byteOffset + a.length), '', ok, no));
}
const cache = new Map();
/** Ersatz für g.assets, der Astronauten liefert; alles andere kommt wie sonst nie an */
export const assets = { model: (u) => { if (!u.startsWith('astronaut/')) return new Promise(() => { }); let p = cache.get(u); if (!p) cache.set(u, (p = glb(u))); return p; }, json: (u) => (u.startsWith('astronaut/') ? Promise.resolve(JSON.parse(fs.readFileSync(DIR + u, 'utf8'))) : new Promise(() => { })), texture: () => new Promise(() => { }) };
const _m = new Matrix4();
/** wahre Orte der gezeigten Haut: jeder `every`-te Punkt. f.pos ist der Fußpunkt */
export function skin(f, every = 7) {
  const out = [], v = new Vector3(), G = f.group; const at = G.position.clone(); G.position.set(0, 0, 0); G.updateMatrixWorld(true); _m.copy(G.matrixWorld);
  G.traverse((o) => { if (!o.isSkinnedMesh || !/^suit_(soft|hard)/.test(o.name)) return; o.skeleton.update(); const P = o.geometry.attributes.position; for (let i = 0; i < P.count; i += every) { v.fromBufferAttribute(P, i); o.applyBoneTransform(i, v); out.push(v.clone().applyMatrix4(o.matrixWorld).add(f.pos)); } }); G.position.copy(at); return out;
}
/** Kasten um die Haut eines Modells in Ruhe */
export function box(scene, want) { const a = new Vector3(9, 9, 9), b = new Vector3(-9, -9, -9), v = new Vector3(); scene.updateMatrixWorld(true); scene.traverse((o) => { if (!o.isSkinnedMesh || !want.test(o.name)) return; o.skeleton.update(); const P = o.geometry.attributes.position; for (let i = 0; i < P.count; i++) { v.fromBufferAttribute(P, i); o.applyBoneTransform(i, v); if (v.y < 1.95) { a.min(v); b.max(v); } } }); return [a, b]; }
