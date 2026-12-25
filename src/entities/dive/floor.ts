import { BufferAttribute, BufferGeometry, Color, Group, InstancedMesh, Matrix4, Mesh, MeshStandardMaterial, Object3D, Quaternion, Sphere, Vector3 } from 'three';
import type { Game } from '../../core/game';
import { A, fbm, floorY, hash, Spire, SPIRES, vn } from './layout';
import { waterize } from './water';
/** Seegrund: Eis unter Salzschlamm, Schlotreihe aus Salz und Magnesiummineral (Vorbild Lost City, Mittelatlantischer Rücken), Blöcke, leuchtende Matten. */
const C = 64, N = 36;
export class Floor {
  readonly group = new Group(); private chunks = new Map<string, Mesh>(); private mat!: MeshStandardMaterial; private own: { dispose(): void }[] = []; private spires: { o: Mesh; p: Vector3 }[] = []; private blocks: { o: InstancedMesh; p: Vector3 }[] = [];
  async load(g: Game) {
    const T = (n: string, srgb: boolean) => g.assets.texture(`surface/${n}.webp`, { srgb, repeat: true }); const [al, no, al2, no2, rocks] = await Promise.all([T('regolith_gravel_albedo', true), T('regolith_gravel_normal', false), T('ice_rough_granular_albedo', true), T('ice_rough_granular_normal', false), g.assets.model('props/rocks_ice.glb')]);
    const m = (this.mat = new MeshStandardMaterial({ map: al, normalMap: no, roughness: 0.9, metalness: 0, envMapIntensity: 0.5 })); m.name = 'seegrund'; m.normalScale.set(1.3, 1.3);
    waterize(m, { key: 'seegrund', color: /* glsl */ `float a=vn2(wL.xz*.045+4.), b=vn2(wL.xz*.31), c=vn2(wL.xz*2.1); vec3 silt=vec3(.62,.54,.44), salt=vec3(1.25,1.2,1.1), rust=vec3(.55,.30,.16); vec3 k=mix(silt,salt,smoothstep(.52,.78,a*.6+b*.4)); k=mix(k,rust,smoothstep(.62,.8,b*.7+c*.3)*.55); diffuseColor.rgb*=k*.85;`, glow: /* glsl */ `float dN=distance(wL.xz,uNer.xz), f=wFilm(wL.xz*.9+40.), aw=smoothstep(uAwake,uAwake-9.,dN), be=wPulse(uWBeat-distance(wL,uNer)/58.); wGlow+=vec3(.05,.50,.60)*f*exp(-dN*dN/16000.)*(.05*uTrail*(.5+be)+aw*(.05+.5*be))+vec3(.1,.55,.6)*wShell(vWr)*(.05+.9*f);`, sss: [0.004, 0.012, 0.014] });
    const s = new MeshStandardMaterial({ map: al2, normalMap: no2, roughness: 0.82, metalness: 0, envMapIntensity: 0.6, vertexColors: true, color: new Color(1.5, 1.46, 1.34) }); s.name = 'schlot'; s.normalScale.set(1.6, 1.6);
    // Farbe rot = Kolonien (Kronen, Simse), blau = Vertiefungen
    waterize(s, { key: 'schlot', color: 'float co=vColor.r, cav=vColor.b, st=vn2(vec2(atan(wL.x,wL.z)*9.,wL.y*.35))*.5+vn2(wL.xz*1.7+wL.y*.9)*.5; diffuseColor.rgb=texture2D(map,vMapUv).rgb*diffuse*mix(vec3(.92,.88,.78),vec3(.42,.28,.17),smoothstep(.45,.85,st*.7+cav*.45))*(1.-.7*cav);', glow: /* glsl */ `float co2=vColor.r, dN=distance(wL,uNer), be=wPulse(uWBeat-dN/58.), aw=smoothstep(uAwake,uAwake-9.,dN); vec3 wq=wL+vec3(vn3(wL*2.3),vn3(wL*2.3+7.),vn3(wL*2.3+13.))*.9; float sp=smoothstep(.58,.86,vn3(wq*9.)*.55+vn3(wq*23.)*.45)*smoothstep(.3,.75,vn3(wL*1.1))*1.9, sm=smoothstep(.35,.9,vn3(wq*1.7+5.)*.7+vn3(wq*7.)*.3); float e=co2*(sp*1.3+.18*sm); wGlow+=mix(vec3(.05,.50,.62),vec3(.16,.62,.42),vn3(wL*.6))*e*(.085*uTrail*(.6+.8*be)+aw*(.10+1.0*be))+vec3(.1,.55,.6)*wShell(vWr)*(.05+e);`, sss: [0.006, 0.02, 0.02] });
    this.own.push(m, s); const G = [0, 1, 2].map((v) => spireGeo(v)); this.own.push(...G);
    for (const q of SPIRES) { const o = new Mesh(G[q.v], s), k = q.h / 30; o.rotation.y = q.rot; o.scale.set(q.r / 4.6, k, q.r / 4.6); o.castShadow = o.receiveShadow = true; this.group.add(o); this.spires.push({ o, p: new Vector3(q.x, q.y, q.z) }); }
    this.scatter(rocks.scene);
  }
  /** Abgebrochene Mineralblöcke um die Schlotfüße */
  private scatter(root: Object3D) {
    const src: Mesh[] = []; for (let i = 0; i < 7; i++) { const o = root.getObjectByName(`rock_${i}_lod1`) as Mesh; if (o?.isMesh) src.push(o); } if (!src.length) return; const mat = (src[0].material as MeshStandardMaterial).clone(); mat.color = new Color(0.86, 0.78, 0.66); mat.envMapIntensity = 0.5; waterize(mat, { key: 'bloecke', sss: [0.004, 0.012, 0.014], glow: 'wGlow+=vec3(.1,.55,.6)*wShell(vWr)*.06;' }); this.own.push(mat);
    const m = new Matrix4(), q = new Quaternion(), P = new Vector3(), sc = new Vector3(), up = new Vector3(), Y = new Vector3(0, 1, 0), per = 6; let n = 0;
    SPIRES.forEach((s, si) => { if (si % 2) return; const geo = src[si % src.length].geometry, im = new InstancedMesh(geo, mat, per * 5), c = new Vector3(s.x, s.y, s.z); for (let i = 0; i < per * 5; i++) { const a = hash(n, 1) * 6.283, d = s.r * (0.9 + 2.6 * hash(n, 2) ** 1.4), x = s.x + Math.cos(a) * d, z = s.z + Math.sin(a) * d, k = 0.35 + 2.4 * hash(n, 3) ** 3; up.set(floorY(x - 0.6, z) - floorY(x + 0.6, z), 1.2, floorY(x, z - 0.6) - floorY(x, z + 0.6)).normalize(); q.setFromUnitVectors(Y, up).multiply(_q.setFromAxisAngle(Y, hash(n, 4) * 6.28)); m.compose(P.set(x, floorY(x, z) - 0.16 * k, z).sub(c), q, sc.set(k, k * (0.6 + 0.6 * hash(n, 5)), k)); im.setMatrixAt(i, m); n++; } im.receiveShadow = true; im.computeBoundingSphere(); this.group.add(im); this.blocks.push({ o: im, p: c }); });
  }
  private chunk(i: number, j: number) {
    const g = new BufferGeometry(), n = N + 1, P = new Float32Array(n * n * 3), Q = new Float32Array(n * n * 3), UV = new Float32Array(n * n * 2), st = C / N, I: number[] = []; let lo = 1e9, hi = -1e9; const H = new Float32Array((n + 2) * (n + 2)); for (let b = 0; b < n + 2; b++) for (let a = 0; a < n + 2; a++) H[b * (n + 2) + a] = floorY(i * C + (a - 1) * st, j * C + (b - 1) * st);
    for (let b = 0; b < n; b++) for (let a = 0; a < n; a++) { const o = b * n + a, h = (b + 1) * (n + 2) + a + 1, y = H[h]; P.set([a * st, y, b * st], o * 3); _v.set(H[h - 1] - H[h + 1], 2 * st, H[h - n - 2] - H[h + n + 2]).normalize(); Q.set([_v.x, _v.y, _v.z], o * 3); UV.set([(i * C + a * st) / 3.4, -(j * C + b * st) / 3.4], o * 2); lo = Math.min(lo, y); hi = Math.max(hi, y); if (a < N && b < N) I.push(o, o + n, o + 1, o + 1, o + n, o + n + 1); }
    g.setAttribute('position', new BufferAttribute(P, 3)); g.setAttribute('normal', new BufferAttribute(Q, 3)); g.setAttribute('uv', new BufferAttribute(UV, 2)); g.setIndex(I); g.boundingSphere = new Sphere(new Vector3(C / 2, (lo + hi) / 2, C / 2), Math.hypot(C * 0.72, (hi - lo) / 2)); const m = new Mesh(g, this.mat); m.receiveShadow = true; m.layers.mask = this.group.layers.mask; this.group.add(m); return m;
  }
  /** Bodenstücke nur, wo sie überhaupt zu sehen sein können */
  update(cam: Vector3, sync = false) {
    const deep = cam.y - floorY(cam.x, cam.z) < 62, R = Math.hypot(cam.x - A.nereus.x, cam.z - A.nereus.z) < 260 ? 128 : 76; let made = 0; for (const m of this.chunks.values()) m.visible = false; if (!deep && R < 100) return; const i0 = Math.floor((cam.x - R) / C), i1 = Math.floor((cam.x + R) / C), j0 = Math.floor((cam.z - R) / C), j1 = Math.floor((cam.z + R) / C);
    for (let j = j0; j <= j1; j++) for (let i = i0; i <= i1; i++) { const k = i + '/' + j; let m = this.chunks.get(k); if (!m) { if (made >= (sync ? 99 : 1)) continue; made++; m = this.chunk(i, j); this.chunks.set(k, m); } m.visible = true; m.userData.i = i; m.userData.j = j; }
  }
  place(cam: Vector3) { for (const m of this.chunks.values()) if (m.visible) m.position.set(m.userData.i * C - cam.x, -cam.y, m.userData.j * C - cam.z); for (const L of [this.spires, this.blocks]) for (const s of L) { s.o.visible = Math.hypot(s.p.x - cam.x, s.p.z - cam.z) < 135; s.o.position.copy(s.p).sub(cam); } }
  dispose() { for (const m of this.chunks.values()) m.geometry.dispose(); this.chunks.clear(); for (const b of this.blocks) b.o.dispose(); for (const o of this.own) o.dispose(); this.group.clear(); this.spires.length = this.blocks.length = 0; }
}
const _v = new Vector3(), _q = new Quaternion();
/** Schlot: mehrere verwachsene, geneigte Türme mit Simsen und Rippen; 30 m hoch, Fußradius ~4,6 m, Fuß bei y = 0 */
function spireGeo(v: number): BufferGeometry {
  const P: number[] = [], C2: number[] = [], UV: number[] = [], I: number[] = [], rnd = (k: number) => hash(v * 31 + 7, k * 17 + 3), towers = 5 + v; let base = 0;
  for (let t = 0; t < towers; t++) {
    const main = t === 0, H = main ? 30 : 30 * (0.22 + 0.62 * rnd(t) ** 1.2), a0 = t * 2.1 + rnd(t + 20) * 1.4, off = main ? 0 : 1.1 + 2.1 * rnd(t + 40), lean = main ? 0.03 : 0.05 + 0.13 * rnd(t + 60), R0 = main ? 3.1 : 1.3 + 1.5 * rnd(t + 80), NA = main ? 44 : 30, NH = main ? 84 : 48, sd = v * 13.7 + t * 5.1;
    for (let j = 0; j <= NH; j++) for (let i = 0; i <= NA; i++) {
      const h = j / NH, y = H * h, a = (i / NA) * Math.PI * 2, ca = Math.cos(a), sa = Math.sin(a); const cx = Math.cos(a0) * (off + lean * y) + 0.5 * Math.sin(y * 0.21 + sd), cz = Math.sin(a0) * (off + lean * y) + 0.5 * Math.cos(y * 0.17 + sd * 2);
      let r = R0 * (0.16 + 0.84 * (1 - h) ** 0.75) * (1 + 0.35 * Math.exp(-h * 9)) * (h > 0.97 ? Math.sqrt(Math.max(0, 1 - ((h - 0.97) / 0.03) ** 2)) : 1); // verjüngt, Fuß breiter, runde Kuppe
      const ledge = Math.max(0, vn(y * 0.34 + sd, ca * 0.9 + sd) - 0.62) * 2.6, shelf = ledge * (0.4 + 0.9 * vn(ca * 1.4 + sd, sa * 1.4 + y * 0.09)), rib = fbm(ca * 2.3 + sd, sa * 2.3 + y * 0.10, 4), knob = fbm(ca * R0 * 1.3 + y * 0.55 + sd, sa * R0 * 1.3 - y * 0.62, 4); r *= 1 + 0.42 * rib + 0.28 * knob; r += shelf * (0.5 + 0.22 * R0) * (1 - h * 0.4);
      P.push(cx + ca * r, y - 0.22 * shelf * shelf + 0.35 * knob, cz + sa * r); UV.push((a / 6.2832) * Math.max(2, Math.round(R0 * 2.2)), y / 2.4); const crown = Math.min(1, Math.max(0, (h - 0.72) / 0.25)); C2.push(Math.min(1, 0.05 + crown * 0.85 + Math.min(1, shelf * 1.2) * 0.7), 0.5, Math.min(1, Math.max(0, -rib * 1.7 - knob * 1.1)));
      if (i < NA && j < NH) { const o = base + j * (NA + 1) + i; I.push(o, o + NA + 1, o + 1, o + 1, o + NA + 1, o + NA + 2); }
    } base += (NA + 1) * (NH + 1);
  }
  const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setAttribute('uv', new BufferAttribute(new Float32Array(UV), 2)); g.setAttribute('color', new BufferAttribute(new Float32Array(C2), 3)); g.setIndex(I); g.computeVertexNormals();
  const nn = g.getAttribute('normal'), p = g.getAttribute('position'), seen = new Map<string, number>(); for (let i = 0; i < p.count; i++) { const k = `${p.getX(i).toFixed(3)},${p.getY(i).toFixed(3)},${p.getZ(i).toFixed(3)}`, o = seen.get(k); if (o === undefined) seen.set(k, i); else { _v.set(nn.getX(o) + nn.getX(i), nn.getY(o) + nn.getY(i), nn.getZ(o) + nn.getZ(i)).normalize(); nn.setXYZ(o, _v.x, _v.y, _v.z); nn.setXYZ(i, _v.x, _v.y, _v.z); } } // Naht glätten
  g.computeBoundingSphere(); return g;
}
export type { Spire };
