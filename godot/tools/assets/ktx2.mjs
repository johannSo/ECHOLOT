// Godot only loads KTX2 maps whose mip chain goes down to 1×1. Some of ours stop one or two steps earlier.
// It also unpacks every map marked sRGB to RGBA8 (Moon: 178 instead of 44 MB) and converts it to linear in 8 bits. So all
// maps are marked linear here, and the shader reads colour maps with source_color.

const LEVELS = 80; // the level index follows the fixed header, 24 bytes per level
const IMAGE = 20; // size of the BasisLZ global header and of each image description after it

function parse(b) {
  if (b.toString('latin1', 1, 7) !== 'KTX 20') throw new Error('not a KTX2 file');
  const u64 = (at) => Number(b.readBigUInt64LE(at));
  const levels = b.readUInt32LE(40);
  return {
    width: b.readUInt32LE(20),
    height: b.readUInt32LE(24),
    single: b.readUInt32LE(28) === 0 && b.readUInt32LE(32) <= 1 && b.readUInt32LE(36) === 1,
    basisLz: b.readUInt32LE(44) === 1,
    levels: Array.from({ length: levels }, (_, i) => ({ at: u64(LEVELS + 24 * i), size: u64(LEVELS + 24 * i + 8), raw: u64(LEVELS + 24 * i + 16) })),
    dfd: { at: b.readUInt32LE(48), size: b.readUInt32LE(52) },
    kvd: { at: b.readUInt32LE(56), size: b.readUInt32LE(60) },
    sgd: { at: u64(64), size: u64(72) },
  };
}

/**
 * Adds the missing small levels by repeating the smallest one. It is a single 4×4 block already, as every smaller level is,
 * so its data fits without encoding anything. Complete files come back as they are.
 */
export function completeMips(b) {
  const k = parse(b);
  const missing = Math.floor(Math.log2(Math.max(k.width, k.height))) + 1 - k.levels.length;
  if (missing <= 0) return b;
  const last = k.levels.length - 1;
  if (!k.basisLz || !k.single || Math.max(k.width, k.height) >> last > 4) throw new Error('cannot complete the mip levels');
  const part = ({ at, size }) => b.subarray(at, at + size);

  // The global data holds one description per level, largest level first.
  const sgd = part(k.sgd);
  const end = IMAGE * (1 + k.levels.length);
  const description = sgd.subarray(end - IMAGE, end);
  const newSgd = Buffer.concat([sgd.subarray(0, end), ...Array(missing).fill(description), sgd.subarray(end)]);

  const levels = [...k.levels, ...Array(missing).fill(k.levels[last])];
  const head = Buffer.alloc(LEVELS + 24 * levels.length);
  b.copy(head, 0, 0, LEVELS);
  head.writeUInt32LE(levels.length, 40);
  const chunks = [head];
  let at = head.length;
  const add = (bytes, align = 1) => {
    const gap = (align - (at % align)) % align;
    chunks.push(Buffer.alloc(gap), bytes);
    at += gap + bytes.length;
    return at - bytes.length;
  };
  head.writeUInt32LE(add(part(k.dfd), 4), 48);
  head.writeUInt32LE(k.kvd.size ? add(part(k.kvd), 4) : 0, 56);
  head.writeBigUInt64LE(BigInt(add(newSgd, 8)), 64);
  head.writeBigUInt64LE(BigInt(newSgd.length), 72);
  for (let i = levels.length - 1; i >= 0; i--) { // smallest first, as the format wants it
    head.writeBigUInt64LE(BigInt(add(part(levels[i]))), LEVELS + 24 * i);
    head.writeBigUInt64LE(BigInt(levels[i].size), LEVELS + 24 * i + 8);
    head.writeBigUInt64LE(BigInt(levels[i].raw), LEVELS + 24 * i + 16);
  }
  return Buffer.concat(chunks);
}

const SRGB = 2;
const LINEAR = 1;
/** Place of the transfer function in the data format descriptor. */
const transferAt = (b) => b.readUInt32LE(48) + 14;

export function markLinear(b) {
  const at = transferAt(b);
  if (b[at] === LINEAR) return b;
  if (b[at] !== SRGB) throw new Error('unknown transfer function ' + b[at]);
  const out = Buffer.from(b);
  out[at] = LINEAR;
  return out;
}

export const isLinear = (b) => b[transferAt(b)] === LINEAR;

/** True if all levels of `src` are in `out` unchanged and `out` goes down to 1×1. */
export function sameMips(src, out) {
  const a = parse(src);
  const b = parse(out);
  const bytes = (buffer, { at, size }) => buffer.subarray(at, at + size);
  return b.levels.length === Math.floor(Math.log2(Math.max(b.width, b.height))) + 1
    && a.levels.every((level, i) => bytes(src, level).equals(bytes(out, b.levels[i])));
}
