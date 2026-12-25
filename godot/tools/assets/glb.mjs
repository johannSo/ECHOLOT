// GLB: unpack meshopt, turn quantised attributes into floats, give custom attributes names Godot keeps.
import { createHash } from 'node:crypto';
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { dequantize } from '@gltf-transform/functions';
import { MeshoptDecoder } from 'meshoptimizer';

/** VEC4 attributes that become TEXCOORD_2 (xy) and TEXCOORD_3 (zw). Godot joins the two into CUSTOM0. */
const CUSTOM = ['_AFAN', '_ARIG'];
/** What Godot 4.8 reads. Anything else stops the conversion instead of getting lost. */
const READABLE = ['EXT_texture_webp', 'KHR_materials_emissive_strength'];

let shared;
async function getIo() {
  if (!shared) {
    await MeshoptDecoder.ready;
    shared = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
  }
  return shared;
}

export async function convertGlb(bytes) {
  const io = await getIo();
  const doc = await io.readBinary(bytes);
  doc.disposeExtension('EXT_meshopt_compression');
  for (const prim of prims(doc)) splitCustom(doc, prim);
  await doc.transform(dequantize());
  const bad = doc.getRoot().listExtensionsUsed().map((e) => e.extensionName).filter((n) => !READABLE.includes(n));
  if (bad.length) throw new Error(`extensions Godot cannot read: ${bad.join(', ')}`);
  return Buffer.from(await io.writeBinary(doc));
}

/** The same without pictures, for code that reads vertices, skeleton and clips itself. */
export async function geometryOnly(bytes) {
  const io = await getIo();
  const doc = await io.readBinary(await convertGlb(bytes));
  for (const texture of doc.getRoot().listTextures()) texture.dispose();
  return Buffer.from(await io.writeBinary(doc));
}

const prims = (doc) => doc.getRoot().listMeshes().flatMap((m) => m.listPrimitives());

function splitCustom(doc, prim) {
  for (const name of prim.listSemantics().filter((s) => s.startsWith('_'))) {
    const from = prim.getAttribute(name);
    if (!CUSTOM.includes(name) || from.getType() !== 'VEC4') throw new Error(`no rule for attribute ${name} (${from.getType()})`);
    for (const [slot, offset] of [['TEXCOORD_2', 0], ['TEXCOORD_3', 2]]) {
      if (prim.getAttribute(slot)) throw new Error(`${slot} is already in use`);
      const data = new Float32Array(from.getCount() * 2);
      const v = [];
      for (let i = 0; i < from.getCount(); i++) {
        from.getElement(i, v); // already divided by 65535 if normalised
        data[i * 2] = v[offset];
        data[i * 2 + 1] = v[offset + 1];
      }
      prim.setAttribute(slot, doc.createAccessor(`${name}.${offset ? 'zw' : 'xy'}`, from.getBuffer()).setType('VEC2').setArray(data));
    }
    prim.setAttribute(name, null);
    if (!from.listParents().some((p) => p.propertyType !== 'Root')) from.dispose();
  }
}

/** Compares source and result value by value. Returns a list of differences and what was counted. */
export async function compareGlb(srcBytes, outBytes) {
  const io = await getIo();
  const a = summary(await io.readBinary(srcBytes));
  const b = summary(await io.readBinary(outBytes));
  const errors = [];
  for (const key of Object.keys(a)) {
    if (key === 'extensions') continue;
    const x = JSON.stringify(a[key]);
    const y = JSON.stringify(b[key]);
    if (x !== y) errors.push(`${key} differs`);
  }
  if (b.extensions.some((e) => !READABLE.includes(e))) errors.push(`extensions: ${b.extensions}`);
  return { errors, counts: { nodes: a.nodes.length, vertices: a.vertices, clips: a.animations.length, images: a.images.length } };
}

function summary(doc) {
  const root = doc.getRoot();
  const name = (x) => x?.getName() ?? null;
  const values = (acc) => (acc ? hashValues(acc) : null);
  let vertices = 0;
  const attributes = (holder) => {
    const out = {};
    for (const s of holder.listSemantics()) {
      const acc = holder.getAttribute(s);
      if (CUSTOM.includes(s)) {
        out.TEXCOORD_2 = hashValues(acc, 0, 2);
        out.TEXCOORD_3 = hashValues(acc, 2, 2);
      } else out[s] = values(acc);
    }
    return Object.fromEntries(Object.entries(out).sort(([p], [q]) => (p < q ? -1 : 1)));
  };
  return {
    extensions: root.listExtensionsUsed().map((e) => e.extensionName),
    scenes: root.listScenes().map((s) => [name(s), s.getExtras(), s.listChildren().map(name)]),
    nodes: root.listNodes().map((n) => [name(n), n.getTranslation(), n.getRotation(), n.getScale(), n.getExtras(), name(n.getMesh()), name(n.getSkin()), n.listChildren().map(name)]),
    meshes: root.listMeshes().map((m) => [name(m), m.getExtras(), m.getWeights(), m.listPrimitives().map((p) => {
      vertices += p.getAttribute('POSITION').getCount();
      return [p.getMode(), name(p.getMaterial()), values(p.getIndices()), attributes(p), p.listTargets().map(attributes)];
    })]),
    get vertices() { return vertices; },
    skins: root.listSkins().map((s) => [name(s), s.listJoints().map(name), name(s.getSkeleton()), values(s.getInverseBindMatrices())]),
    animations: root.listAnimations().map((c) => [name(c), c.getExtras(), c.listChannels().map((ch) => {
      const s = ch.getSampler();
      return [name(ch.getTargetNode()), ch.getTargetPath(), s.getInterpolation(), values(s.getInput()), values(s.getOutput())];
    })]),
    materials: root.listMaterials().map((m) => [name(m), m.getExtras(), m.getBaseColorFactor(), m.getEmissiveFactor(), m.getRoughnessFactor(), m.getMetallicFactor(), m.getAlphaMode(), m.getAlphaCutoff(), m.getDoubleSided(), m.getNormalScale(), m.getOcclusionStrength(),
      m.getExtension('KHR_materials_emissive_strength')?.getEmissiveStrength() ?? null,
      [m.getBaseColorTexture(), m.getNormalTexture(), m.getOcclusionTexture(), m.getMetallicRoughnessTexture(), m.getEmissiveTexture()].map(name),
      [m.getBaseColorTextureInfo(), m.getNormalTextureInfo(), m.getOcclusionTextureInfo(), m.getMetallicRoughnessTextureInfo(), m.getEmissiveTextureInfo()].map((i) => i && [i.getTexCoord(), i.getWrapS(), i.getWrapT()])]),
    images: root.listTextures().map((t) => [name(t), t.getMimeType(), sha(t.getImage())]),
  };
}

const sha = (bytes) => createHash('sha1').update(bytes).digest('hex');

function hashValues(acc, from = 0, size = acc.getElementSize()) {
  const n = acc.getCount();
  const out = new Float32Array(n * size);
  const v = [];
  for (let i = 0; i < n; i++) {
    acc.getElement(i, v);
    for (let k = 0; k < size; k++) out[i * size + k] = v[from + k];
  }
  return `${n}x${size}:${sha(new Uint8Array(out.buffer))}`;
}
