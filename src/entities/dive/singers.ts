import { BufferAttribute, BufferGeometry, Color, DoubleSide, Group, InstancedBufferAttribute, InstancedBufferGeometry, Mesh, MeshStandardMaterial, ShaderMaterial, Vector3 } from 'three';
import type { Game } from '../../core/game';
import { clamp, damp, saturate, smoothstep } from '../../core/math';
import { EurSinger, SINGER_LENGTH } from '../creatures/eur_singer';
import { pulseAtPhase, pulseGLSL } from '../creatures/rhythm';
import type { CreatureCtx } from '../creatures/types';
import { A, floorY, hash, nearRoute, routeAt, ROUTE_LEN, STAGE } from './layout';
import { waterize, W } from './water';
export type SingState = 'patrol' | 'approach' | 'procession' | 'gather' | 'reveal';
const S0 = nearRoute(A.singer.x, A.singer.z).s, N = A.nereus;
/** Regie der fünf nahen Sänger: Bahnen, Neugier, Geleit, Versammlung. Lokale Koordinaten. */
export class Singers {
  c!: EurSinger; state: SingState = 'patrol'; t = 0; readonly group = new Group(); /** Rumpfmitte des führenden Tieres */ readonly lead = new Vector3().copy(A.singer); /** Antwort auf einen Ping: 1 → 0 */ answer = 0; private answerT = -1; private flash = [0, 0, 0, 0, 0]; private near = 1e9; private glow = 0.55; private s: number[] = []; private side = 1; private started = false; /** kleinster Abstand Haut–Kapsel */ closest = 1e9;
  async load(g: Game) {
    this.c = await EurSinger.load(g.assets.base + 'creatures/', null, { count: 5, home: A.singer.clone().setY(-44), radius: 34, minY: -110, maxY: -3, autopilot: false, seed: 11 }); this.group.add(this.c.object); const seen = new Set<any>(); this.c.object.traverse((o) => { const m = (o as Mesh).material as MeshStandardMaterial; if (m && !seen.has(m)) { seen.add(m); waterize(m, { key: m.name }); } }); this.c.individuals.forEach((a, i) => { a.pace = 1; this.s[i] = S0; this.put(i, _a.copy(A.singer).add(_b.set(Math.cos(i * 1.257 + 0.5) * 33, -20 - 4 * (i % 3), Math.sin(i * 1.257 + 0.5) * 33)), _b.set(-Math.sin(i * 1.257 + 0.5), 0, Math.cos(i * 1.257 + 0.5))); });
  }
  /** Tier versetzen (nur im Dunkeln): Rumpf liegt danach gerade hinter dem Kopf */
  private put(i: number, p: Vector3, dir: Vector3) { const a = this.c.individuals[i]; dir.normalize(); a.position.copy(p); a.dir.copy(dir); a.history.forEach((h, k) => h.copy(p).addScaledVector(dir, -k * 0.12 - 0.02 * Math.sin(k * 0.1))); a.acc = 0; a.roll = 0; a.target.copy(p).addScaledVector(dir, 10); }
  mid(i: number, out: Vector3) { const v = this.c.individuals[i].spine[11]; return out.set(v.x, v.y, v.z); }
  approach(cap: Vector3, fwd: Vector3) {
    this.state = 'approach'; this.t = 0; this.started = false; this.near = 1e9; this.side = Math.sin(fwd.x * 9 + fwd.z * 5) > 0 ? 1 : -1; const yaw = Math.atan2(fwd.x, fwd.z) + this.side * 0.42; // Auftritt schräg von vorn aus dem Dunkel, dort wo der Spieler hinsieht
    this.spawn.set(cap.x + Math.sin(yaw) * 32, Math.max(cap.y - 5, floorY(cap.x, cap.z) + 8), cap.z + Math.cos(yaw) * 32); this.spawnDir.copy(cap).sub(this.spawn).setY(1.2).normalize();
  }
  private readonly spawn = new Vector3(); private readonly spawnDir = new Vector3();
  procession(player: number) { this.state = 'procession'; this.t = 0; for (let i = 0; i < 5; i++) this.s[i] = Math.max(this.s[i], Math.min(player, ROUTE_LEN - 40)); }
  gather() { if (this.state !== 'gather' && this.state !== 'reveal') { this.state = 'gather'; this.t = 0; } }
  /** Alle sofort ans Wrack stellen (Sprung im Drehbuch) */
  jump() { for (let i = 0; i < 5; i++) { const a = 1.1 * i + 0.4; this.ring(i, a, _a); this.ring(i, a + 0.1, _b); this.put(i, _a, _b.sub(_a)); } this.gather(); }
  reveal() { this.state = 'reveal'; this.t = 0; }
  ping(delay: number) { this.answerT = delay; }
  /** Kreisbahn am Wrack, von der Bühne aus gesehen dahinter */
  private ring(i: number, a: number, out: Vector3) { const b = Math.atan2(N.x - STAGE.x, N.z - STAGE.z), r = 10.5 + 2.6 * i, cx = N.x + Math.sin(b) * (9 + i * 2.2), cz = N.z + Math.cos(b) * (9 + i * 2.2); return out.set(cx + Math.cos(a) * r, -5 - 1.3 * i + 1.2 * Math.sin(a * 2 + i), cz + Math.sin(a) * r); }
  private aim(i: number, dt: number, cap: Vector3, capV: Vector3, capS: number) {
    const a = this.c.individuals[i], T = a.target; let pace = 1;
    if (this.state === 'patrol' || (this.state === 'approach' && i > 0)) { const R = this.state === 'patrol' ? 33 : 17 + 5 * i, cx = this.state === 'patrol' ? A.singer.x : cap.x, cz = this.state === 'patrol' ? A.singer.z : cap.z, an = Math.atan2(a.position.z - cz, a.position.x - cx) + 9 / R; T.set(cx + Math.cos(an) * R, (this.state === 'patrol' ? -44 - 5 * (i % 3) : cap.y - 4 + 5 * Math.sin(i * 2.1)), cz + Math.sin(an) * R); pace = this.state === 'patrol' ? 0.9 : 1.25; }
    else if (this.state === 'approach') {
      _a.copy(a.position).sub(cap); const d = _a.length(); this.near = Math.min(this.near, d); if (this.near > 8.2) { // Anflug: Vorbeizug mit gut drei Metern Abstand zur Haut
        _b.set(-_a.z, 0, _a.x).normalize().multiplyScalar(this.side * 5.4); T.copy(cap).add(_b).setY(cap.y + 0.4); pace = 1.45 + 1.5 * smoothstep(11, 24, d);
      } else { const R = 7, an = Math.atan2(_a.z, _a.x), dir = Math.sign(_a.x * a.dir.z - _a.z * a.dir.x) || 1; T.set(cap.x + Math.cos(an + dir * 0.85) * R, cap.y + 0.9 * Math.sin(this.t * 0.16) - 0.3, cap.z + Math.sin(an + dir * 0.85) * R); pace = 1.35; }
    } else if (this.state === 'procession') {
      const slot = 17 + [0, 9, 4, 15, 21][i], want = Math.min(ROUTE_LEN + 5, capS + slot), s = nearRoute(a.position.x, a.position.z).s; pace = clamp(1.7 + capV.length() * 1.05 + (want - s) * 0.14, 0.75, 14); /* auch vor einer schnellen Kapsel bleiben */ routeAt(s + 11, T); const n = nearRoute(T.x, T.z), sg = [1, -1, 1, -1, 1][i]; routeAt(n.s + 3, _a); routeAt(n.s - 3, _b); _a.sub(_b).normalize(); const lat = sg * [4.5, 7.5, 13, 14, 2][i]; T.x += -_a.z * lat; T.z += _a.x * lat; const y0 = -27 + 17 * smoothstep(S0, ROUTE_LEN - 60, s); T.y = Math.max(y0 - [1, 4, 0, 6, 8][i] + 1.5 * Math.sin(s * 0.05 + i), floorY(T.x, T.z) + 7); if (s > ROUTE_LEN - 26) this.s[i] = 1e9; if (this.s[i] > 1e8) { this.orbitTo(i, a, T); pace = 1.3; }
    } else { this.orbitTo(i, a, T); pace = this.state === 'reveal' ? 0.8 : 1; }
    // Kapsel nie rammen: seitlich ausweichen
    if (!(this.state === 'approach' && i === 0)) { _a.copy(a.position).sub(cap); const d = _a.length(); if (d < 9) T.addScaledVector(_a.normalize(), (9 - d) * 2.2); } a.pace = damp(a.pace ?? 1, pace, 0.7, dt);
  }
  private orbitTo(i: number, a: { position: Vector3 }, T: Vector3) { const b = Math.atan2(N.x - STAGE.x, N.z - STAGE.z), cx = N.x + Math.sin(b) * (9 + i * 2.2), cz = N.z + Math.cos(b) * (9 + i * 2.2); this.ring(i, Math.atan2(a.position.z - cz, a.position.x - cx) + (i % 2 ? -0.75 : 0.75), T); }
  update(dt: number, ctx: CreatureCtx, cap: Vector3, capV: Vector3, reach: (d: number) => number) {
    this.t += dt; const capS = nearRoute(cap.x, cap.z).s, I = this.c.individuals; if (this.state === 'approach' && !this.started && (pulseAtPhase(ctx.beatPhase) < 0.05 || this.t > 2)) { this.started = true; this.put(0, this.spawn, this.spawnDir); }
    for (let i = 0; i < 5; i++) this.aim(i, dt, cap, capV, capS); if (this.state === 'procession') { let all = true; for (let i = 0; i < 5; i++) if (this.s[i] < 1e8) all = false; if (all) this.gather(); }
    if (this.answerT >= 0) { this.answerT -= dt; if (this.answerT < 0) this.answer = 1; } this.answer = Math.max(0, this.answer - dt * 0.45);
    // Leuchten: verhalten im Freien, hell bei Antwort und Wendepunkt
    const want = this.state === 'reveal' ? 2.1 : this.state === 'gather' ? 0.6 : this.state === 'approach' ? 0.95 : 0.8; this.glow = damp(this.glow, want, this.state === 'reveal' ? 1.4 : 0.8, dt); this.c.glow = this.glow + this.answer * 2.4; this.c.update(dt, ctx); this.mid(0, this.lead); let c = 1e9; for (const v of I[0].spine) c = Math.min(c, Math.hypot(v.x - cap.x, v.y - cap.y, v.z - cap.z)); this.closest = c;
    // Höfe und Licht im Wasser: der Puls läuft von vorn nach hinten durch das Organ
    const cam = W.uCamL.value; for (let i = 0; i < 5; i++) { const ph = pulseAtPhase(ctx.beatPhase - 0.11), v = I[i].spine[5 + Math.round(8 * saturate((ctx.beatPhase % 1) * 2.2))]; this.flash[i] = ph * this.c.glow; const b = W.uBio.value[1 + i]; b.set(v.x - cam.x, v.y - cam.y, v.z - cam.z, 0.7); W.uBioC.value[1 + i].setRGB(0.16, 0.5, 0.78).multiplyScalar(this.flash[i] * 0.85 * reach(b.length())); }
  }
  dispose() { this.c?.dispose(); this.group.clear(); }
}
const _a = new Vector3(), _b = new Vector3();

/** Der Chor in der Tiefe: anderthalb Hundert ferne Sänger, die erst die Pulswelle des Wracks aus dem Dunkel holt. Ein Aufruf. */
export class Choir {
  readonly mesh: Mesh; readonly u: Record<string, any>; private g: InstancedBufferGeometry; private m: ShaderMaterial;
  constructor(count: number) {
    const g = (this.g = new InstancedBufferGeometry()), P: number[] = [], I: number[] = [], SN = 30, RN = 7; // x = Umfang/Breite, y = Teil (0 Rumpf, ±1 Flosse, 2 Lamellen), z = s
    let base = 0; for (let j = 0; j <= SN; j++) for (let i = 0; i <= RN; i++) { P.push((i / RN) * 6.28319, 0, j / SN); if (i < RN && j < SN) { const o = base + j * (RN + 1) + i; I.push(o, o + 1, o + RN + 1, o + 1, o + RN + 2, o + RN + 1); } } base += (SN + 1) * (RN + 1);
    for (const sd of [-1, 1]) { for (let j = 0; j <= SN; j++) for (let i = 0; i <= 2; i++) { P.push(i / 2, sd, j / SN); if (i < 2 && j < SN) { const o = base + j * 3 + i; I.push(o, o + 1, o + 3, o + 1, o + 4, o + 3); } } base += (SN + 1) * 3; }
    g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setIndex(I); const a = new Float32Array(count * 4), b = new Float32Array(count * 4); const back = Math.atan2(N.x - STAGE.x, N.z - STAGE.z);
    for (let i = 0; i < count; i++) { // dichter in der Blickachse der Bühne, sonst rundum
      const k = (i + 0.5) / count, front = i % 5 < 3, an = back + (front ? (hash(i, 71) - 0.5) * 2.1 : hash(i, 72) * 6.283), d = 27 + 118 * k ** 0.85 * (0.75 + 0.25 * hash(i, 73)), x = N.x + Math.sin(an) * d, z = N.z + Math.cos(an) * d, fl = floorY(x, z) + 5, y = Math.max(fl, -4.8 - (0.05 + 0.95 * hash(i, 74)) * (6 + d * 0.21)); a.set([x, y, z, hash(i, 75) * 6.283], i * 4); b.set([7 + 9 * hash(i, 76), 0.75 + 0.6 * hash(i, 77), hash(i, 78), hash(i, 79) > 0.5 ? 1 : -1], i * 4); }
    g.setAttribute('aA', new InstancedBufferAttribute(a, 4)); g.setAttribute('aB', new InstancedBufferAttribute(b, 4)); g.instanceCount = count;
    this.u = { ...W, uTime: { value: 0 }, uOrg: { value: new Vector3() }, uLit: { value: 0 }, uFill: { value: new Color(0.010, 0.035, 0.05) } };
    this.m = new ShaderMaterial({ uniforms: this.u, transparent: true, depthWrite: false, side: DoubleSide, premultipliedAlpha: true, vertexShader: /* glsl */ `attribute vec4 aA,aB; uniform vec3 uOrg,uNer,uCamL; uniform float uTime; varying vec3 vP; varying float vS,vK,vD,vSeed; varying vec2 vQ; varying vec3 vN;
      vec3 path(float s){ float R=aB.x, sp=.75*aB.w, a=aA.w+(uTime*sp-aB.w*s*${SINGER_LENGTH.toFixed(1)}*aB.y)/R; return vec3(cos(a)*R,1.3*sin(a*2.+aB.z*9.)+.25*sin(s*7.-uTime*.55),sin(a)*R); }
      float rad(float s){ return .62*pow(max(0.,sin(3.14159*pow(clamp(s,0.,1.),.62))),.7)*(1.-.35*s)+.02; }
      void main(){ float s=position.z; vec3 c=path(s), f=normalize(path(s-.02)-path(s+.02)), r=normalize(cross(f,vec3(0.,1.,0.))), u=cross(r,f); float q=rad(s)*aB.y; vec3 p; vK=abs(position.y); if(vK<.5){ vec3 n=r*sin(position.x)*.82+u*cos(position.x); p=c+n*q; vN=normalize(n); vQ=vec2(position.x,0.); } else { float w=1.05*aB.y*smoothstep(.05,.3,s)*(1.-smoothstep(.55,1.,s))*position.x, an=.75*sin(s*15.5-uTime*.9-position.x)-.2; p=c+r*position.y*(q*.7+w*cos(an))+u*w*sin(an); vN=normalize(u*cos(an)-r*position.y*sin(an)); vQ=vec2(position.x,1.); }
       vec3 L=aA.xyz+p; vP=L-uCamL; vS=s; vD=distance(aA.xyz+c,uNer); vSeed=aB.z; gl_Position=projectionMatrix*viewMatrix*vec4(vP,1.); }`,
      fragmentShader: /* glsl */ `uniform vec3 uWExt,uFill; uniform float uWBeat,uAwake,uLit; varying vec3 vP; varying float vS,vK,vD,vSeed; varying vec2 vQ; varying vec3 vN; ${pulseGLSL(1)}
      void main(){ float d=length(vP), aw=smoothstep(uAwake,uAwake-7.,vD); if(aw*uLit<=.001) discard; vec3 v=-vP/d; float nv=abs(dot(normalize(vN),v)); float be=crPulse(uWBeat-vD/58.-vS*.3); float lam=.55+.45*sin(vS*210.+vSeed*40.); vec3 e; float a;
       if(vK<.5){ float core=pow(nv,2.4)*smoothstep(.02,.1,vS)*(1.-smoothstep(.86,1.,vS)); e=vec3(.16,.56,.86)*be*(core*lam*1.7+.05)+vec3(.55,.10,.05)*core*(.018+.10*be)+uFill*(.25+1.2*pow(1.-nv,2.5)); a=.10+.4*pow(1.-nv,2.); }
       else { float ed=smoothstep(.75,1.,vQ.x); e=vec3(.12,.46,.70)*be*(.12*(1.-vQ.x)+.10*ed)+uFill*(.25+.9*ed)*(.6+.4*sin(vS*330.)); a=.05+.12*ed; }
       gl_FragColor=vec4(e*exp(-uWExt*vec3(1.,.5,.42)*d)*aw*uLit,a*aw*uLit*exp(-d*.03)); }` });
    this.mesh = new Mesh(g as unknown as BufferGeometry, this.m); this.mesh.frustumCulled = false; this.mesh.renderOrder = -4; this.mesh.visible = false;
  }
  update(dt: number, lit: number) { this.u.uTime.value += dt; this.u.uLit.value = lit; this.mesh.visible = lit > 0.002; }
  dispose() { this.g.dispose(); this.m.dispose(); this.mesh.removeFromParent(); }
}
