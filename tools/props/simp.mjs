// region-aware simplification with locked borders: node simp.mjs in.bin out.bin target  (in: u32 nv, u32 nf, f32 pos, u32 idx)
import { MeshoptSimplifier as S } from 'meshoptimizer'; import fs from 'fs';
await S.ready; const b = fs.readFileSync(process.argv[2]); const nv = b.readUInt32LE(0), nf = b.readUInt32LE(4); const pos = new Float32Array(b.buffer.slice(b.byteOffset + 8, b.byteOffset + 8 + nv * 12)); const idx = new Uint32Array(b.buffer.slice(b.byteOffset + 8 + nv * 12, b.byteOffset + 8 + nv * 12 + nf * 12));
const [r, e] = S.simplify(idx, pos, 3, (+process.argv[4]) * 3, 1.0, process.argv[5] === 'lock' ? ['LockBorder'] : []); fs.writeFileSync(process.argv[3], Buffer.from(r.buffer, r.byteOffset, r.byteLength)); console.log('simp', nf, '->', r.length / 3, 'err', e.toFixed(5));
