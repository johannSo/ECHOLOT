// raw.glb -> meshopt + webp glb.  node pack.mjs in out '{"max":2048,"q":88}'
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS, EXTMeshoptCompression } from '@gltf-transform/extensions';
import { dedup, prune, weld, reorder, quantize, simplifyPrimitive, listTextureSlots } from '@gltf-transform/functions';
import { MeshoptEncoder, MeshoptDecoder, MeshoptSimplifier } from 'meshoptimizer';
import sharp from 'sharp';
const [,, src, dst, o] = process.argv; const opt = JSON.parse(o || '{}');
await MeshoptEncoder.ready; await MeshoptDecoder.ready;
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.encoder': MeshoptEncoder, 'meshopt.decoder': MeshoptDecoder });
const doc = await io.read(src);
await doc.transform(dedup(), prune({ keepLeaves: true, keepAttributes: true, keepExtras: true }), weld());
// opt.simplify = { nodeName: ratio }: trims triangles while keeping UVs and seams
if (opt.simplify) { await MeshoptSimplifier.ready; for (const n of doc.getRoot().listNodes()) if (opt.simplify[n.getName()] && n.getMesh()) for (const p of n.getMesh().listPrimitives()) simplifyPrimitive(p, { simplifier: MeshoptSimplifier, ratio: opt.simplify[n.getName()], error: .01, lockBorder: false }); }
for (const t of doc.getRoot().listTextures()) {
  const slots = listTextureSlots(t), nrm = slots.some(s => /normal/i.test(s)), data = slots.every(s => /normal|occlusion|metallicRoughness/i.test(s));
  const key = Object.keys(opt.sizes || {}).find(k => (t.getName() || '').includes(k) || slots.some(s => s.includes(k)));
  const m = key ? opt.sizes[key] : (opt.max || 2048), im = sharp(t.getImage()); const md = await im.metadata(); const s = Math.min(1, m / Math.max(md.width, md.height));
  let p = sharp(t.getImage()); if (s < 1) p = p.resize(Math.round(md.width * s), Math.round(md.height * s), { kernel: 'lanczos3' });
  const buf = await p.webp({ quality: nrm ? (opt.nq || 92) : (opt.q || 88), effort: 5, smartSubsample: true }).toBuffer();
  t.setImage(new Uint8Array(buf)).setMimeType('image/webp');
}
doc.createExtension((await import('@gltf-transform/extensions')).EXTTextureWebP).setRequired(true);
// positions stay plain metres (Float32, snapped to 1/8192 m so meshopt packs them well): node transforms remain clean and
// geometry can go straight into an InstancedMesh. gltf-transform's meshopt() would quantise them and add a node scale.
for (const m of doc.getRoot().listMeshes()) for (const p of m.listPrimitives()) { const a = p.getAttribute('POSITION').getArray(); for (let i = 0; i < a.length; i++) a[i] = Math.round(a[i] * 8192) / 8192; }
await doc.transform(reorder({ encoder: MeshoptEncoder, target: 'size' }), quantize({ pattern: /^(?!POSITION)/, quantizeNormal: 10, quantizeTexcoord: 14, quantizeColor: 8 }));
doc.createExtension(EXTMeshoptCompression).setRequired(true).setEncoderOptions({ method: EXTMeshoptCompression.EncoderMethod.QUANTIZE });
await io.write(dst, doc);
