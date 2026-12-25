// raw GLB -> game GLB: optional per-mesh simplification, texture resize, meshopt compression.
// usage: node pack.mjs in.glb out.glb [--tex 1024] [--ratio suit_soft=.3,face=.2] [--strip visor_gold,...]
import { NodeIO, PropertyType } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { dedup, prune, weld, simplifyPrimitive, resample, meshopt, textureCompress } from '@gltf-transform/functions';
import { MeshoptDecoder, MeshoptEncoder, MeshoptSimplifier } from 'meshoptimizer';
import sharp from 'sharp';
import fs from 'fs';
const [src, dst, ...a] = process.argv.slice(2), opt = {}; for (let i = 0; i < a.length; i += 2) opt[a[i].slice(2)] = a[i + 1];
await MeshoptDecoder.ready; await MeshoptEncoder.ready; await MeshoptSimplifier.ready;
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder, 'meshopt.encoder': MeshoptEncoder });
const doc = await io.read(src); doc.setLogger({ debug() {}, info() {}, warn: console.warn, error: console.error });
if (opt.ratio) {
  await doc.transform(weld());
  for (const kv of opt.ratio.split(',')) { const [n, r] = kv.split('='); for (const m of doc.getRoot().listMeshes()) if (m.getName() === n) for (const p of m.listPrimitives()) simplifyPrimitive(p, { simplifier: MeshoptSimplifier, ratio: +r, error: +(opt.error || .05), lockBorder: false }); }
}
if (opt.tex) await doc.transform(textureCompress({ encoder: sharp, targetFormat: 'webp', resize: [+opt.tex, +opt.tex], quality: 82 }));
// keep empties (lamps, sockets) - prune only unused data
await doc.transform(resample({ tolerance: 1e-5 }), dedup({ propertyTypes: [PropertyType.ACCESSOR, PropertyType.TEXTURE] }), prune({ keepLeaves: true, keepAttributes: false }), meshopt({ encoder: MeshoptEncoder, level: 'medium', quantizePosition: 16, quantizeNormal: 10, quantizeTexcoord: 14, quantizeWeight: 8 }));
await io.write(dst, doc);
let t = 0; const L = {}; for (const m of doc.getRoot().listMeshes()) for (const p of m.listPrimitives()) { const k = p.getIndices().getCount() / 3; t += k; L[m.getName()] = k; }
console.log(dst.split('/').pop(), (fs.statSync(dst).size / 1e6).toFixed(2) + ' MB', t, 'tris', JSON.stringify(L));
