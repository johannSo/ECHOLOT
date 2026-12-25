import { DoubleSide, Group, Matrix4, Mesh, MeshStandardMaterial, Quaternion, Ray, Vector3 } from 'three';
import { MeshBVH } from 'three-mesh-bvh';
import { MarsMat } from '../creatures';
import { damp, saturate, smoothstep } from '../../core/math';
import { rng } from '../creatures';
import occUrl from './data/candor_occ.bin?url';
import { merge, type OccVolume, pick, type RockItem, SiteBase } from './common';

/** Candor Chasma: Überhang im Kopf einer Geländestufe, Rostschleier an der Rückwand. Fels: mars_overhang.glb, Öffnung nach Süden */
const OX = -70, OZ = -60;
export default class Candor extends SiteBase {
  private mat: MarsMat | null = null; private vol: OccVolume | null = null; private oy = 0; private boost = 0; private filmOpen = 0.1; private bvh: MeshBVH | null = null; private film = new Vector3(); private out = new Vector3();
  api = { light: (_on: boolean) => {}, /** Film weicht deutlich zurück, auch wenn die Lampe nicht genau trifft */ react: () => { this.boost = 9; } };
  clear() { this.mat?.dispose(); this.mat = null; this.vol = null; this.bvh = null; this.indoor = 1; super.clear(); }
  async build() {
    const src = await this.model('props/mars_overhang.glb'), N = (n: string) => src.getObjectByName(n)!; this.oy = (this.ground(OX, OZ) + this.ground(OX - 15, OZ) + this.ground(OX + 15, OZ)) / 3 - 0.25; const M = new Matrix4().makeTranslation(OX, this.oy, OZ);
    const vol = (this.vol = await this.volume(occUrl, { min: new Vector3(-28, -2, -26), max: new Vector3(28, 19, 18), grid: [56, 21, 44], matrix: M }));
    const meshes = (o: any): Mesh[] => { const r: Mesh[] = []; o.traverse((m: Mesh) => { if (m.isMesh) r.push(m); }); return r; };
    // Hindernis: Fels und Boden des Modells
    const col = new Mesh(this.own(pick(meshes(N('collider'))[0].geometry, ['position']).applyMatrix4(M))); col.visible = false; this.root.add(col); const bvh = (this.bvh = new MeshBVH(col.geometry)); (col.geometry as any).boundsTree = bvh;
    const seepAt = new Vector3().setFromMatrixPosition(N('mat_anchor_2').matrixWorld).applyMatrix4(M);
    // Fels: Farbe zum Boden der Umgebung gezogen, Schichttöne gegen Kachelmuster
    for (const part of ['rock', 'talus']) for (const m of meshes(N(part))) { const sm = m.material as MeshStandardMaterial, g = this.prepRock(pick(m.geometry, ['position', 'normal', 'uv', 'color']), M, undefined, 0.5), mat = this.rockMat({ map: sm.map!, normalMap: sm.normalMap!, vertexColors: true, mean: 0.17, tint: 0.62, gain: 1, dust: part === 'talus' ? 0.75 : 0.85, foot: part === 'talus' ? 0.16 : 0.5, bump: 1.1, rough: 0.95, spec: 0.1, wet: part === 'rock' ? [seepAt.x, seepAt.y, seepAt.z, 1.8] : undefined, side: DoubleSide, strata: [part === 'talus' ? 0.15 : 0.55, 0.62], vol }); const r = new Mesh(g, mat); r.castShadow = r.receiveShadow = true; r.name = part; this.root.add(r); }
    const wall = new MeshBVH(this.own(merge(meshes(N('rock')).map((m) => pick(m.geometry, ['position']))).applyMatrix4(M)));
    // Boden: ein Stück mit Geländelook trägt den Höhlenboden des Modells und Sandkeile rund um den Fuß
    const fl = pick(meshes(N('floor'))[0].geometry, ['position']).applyMatrix4(M), fb = new MeshBVH(fl), ray = new Ray(new Vector3(), new Vector3(0, -1, 0)), hit: any = {}, p = new Vector3();
    const floorY = (x: number, z: number) => { ray.origin.set(x, this.oy + 6, z); const h = fb.raycastFirst(ray, DoubleSide); return h ? h.point.y : null; };
    // e<1: Innenraum. Dahinter und daneben läuft der Hang als Schulter an den Fels, dazwischen (in der Felswand) bleibt eine Lücke
    const inn = (lx: number, lz: number) => Math.pow(Math.abs(lx) / 17, 2.6) + (lz < 0 ? Math.pow(-lz / 15.5, 2.6) : 0), nz = (a: number, b: number) => Math.sin(a * 0.31 + Math.sin(b * 0.27) * 1.7) * 0.6 + Math.sin(a * 0.83 - b * 0.61 + 2) * 0.28 + Math.sin(b * 1.7 + a * 0.4) * 0.12;
    // Bänke ungleicher Dicke: harte bilden Stirnen, weiche laufen als Böschung aus. Keine läuft durch, Klüfte brechen die Stirnen
    const ZB = [0, 1.1, 3.9, 4.8, 7.6, 8.5, 9.7, 12.6, 15.5];
    const shoulder = (lx: number, lz: number) => { const n = nz(lx, lz), a = Math.max(0, Math.abs(lx) - 20); let h = 13.6 * smoothstep(5.5 - a * 0.12 + n * 2.2, -17 + n * 2, lz) * smoothstep(37, 0, a + n * 3); if (h < 0.05) return h; const s = saturate((h + 0.5 * nz(lx * 0.3, lz * 0.3) + 0.3 * nz(lx * 1.25 + 4, lz * 1.25)) / 15.4) * 15.4; let i = 0; while (s >= ZB[i + 1]) i++;
      const B = ZB[i + 1] - ZB[i], hard = B > 1.5, side = smoothstep(-0.3, 0.3, nz(lx * 0.5 + i * 5, lz * 0.2)), gap = 5 + ((i * 37) % 5), q = (lx + 0.25 * lz) / gap + i * 0.37 + 0.12 * nz(lz, i * 3), joint = hard ? smoothstep(0.75, 0.2, Math.abs(q - Math.round(q)) * gap) : 0, t = (s - ZB[i]) / B, u = Math.max(0, t - 0.2 * joint);
      h += B * ((hard ? smoothstep(0, 0.25, u) : smoothstep(0.1, 0.9, u)) - t) * (hard ? 0.35 + 0.5 * side : 0.3 * side) * smoothstep(0.4, 2.5, h); return Math.max(0, h); };
    const height = (x: number, z: number, y0: number) => { const lx = x - OX, lz = z - OZ, room = inn(lx, lz) < 1.33, f = room ? floorY(x, z) : null, e = Math.min(1, Math.min(lx + 52, 52 - lx, lz + 28, 17 - lz) / 4); let y = y0 - 0.1; if (!room) y = Math.max(y, this.oy + shoulder(lx, lz) * saturate(e));
      if (f !== null) y = y0 - 0.05 + (f - y0 + 0.05) * smoothstep(11, 4, lz); if (!room && lz < -2) return y; const c = bvh.closestPointToPoint(p.set(x, Math.max(y, y0) + 0.5, z), hit, 0, 5), d = c ? c.distance : 5, n = 0.5 + 0.5 * nz(x * 1.3, z); return Math.max(y, y0 - 0.06 + (0.1 + 0.5 * n) * Math.exp(-Math.pow(d / (1.3 + 2 * n), 1.4)) * saturate(e)); };
    this.groundPatch({ x0: OX - 52, z0: OZ - 28, w: 104, d: 45, step: 0.5, height, vol, name: 'sand', hole: (x, z) => { const q = inn(x - OX, z - OZ); return z < OZ + 1.5 && q > 1.2 && q < 1.5; } });
    fl.dispose(); this.solid(col, 'rock'); this.clearRocks(OX, OZ - 9, 15.5); this.clearRocks(OX - 13, OZ - 9, 11); this.clearRocks(OX + 13, OZ - 9, 11);
    // Blockschutt vor der Öffnung und an den Flanken: große nahe am Fels
    const r = rng(77), items: RockItem[] = []; const add = (x: number, z: number, size: number, flat = 0) => { const w = Math.abs(x - (OX + 6)) < 5.5 && z > OZ - 4; if (w) return; /* Zugang frei */ if (items.some((q) => Math.hypot(q.x - x, q.z - z) < (q.size + size) * 0.45)) return; const y0 = this.ground(x, z), y = height(x, z, y0); if (y - y0 > 1.6) return; /* auf dem Sandkeil, nicht darunter */ items.push({ x, z, y, size, rot: r() * 6.28, v: Math.floor(r() * 8), sink: flat ? 0.02 + 0.05 * r() : 0.14 + 0.16 * r(), squash: flat || 0.75 + 0.3 * r() }); };
    // abgestürzte Platten am Fuß der rechten Schulter und an der linken Kante der Öffnung
    for (let i = 0; i < 34; i++) { const x = OX + [21, 27, 36][i % 3] + (r() + r() - 1) * 6; let z = OZ + 10; while (z > OZ - 4 && height(x, z, this.ground(x, z)) - this.ground(x, z) < 0.45) z -= 0.4; add(x, z + 2.6 * r() ** 1.7, 0.7 + 2.1 * r() ** 1.8, i % 4 ? 0.32 + 0.14 * r() : 0.7); } for (const [x, z, s] of [[-16.5, 3.6, 2.4], [-18.6, 5.2, 1.7], [-15, 6.6, 1.3], [-20.8, 3.9, 2.0]]) add(OX + x, OZ + z, s, 0.36);
    for (const s of [-1, 1]) for (let i = 0; i < 26; i++) { const q = r(); add(OX + s * (22 + 22 * q) + (r() - 0.5) * 3, OZ + 3 + 9 * r(), 0.35 + 1.9 * r() ** 3); }
    for (let i = 0; i < 44; i++) { const a = (r() - 0.5) * 44, q = r(); add(OX + a, OZ + 2 + 13 * q * q + Math.abs(a) * 0.1, 0.25 + 1.5 * r() ** 3.2); } add(OX - 13.5, OZ + 5.5, 2.6); add(OX - 10.6, OZ + 6.6, 1.3); add(OX + 17.5, OZ + 4.5, 2.1);
    await this.rockField({ glb: 'props/rocks_mars.glb', items, mat: { mean: 0.15, tint: 0.62, dust: 0.75, foot: 0.13, vol }, hiFrom: 0.7, name: 'schutt' });
    await this.biofilm(N('mat_anchor_2'), M, wall);
    this.setAnchor('landing', 0, 0); const gy = (x: number, z: number) => { ray.origin.set(x, this.oy + 6, z); const h = bvh.raycastFirst(ray, DoubleSide); return h ? h.point.y : this.ground(x, z); }; this.setAnchorAt('overhang', OX - 1, gy(OX - 1, OZ - 1), OZ - 1); this.setAnchorAt('biofilm', this.film.x, this.film.y, this.film.z);
  }
  /** Film auf die echte Wand legen: Strahlen aus der Raummitte, Tiefe geglättet, damit er Fugen überspannt */
  private async biofilm(a: any, M: Matrix4, wall: MeshBVH) {
    const c = new Vector3().setFromMatrixPosition(a.matrixWorld).applyMatrix4(M), out = this.out.set(0, 0, -1).applyQuaternion(a.getWorldQuaternion(new Quaternion())); out.y = 0; out.normalize(); const right = new Vector3(0, 1, 0).cross(out).normalize(), up = new Vector3(0, 1, 0), W = 4.6, H = 2.7, nx = 92, ny = 54, D = new Float32Array(nx * ny), ray = new Ray(new Vector3(), out.clone().negate()), P = (u: number, v: number, o: Vector3) => o.copy(c).addScaledVector(right, (u - 0.5) * W).addScaledVector(up, (v - 0.5) * H);
    c.y -= 0.15; for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) { P(i / (nx - 1), j / (ny - 1), ray.origin).addScaledVector(out, 2.2); const h = wall.raycastFirst(ray, DoubleSide); D[j * nx + i] = h ? 2.2 - h.distance : NaN; }
    let mean = 0, n = 0; for (const d of D) if (d === d) { mean += d; n++; } mean /= Math.max(1, n); for (let i = 0; i < D.length; i++) if (!(Math.abs(D[i] - mean) < 1.3)) D[i] = mean;
    for (let k = 0; k < 2; k++) { const Q = D.slice(); for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) for (let b = -1; b <= 1; b++) for (let e = -1; e <= 1; e++) { const x = i + e, y = j + b; if (x >= 0 && y >= 0 && x < nx && y < ny) D[j * nx + i] = Math.max(D[j * nx + i], Q[y * nx + x]); } } // Größtwert ringsum: keine Felskante sticht durch
    let S = D.slice(); for (let k = 0; k < 8; k++) { const Q = S.slice(); for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) { let s = 0, w = 0; for (let b = -1; b <= 1; b++) for (let e = -1; e <= 1; e++) { const x = i + e, y = j + b; if (x < 0 || y < 0 || x >= nx || y >= ny) continue; s += S[y * nx + x]; w++; } Q[j * nx + i] = Math.max(s / w, D[j * nx + i] + 0.004); } S = Q; }
    const at = (u: number, v: number) => { const x = saturate(u) * (nx - 1), y = saturate(v) * (ny - 1), i = Math.min(nx - 2, Math.floor(x)), j = Math.min(ny - 2, Math.floor(y)), f = x - i, g = y - j, o = j * nx + i; return (S[o] * (1 - f) + S[o + 1] * f) * (1 - g) + (S[o + nx] * (1 - f) + S[o + nx + 1] * f) * g; };
    const surface = (u: number, v: number, p: Vector3, nn: Vector3) => { const d = at(u, v), e = 0.012; P(u, v, p).addScaledVector(out, d + 0.006); const du = (at(u + e, v) - at(u - e, v)) / (2 * e * W), dv = (at(u, v + e) - at(u, v - e)) / (2 * e * H); nn.copy(out).addScaledVector(right, -du).addScaledVector(up, -dv).normalize(); };
    const m = (this.mat = await MarsMat.load(this.g.assets.base + 'creatures/', this.g.assets.gltf, { width: W, height: H, surface, seed: 63, retreat: 20, regrow: 90, segments: 160, nodules: 520 })); m.object.traverse((o) => { o.castShadow = false; }); this.root.add(m.object); P(0.5, 0.5, this.film).addScaledVector(out, at(0.5, 0.5) + 0.02); this.filmOpen = Math.max(0.012, this.vol!.open(_p.copy(this.film).addScaledVector(out, 0.8)));
  }
  update(dt: number) { this.boost = Math.max(0, this.boost - dt); }
  late(dt: number) {
    const g = this.g, eva = g.get('eva'), m = this.mat; this.toLocal(g.mode === 'eva' && eva?.active ? eva.pos : g.view.pos, _p); _p.y += g.mode === 'eva' ? 1.3 : 0; this.indoor = this.vol ? Math.max(0.02, this.vol.open(_p)) : 1; if (!m) return; const near = _p.distanceToSquared(this.film) < 45 * 45; m.object.visible = near; if (!near) return; // weiter weg trägt die Schattenkaskade nicht mehr, der Film läge in der Sonne
    
    const c = this.ctx(m.object, 1); if (this.boost > 0) { // Reaktion: gedachtes Licht streicht über den ganzen Film
      c.lampOn = true; c.lampPos.copy(this.film).addScaledVector(this.out, 2.35); const s = Math.sin(this.boost * 1.4) * 0.95; c.lampPos.x += this.out.z * s; c.lampPos.z -= this.out.x * s; c.lampDir.copy(this.out).negate(); } m.update(this.boost > 0 ? dt * 6 : dt, c); this.dimEnv(m.object, this.filmOpen);
  }
}
const _p = new Vector3(); void Group; void damp;
