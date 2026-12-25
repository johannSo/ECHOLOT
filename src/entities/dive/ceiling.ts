import { BufferAttribute, BufferGeometry, Color, CylinderGeometry, DoubleSide, Group, Mesh, MeshStandardMaterial, Object3D, Sphere, Vector3 } from 'three';
import type { Game } from '../../core/game';
import { A, ceilLarge, fbm, hash, nearRoute, tileFlat } from './layout';
import { waterize } from './water';
/** Eisdecke von unten: 60-m-Kacheln (props/ice_ceiling_*), je Platz auf Wogen und Presseisrücken verformt; dazu Höhenraster für Kollision und Weider. */
const S = 60, HS = 30, RES = 240, FULL = 29.5, LOW = 2;
interface Kind { height: Float32Array; parts: { name: 'ceiling' | 'brinicles' | 'platelets'; geo: BufferGeometry; mat: MeshStandardMaterial }[]; low: BufferGeometry }
interface Slot { i: number; j: number; used: boolean; group: Group; meshes: Mesh[]; kind: number }
export const SHAFT_R = 1.95;
export class Ceiling {
  readonly group = new Group(); private kinds: Kind[] = []; private full: Slot[] = []; private low: Slot[] = []; private ice!: MeshStandardMaterial; private lowMat!: MeshStandardMaterial; private plate!: MeshStandardMaterial; private own: { dispose(): void }[] = [];
  async load(g: Game) {
    const [a, b] = await Promise.all([g.assets.model('props/ice_ceiling_a.glb'), g.assets.model('props/ice_ceiling_b.glb')]); let src: MeshStandardMaterial | null = null, pl: MeshStandardMaterial | null = null;
    a.scene.traverse((o) => { const m = (o as Mesh).material as MeshStandardMaterial; if (m?.name === 'ice_underside') src = m; if (m?.name === 'ice_platelet') pl = m; });
    const glow = /* glsl */ `float dN=distance(wL,uNer), film=wFilm(wL.xz)*(.35+.65*vRt); // wacher Rasen: Puls läuft vom Wrack her die Decke entlang
      float beat=wPulse(uWBeat-dN/58.), aw=smoothstep(uAwake,uAwake-9.,dN); float e=film*(.030*uTrail*vRt*(.45+1.5*beat)+aw*(.09+.85*beat)*(1.+2.2*exp(-dN/22.))); vec3 sh=wShell(vWr); wGlow+=vec3(.05,.52,.62)*e+vec3(.12,.62,.70)*sh*(.10+1.2*film)*(.5+.5*diffuseColor.g);`;
    // Eis unter Wasser: kaum Glanz, dafür dringt das Licht ein und kommt blaugrün zurück; Risse und Blasenbänder liegen im Eis
    const color = /* glsl */ `float big=vn2(wL.xz*.07), md=vn2(wL.xz*.6+3.); float vein=smoothstep(.86,1.,1.-abs(vn2(wL.xz*.33+7.)*2.-1.)); diffuseColor.rgb*=mix(vec3(.50,.66,.72),vec3(.95,1.,.99),smoothstep(.2,.8,big*.6+md*.4)); diffuseColor.rgb=mix(diffuseColor.rgb,vec3(.33,.38,.27),vein*.42*smoothstep(.35,.7,big)); float bub=smoothstep(.78,.92,vn2(wL.xz*7.))*smoothstep(.45,.75,vn2(wL.xz*.9+31.)); diffuseColor.rgb=mix(diffuseColor.rgb,vec3(1.),bub*.45);
      vec2 nq=wL.xz-uNer.xz; float nd=dot(nq,nq); if(nd<36.){ float rN=sqrt(nd)+1.3*(vn2(wL.xz*1.3)-.5)+.5*(vn2(wL.xz*4.)-.5), kr=vn2(wL.xz*6.); // Krustenhof ums Riff, zum Rand in Flecken; dicht am Fuß Kontaktschatten
        float hof=smoothstep(4.4,2.5,rN); hof=smoothstep(.15,.75,hof+.5*(kr-.5)); diffuseColor.rgb=mix(diffuseColor.rgb,vec3(.30,.23,.15)*(.65+.7*kr),hof*.85); diffuseColor.rgb*=1.-.45*smoothstep(3.4,2.3,rN); }`;
    const attr = { vpars: 'attribute float aRoute; varying float vRt;', vmain: 'vRt=aRoute;', pars: 'varying float vRt;' };
    const mk = (m: MeshStandardMaterial, key: string) => { const c = m.clone(); c.roughness = 0.62; c.metalness = 0; c.envMapIntensity = 0.5; this.own.push(c); return waterize(c, { key, glow, color, sss: [0.012, 0.055, 0.075], ...attr }); };
    this.ice = mk(src!, 'eisdecke'); this.lowMat = mk(src!, 'eisdecke'); this.lowMat.vertexColors = false; this.lowMat.color = new Color(0.72, 0.83, 0.86);
    const q = pl!.clone(); q.side = DoubleSide; q.depthWrite = false; q.opacity = Math.min(0.55, q.opacity || 0.5); q.envMapIntensity = 0.4; this.own.push(q); this.plate = waterize(q, { key: 'plattchen', sss: [0.05, 0.12, 0.14], glow: 'wGlow+=vec3(.10,.55,.62)*wShell(vWr)*.5*diffuseColor.a;' });
    this.kinds = [this.kind(a.scene), this.kind(b.scene)];
    for (let i = 0; i < 4; i++) this.full.push(this.slot(true)); for (let i = 0; i < (2 * LOW + 1) ** 2; i++) this.low.push(this.slot(false));
  }
  private kind(root: Object3D): Kind {
    const get = (n: string) => root.getObjectByName(n) as Mesh, c = get('ceiling'), height = raster(c.geometry); const col = get('collider').geometry, low = new BufferGeometry(), p = col.getAttribute('position'), uv = new Float32Array(p.count * 2); for (let i = 0; i < p.count; i++) { uv[i * 2] = p.getX(i) * -0.2; uv[i * 2 + 1] = p.getZ(i) * 0.2; }
    low.setAttribute('position', p); low.setAttribute('normal', col.getAttribute('normal')); low.setAttribute('uv', new BufferAttribute(uv, 2)); low.setIndex(col.index); this.own.push(low);
    return { height, low, parts: [{ name: 'ceiling', geo: c.geometry, mat: this.ice }, { name: 'brinicles', geo: get('brinicles').geometry, mat: this.ice }, { name: 'platelets', geo: get('platelets').geometry, mat: this.plate }] };
  }
  private slot(full: boolean): Slot { const group = new Group(), meshes: Mesh[] = []; for (let k = 0; k < (full ? 3 : 1); k++) { const m = new Mesh(new BufferGeometry(), full ? this.kinds[0].parts[k].mat : this.lowMat); m.castShadow = full && k < 2; m.receiveShadow = full; if (k === 2) m.renderOrder = -2; meshes.push(m); group.add(m); } this.group.add(group); group.visible = false; return { i: 1e9, j: 1e9, used: false, group, meshes, kind: -1 }; }
  private static which = (i: number, j: number) => (i === 0 && j === 0 ? 1 : i === 2 && j === -15 ? 0 : (hash(i * 7 + 3, j * 13 + 5) > 0.5 ? 1 : 0)) as 0 | 1;
  /** Höhe der Eisunterkante (lokal y) */
  heightAt(x: number, z: number): number {
    const i = Math.round(x / S), j = Math.round(z / S), k = this.kinds[Ceiling.which(i, j)]; let t = 0; if (k) { const u = ((x - i * S + HS) / S) * RES, v = ((z - j * S + HS) / S) * RES, a = Math.min(RES - 1, Math.max(0, Math.floor(u))), b = Math.min(RES - 1, Math.max(0, Math.floor(v))), f = u - a, g = v - b, H = k.height, n = RES + 1, o = b * n + a; t = (H[o] * (1 - f) + H[o + 1] * f) * (1 - g) + (H[o + n] * (1 - f) + H[o + n + 1] * f) * g; } return t * tileFlat(x, z) + ceilLarge(x, z);
  }
  private bake(s: Slot, i: number, j: number, full: boolean) {
    s.i = i; s.j = j; const kd = this.kinds[(s.kind = Ceiling.which(i, j))], cx = i * S, cz = j * S, G = 30, st = S / G, n = G + 3; const H = new Float32Array(n * n), R = new Float32Array(n * n); // grobes Feld der großen Form, dazwischen linear
    for (let b = 0; b < n; b++) for (let a = 0; a < n; a++) { const x = cx - HS + (a - 1) * st, z = cz - HS + (b - 1) * st; H[b * n + a] = ceilLarge(x, z); const d = nearRoute(x, z).d; R[b * n + a] = Math.exp(-((d / 15) ** 2)); }
    const smp = (F: Float32Array, x: number, z: number) => { const u = (x + HS) / st + 1, v = (z + HS) / st + 1, a = Math.min(n - 2, Math.max(0, Math.floor(u))), b = Math.min(n - 2, Math.max(0, Math.floor(v))), f = u - a, g = v - b, o = b * n + a; return (F[o] * (1 - f) + F[o + 1] * f) * (1 - g) + (F[o + n] * (1 - f) + F[o + n + 1] * f) * g; };
    const near = Math.hypot(cx - A.nereus.x, cz - A.nereus.z) < 60, hole = i === 0 && j === 0; let lo = 1e9, hi = -1e9;
    s.meshes.forEach((m, k) => {
      const src = full ? kd.parts[k].geo : kd.low, P = src.getAttribute('position'), N = src.getAttribute('normal'), cnt = P.count, g = m.geometry; let pos = g.getAttribute('position') as BufferAttribute, nor = g.getAttribute('normal') as BufferAttribute, rt = g.getAttribute('aRoute') as BufferAttribute;
      if (!pos || pos.count !== cnt) { g.dispose(); const h = (m.geometry = new BufferGeometry()); h.setAttribute('position', (pos = new BufferAttribute(new Float32Array(cnt * 3), 3))); h.setAttribute('normal', (nor = new BufferAttribute(new Int16Array(cnt * 3), 3, true))); h.setAttribute('aRoute', (rt = new BufferAttribute(new Uint8Array(cnt), 1, true))); }
      const h = m.geometry, p = pos.array as Float32Array, q = nor.array as Int16Array, r = rt.array as Uint8Array; h.setAttribute('uv', src.getAttribute('uv')); if (full && src.getAttribute('color')) h.setAttribute('color', src.getAttribute('color'));
      for (let v = 0; v < cnt; v++) {
        const x = P.getX(v), y = P.getY(v), z = P.getZ(v), f = near ? tileFlat(x + cx, z + cz) : 1, H0 = smp(H, x, z), hx = (smp(H, x + 0.7, z) - smp(H, x - 0.7, z)) / 1.4, hz = (smp(H, x, z + 0.7) - smp(H, x, z - 0.7)) / 1.4, Y = y * f + H0; p[v * 3] = x * 1.003; p[v * 3 + 1] = Y; p[v * 3 + 2] = z * 1.003; if (Y < lo) lo = Y; if (Y > hi) hi = Y;
        const ny = N.getY(v) / f, nx = N.getX(v) - hx * ny, nz = N.getZ(v) - hz * ny, l = 32767 / (Math.hypot(nx, ny, nz) || 1); q[v * 3] = nx * l; q[v * 3 + 1] = ny * l; q[v * 3 + 2] = nz * l; r[v] = smp(R, x, z) * 255;
      }
      pos.needsUpdate = nor.needsUpdate = rt.needsUpdate = true;
      if (hole) { const I = src.index!, keep: number[] = [], rr = SHAFT_R + 0.35; for (let t = 0; t < I.count; t += 3) { const a = I.getX(t), b = I.getX(t + 1), c = I.getX(t + 2); if (Math.min(Math.hypot(P.getX(a), P.getZ(a)), Math.hypot(P.getX(b), P.getZ(b)), Math.hypot(P.getX(c), P.getZ(c))) > rr) keep.push(a, b, c); } h.setIndex(keep); } else h.setIndex(src.index);
      (h.boundingSphere ??= new Sphere()).set(_c.set(0, (lo + hi) / 2, 0), Math.hypot(44, (hi - lo) / 2 + 3)); h.boundingBox = null; m.frustumCulled = true;
    });
    s.group.userData.L = _c.set(cx, 0, cz).clone();
  }
  /** Kacheln um die Kamera (lokal) halten; sync = alles sofort */
  update(cam: Vector3, sync = false) {
    const ci = Math.round(cam.x / S), cj = Math.round(cam.z / S); let budget = sync ? 99 : 1, lb = sync ? 99 : 3; const rd = (i: number, j: number) => Math.hypot(Math.max(0, Math.abs(cam.x - i * S) - HS), Math.max(0, Math.abs(cam.z - j * S) - HS));
    for (const s of this.full) s.used = false; for (const s of this.low) s.used = false;
    for (let j = cj - LOW; j <= cj + LOW; j++) for (let i = ci - LOW; i <= ci + LOW; i++) {
      const d = rd(i, j); let f = this.full.find((s) => s.i === i && s.j === j); if (d < FULL) { if (f) f.used = true; else if (budget > 0) { f = this.full.find((s) => !s.used && rd(s.i, s.j) >= FULL); if (f) { this.bake(f, i, j, true); f.used = true; budget--; } } }
      const hasFull = !!f?.used; let l = this.low.find((s) => s.i === i && s.j === j); if (!l && lb > 0) { l = this.low.find((s) => !s.used && (Math.abs(s.i - ci) > LOW || Math.abs(s.j - cj) > LOW)); if (l) { this.bake(l, i, j, false); lb--; } } if (l) { l.used = true; l.group.visible = !hasFull; }
    }
    for (const s of this.full) s.group.visible = s.used; for (const s of this.low) if (!s.used) s.group.visible = false;
  }
  place(cam: Vector3) { for (const L of [this.full, this.low]) for (const s of L) if (s.group.visible) s.group.position.copy(s.group.userData.L).sub(cam); }
  dispose() { for (const L of [this.full, this.low]) for (const s of L) for (const m of s.meshes) m.geometry.dispose(); for (const o of this.own) o.dispose(); this.group.clear(); this.full.length = this.low.length = this.kinds.length = 0; }
}
const _c = new Vector3();
/** Unterkante einer Kachel als Höhenraster (tiefster Punkt je Zelle) */
function raster(g: BufferGeometry): Float32Array {
  const P = g.getAttribute('position'), I = g.index!, n = RES + 1, H = new Float32Array(n * n).fill(1e9), k = RES / S;
  for (let t = 0; t < I.count; t += 3) {
    const a = I.getX(t), b = I.getX(t + 1), c = I.getX(t + 2), ax = (P.getX(a) + HS) * k, az = (P.getZ(a) + HS) * k, bx = (P.getX(b) + HS) * k, bz = (P.getZ(b) + HS) * k, cx = (P.getX(c) + HS) * k, cz = (P.getZ(c) + HS) * k, ay = P.getY(a), by = P.getY(b), cy = P.getY(c), D = (bx - ax) * (cz - az) - (cx - ax) * (bz - az); if (Math.abs(D) < 1e-9) continue;
    const x0 = Math.max(0, Math.ceil(Math.min(ax, bx, cx) - 0.01)), x1 = Math.min(RES, Math.floor(Math.max(ax, bx, cx) + 0.01)), z0 = Math.max(0, Math.ceil(Math.min(az, bz, cz) - 0.01)), z1 = Math.min(RES, Math.floor(Math.max(az, bz, cz) + 0.01));
    for (let z = z0; z <= z1; z++) for (let x = x0; x <= x1; x++) { const u = ((x - ax) * (cz - az) - (cx - ax) * (z - az)) / D, v = ((bx - ax) * (z - az) - (x - ax) * (bz - az)) / D; if (u < -0.02 || v < -0.02 || u + v > 1.02) continue; const y = ay + (by - ay) * u + (cy - ay) * v, o = z * n + x; if (y < H[o]) H[o] = y; }
  }
  for (let pass = 0; pass < 8; pass++) for (let i = 0; i < H.length; i++) if (H[i] > 1e8) { const x = i % n, z = (i / n) | 0; for (const [q, r] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) { const X = x + q, Z = z + r; if (X >= 0 && X < n && Z >= 0 && Z < n && H[Z * n + X] < 1e8) { H[i] = H[Z * n + X]; break; } } } return H;
}

/** Schmelzschacht: unregelmäßige Röhre mit Eisschichten. Unten ein echtes Loch in der Decke, oben laufen die Schichten per `scroll` vorbei. */
export class Shaft {
  readonly group = new Group(); readonly u = { uScroll: { value: 0 }, uDay: { value: 0 }, uWarm: { value: 0 }, uDirt: { value: 1 } }; readonly bottom: number; readonly top = 46; private own: { dispose(): void }[] = [];
  constructor(ceil: Ceiling, albedo: any, normal: any) {
    this.bottom = ceil.heightAt(0, 0) + 0.2; const y0 = -1.1, y1 = this.top, NS = 72, NH = 150, geo = new CylinderGeometry(1, 1, 1, NS, NH, true), P = geo.getAttribute('position'), UV = geo.getAttribute('uv');
    for (let i = 0; i < P.count; i++) { const a = Math.atan2(P.getX(i), P.getZ(i)), h = 0.5 + P.getY(i), y = y0 + (y1 - y0) * h * h * (1.35 - 0.35 * h), ca = Math.cos(a), sa = Math.sin(a); const flare = Math.exp(-Math.max(0, y - y0) * 0.9), r = SHAFT_R + 0.10 * Math.sin(3 * a + y * 0.7) + 0.07 * Math.sin(5 * a - y * 1.9) + 0.22 * fbm(ca * 1.5 + 9, sa * 1.5 + y * 0.8, 4) + flare * (1.5 + 0.5 * fbm(ca * 2 + 3, sa * 2, 3)); P.setXYZ(i, sa * r, y, ca * r); UV.setXY(i, (a / 6.2832) * 5, y / 2.6); }
    geo.computeVertexNormals(); const N = geo.getAttribute('normal'); for (let j = 0; j <= NH; j++) { const a = j * (NS + 1), b = a + NS, x = N.getX(a) + N.getX(b), y = N.getY(a) + N.getY(b), z = N.getZ(a) + N.getZ(b), l = Math.hypot(x, y, z); for (const k of [a, b]) N.setXYZ(k, x / l, y / l, z / l); } geo.deleteAttribute('color');
    const m = new MeshStandardMaterial({ color: 0xffffff, map: albedo, normalMap: normal, roughness: 0.3, metalness: 0, side: DoubleSide, envMapIntensity: 0.6 }); m.normalScale.set(0.9, 0.9); m.name = 'schacht';
    waterize(m, { key: 'schacht', uniforms: this.u, sss: [0.02, 0.07, 0.09], pars: 'uniform float uScroll,uDay,uDirt; float wD;', color: /* glsl */ `
      wD=wL.y+uScroll; float a=atan(wL.x,wL.z), wob=.5*vn2(vec2(a*2.,wD*.35))+.14*vn2(vec2(a*7.,wD*2.)); float y=wD+wob; // Tiefe im Eis, leicht gewellte Schichten
      float l1=vn2(vec2(y*.45,3.)), l2=vn2(vec2(y*2.3,7.)), l3=vn2(vec2(y*9.,1.)); float band=smoothstep(.55,.8,l1), fine=smoothstep(.62,.72,l2);
      vec3 clear=vec3(.24,.42,.50), white=vec3(.78,.88,.90), dirt=vec3(.36,.22,.13); vec3 c=mix(clear,white,band*.75+.25*l3); c=mix(c,white,fine*.55);
      float d=smoothstep(.72,.80,vn2(vec2(y*.21,11.)))*smoothstep(.35,.75,l2*.6+l3*.5); c=mix(c,dirt,d*uDirt*.8); // Salz- und Schwefeladern
      vec2 bq=vec2(a*13.,y*6.); vec2 bi=floor(bq), bf=fract(bq)-.5; float bh=h12(bi+3.); float bub=smoothstep(.34*bh+.04,.02,length(bf+vec2(bh-.5,h12(bi+9.)-.5)*.5))*step(.55,bh)*smoothstep(.3,.6,l1); c=mix(c,vec3(1.),bub*.8); // Blasen, zu Schnüren gezogen
      float cr=smoothstep(.965,1.,1.-abs(vn2(vec2(a*2.3+y*.5,y*.8))*2.-1.)); c+=cr*.35; diffuseColor.rgb=diffuseColor.rgb*1.25*c;`, glow: /* glsl */ `float up=exp(-max(0.,uDay-wD)*.12); wGlow+=vec3(.10,.36,.52)*up*diffuseColor.rgb*step(.001,uDay)*1.3;` });
    const me = new Mesh(geo, m); me.receiveShadow = true; me.frustumCulled = false; this.group.add(me); this.own.push(geo, m);
  }
  dispose() { this.own.forEach((o) => o.dispose()); this.group.clear(); this.group.removeFromParent(); }
}
