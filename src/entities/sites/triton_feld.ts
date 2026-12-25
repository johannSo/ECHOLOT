import { AnimationAction, AnimationMixer, BufferAttribute, BufferGeometry, Color, LoopOnce, Matrix3, Mesh, MeshStandardMaterial, Object3D, ShaderMaterial, Texture, Vector3, Vector4 } from 'three';
import type { Game } from '../../core/game';
import type { Place } from '../../world/places';
import { BODY } from '../../world/bodies';
import { CSM_SEL, FARSH_GLSL, SURF_GLSL } from '../../render/terrain';
import { LAMP_GLSL, NOISE_GLSL, U } from '../../render/shared';
import { damp, smoothstep } from '../../core/math';
import { TriChoir } from '../creatures';
import { CHOIR_GLSL } from '../creatures/tri_choir';
import { NOISE_GLSL as CR_NOISE } from '../creatures/flesh';
import { SiteBase } from './common';
import { IceMesh, iceMaterial, rnd } from './icekit';

/** Klareis-Feld auf Triton: ein See aus durchsichtigem Stickstoffeis (Kreis von 2,1 km im Nordwesten, Wanne in places.ts), darunter der Lichtchor.
 *  api: mood('calm'|'silent'|'answer'), wave() Lichtfront bis zum Horizont, knocker(on), packKnocker(). */
const LAKE = { x: -1124, z: -1749, r: 2072 }, LEVEL = -0.4, CH = { x: -92, z: -50 }, RAD = 125, LA = { x: 105, z: -30 }, KI = { x: -32, z: -40 }, KL = { x: -40, z: -51 };
// Inszenierung: gelandet wird östlich am Ufer (LA), der Weg aufs Eis (KI) führt genau auf Neptun und seine Spiegelung zu; die Handlung hält den Spieler 9 m vor KI an und lässt ihn nach unten sehen
type Mood = 'calm' | 'silent' | 'answer';
/** Kolonien, gesehen vom Anker `klareis` in Richtung Neptun: Meter voraus, rechts, Halbmesser, Stärke, große / mittlere / kleine Rosetten. Dazwischen bleibt das Eis dunkel; die Spiegelung Neptuns liegt frei */
const KOL = [[-4, 0.5, 6.5, 1, 0, 4, 40], [13, -9, 5, 1, 1, 5, 24], [31, 15, 9, 1, 2, 9, 46], [54, -21, 13, 1, 3, 12, 64], [82, 30, 17, 0.9, 3, 14, 80], [98, -46, 19, 0.9, 3, 14, 80], [9.5, 16, 3, 0.7, 0, 3, 12], [-13, 24, 8, 0.9, 1, 6, 30], [-7, -13, 3.4, 0.6, 0, 3, 11], [62, 62, 17, 0.8, 2, 10, 56], [22, -44, 9, 0.7, 1, 6, 30]] as const;
/** Die große Gruppe unter den Füßen am Haltepunkt (voraus −9): voraus, rechts, Größe, Tiefe (m), Helligkeit */
const HELD = [[-5.4, 0.4, 5.0, 1.8, 1], [-2.2, -2.9, 6.8, 2.5, 0.95], [-1.2, 3.2, 5.8, 2.3, 0.9], [-6.6, -3.0, 3.0, 1.2, 0.9], [-7.0, 3.2, 2.5, 1.1, 0.8], [-3.4, 5.6, 3.2, 1.6, 0.7], [1.4, -0.2, 4.4, 2.9, 0.8], [-10.2, 0.9, 3.4, 1.7, 0.8], [-11.6, -2.8, 4.6, 2.4, 0.8], [-4.4, -6.4, 3.6, 1.9, 0.75]] as const;
export default class TritonFeld extends SiteBase {
  private choir: TriChoir | null = null; private ice: ShaderMaterial | null = null; private mood: Mood = 'calm'; private front = -1; private frontK = 0;
  private mix: AnimationMixer | null = null; private acts: Record<string, AnimationAction> = {}; private knock: Object3D | null = null; private ind: MeshStandardMaterial | null = null; private on = false; private packed = false; private packT = 0; private hit = 99; private kt = 0; private amp = 1; private aW = 1;
  constructor(g: Game, place: Place) {
    super(g, place);
    this.api = {
      mood: (m: Mood) => { this.mood = m; },
      /** eine Lichtfront läuft vom Hörer bis zum Horizont (rund 13 s) */ wave: () => { this.front = 0; },
      knocker: (on = true) => { this.on = on; if (on) { this.packed = false; if (this.knock) this.knock.visible = true; } this.play(); },
      packKnocker: () => { this.on = false; this.play(); this.packed = true; this.packT = 0; },
    };
  }
  private colonies = KOL.map(() => new Vector4()); private choirAt = new Vector3();
  /** Rosetten setzen: je Kolonie wenige große in der Mitte, viele kleine am Rand, dazu einzelne im Dunkeln */
  private compose(): number[][] {
    const r = rnd(41), w = this.g.world, d = this.dirToLocal(new Vector3().copy(w.bodyPos('neptune')).sub(this.origin)).setY(0).normalize(), out: number[][] = [], gauss = () => (r() + r() + r() - 1.5) * 1.15;
    const put = (x: number, z: number, size: number, dep: number, br: number) => { if (Math.hypot(x - LAKE.x, z - LAKE.z) < LAKE.r - 5 && Math.hypot(x - CH.x, z - CH.z) < RAD) out.push([x - CH.x, z - CH.z, size, dep, br]); };
    for (const [f, s, size, dep, br] of HELD) put(KI.x + d.x * f - d.z * s, KI.z + d.z * f + d.x * s, size, dep, br); this.choirAt.set(KI.x - d.x * 5 - CH.x, KI.z - d.z * 5 - CH.z, 17);
    KOL.forEach(([f, s, R, k, big, mid, few], i) => { const cx = KI.x + d.x * f - d.z * s, cz = KI.z + d.z * f + d.x * s; this.colonies[i].set(cx - CH.x, cz - CH.z, R, k);
      const ring = (n: number, spread: number, s0: number, s1: number, d0: number, d1: number) => { for (let j = 0; j < n; j++) { const x = cx + gauss() * R * spread, z = cz + gauss() * R * spread; put(x, z, s0 + (s1 - s0) * r(), d0 + (d1 - d0) * r(), 0.35 + 0.65 * r()); } };
      ring(big, 0.35, 4.6, 7, 1.7, 2.6); ring(mid, 0.75, 1.9, 3.4, 1.2, 2.6); ring(few, 1.15, 0.45, 1.5, 0.7, 2.4); });
    for (let j = 0; j < 46; j++) { const a = r() * 6.283, q = RAD * Math.sqrt(r()); put(CH.x + Math.cos(a) * q, CH.z + Math.sin(a) * q, 0.4 + 1.2 * r() * r(), 1 + 1.6 * r(), 0.25 * r()); }
    return out;
  }
  /** Eisspiegel in lokalen Achsen, folgt der Kugel */
  private level(x: number, z: number) { return LEVEL - (x * x + z * z) / (2 * this.T!.R); }

  async build() {
    const g = this.g, A = g.assets; const tex = (n: string, srgb: boolean) => A.texture('surface/' + n, { srgb, repeat: true });
    const spots = this.compose(); const [nrm, snowA, snowN, C, K] = await Promise.all([tex('clear_deep_ice_normal.webp', false), tex('snow_nitrogen_albedo.webp', true), tex('snow_nitrogen_normal.webp', false), TriChoir.load('/assets/creatures/', A.gltf, { iceSheet: false, radius: RAD, count: spots.length, spots, horizon: 2400, intensity: 1, seed: 19, waveSpeed: 45 }), A.model('props/knocker.glb')]);
    // ---- Chor ----
    this.choir = C; this.own(C); C.uniforms.uFrostT.value = 0.66; C.uniforms.uClear.value.copy(this.choirAt); C.object.position.set(CH.x, this.level(CH.x, CH.z), CH.z); this.root.add(C.object);
    // ---- Eisfläche: Ringnetz um den begehbaren Teil, nach außen gröber ----
    const cx = KL.x, cz = KL.z, NR = 46, NA = 96, P: number[] = [cx, this.level(cx, cz), cz], I: number[] = []; for (let i = 1; i <= NR; i++) { const r = 4 * (i / NR) + 4500 * (i / NR) ** 3.2; for (let a = 0; a < NA; a++) { const t = (a / NA) * 6.28318; let x = cx + Math.cos(t) * r, z = cz + Math.sin(t) * r; const dx = x - LAKE.x, dz = z - LAKE.z, d = Math.hypot(dx, dz), m = LAKE.r + 80; if (d > m) { x = LAKE.x + (dx / d) * m; z = LAKE.z + (dz / d) * m; } P.push(x, this.level(x, z), z); } }
    for (let a = 0; a < NA; a++) I.push(0, 1 + ((a + 1) % NA), 1 + a); for (let i = 0; i < NR - 1; i++) for (let a = 0; a < NA; a++) { const p = 1 + i * NA + a, q = 1 + i * NA + ((a + 1) % NA); I.push(p, q, p + NA, q, q + NA, p + NA); }
    const geo = this.own(new BufferGeometry()); geo.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); geo.setIndex(I); geo.computeBoundingSphere();
    this.ice = this.own(this.iceMat(nrm, snowA, snowN)); const m = new Mesh(geo, this.ice); m.name = 'klareis'; m.receiveShadow = true; m.renderOrder = 6; m.frustumCulled = false; this.root.add(m); this.solid(m, 'ice');
    // ---- Klopfer ----
    const k = K.scene.clone(true); this.knock = k; k.traverse((o) => { const q = o as Mesh; if (/collider/.test(o.name)) o.visible = false; else if (q.isMesh) { q.castShadow = q.receiveShadow = true; if (/indicator/.test(o.name)) { this.ind = this.own((q.material as MeshStandardMaterial).clone()); q.material = this.ind; } } });
    k.position.set(KL.x, this.level(KL.x, KL.z), KL.z); k.rotation.y = -0.35; k.visible = !this.packed; this.root.add(k); this.mix = new AnimationMixer(k); for (const c of K.animations) this.acts[c.name] = this.mix.clipAction(c); if (this.acts.switch_on) { this.acts.switch_on.setLoop(LoopOnce, 1); this.acts.switch_on.clampWhenFinished = true; } this.play();
    const col = k.getObjectByName('collider_knocker') as Mesh | undefined; if (col) { this.root.updateMatrixWorld(true); const c = new Mesh(this.own(col.geometry.clone().applyMatrix4(this.root.matrixWorld.clone().invert().multiply(col.matrixWorld)))); c.visible = false; this.root.add(c); this.solid(c, 'metal'); }
    // ---- Ufer: aufgeschobene Schollen, Blöcke, einzelne eingefrorene Brocken ----
    const foot: number[][] = []; const B = new IceMesh(7), r = B.r, yy = (x: number, z: number) => Math.max(this.ground(x, z), this.level(x, z) - 0.05), a0 = Math.atan2(-35 - LAKE.z, 40 - LAKE.x), weg = (x: number, z: number) => (x > KI.x - 14 && x < LA.x && Math.abs(z + 36) < 9) || Math.hypot(x - LA.x, z - LA.z) < 27;
    for (let i = 0; i < 150; i++) { const near = i < 90, a = a0 + (r() - 0.5) * (near ? 0.13 : 0.5), nest = Math.sin(a * 310) + Math.sin(a * 127); if (nest < -0.2 && r() < 0.8) continue; const q = LAKE.r - 7 + r() * r() * 20, x = LAKE.x + Math.cos(a) * q, z = LAKE.z + Math.sin(a) * q; if (weg(x, z) || Math.hypot(x - KL.x, z - KL.z) < 9) continue; const e = 0.35 + (near ? 2.6 : 5) * r() ** 2.8; B.block(x, yy(x, z), z, e, { box: [1, 0.16 + 0.2 * r(), 0.55 + 0.4 * r()], tilt: 0.8, sink: 0.35, fresh: 0.3 + 0.6 * r(), cuts: 4 }); }
    for (const [x, z, e] of [[-34, 26, 3.4], [-37, 22.5, 1.5], [58, 14, 3.6], [62.5, 9.6, 1.8], [53, 11.5, 0.9], [105, 60, 5.5], [-88, 74, 4.2], [31, 128, 3.2], [-20, 140, 1.7], [71, -118, 2.6]]) { B.block(x, yy(x, z), z, e, { sink: 0.4, cuts: 10, fresh: 0.75 }); foot.push([x, z, e]); }
    // Flache Gruppe hinter dem Klopfer: vom Frost gehobene Platten mit Splittern, kein einzelner Klotz
    for (let i = 0; i < 7; i++) { const x = -54 + (r() - 0.5) * 8, z = -65 + (r() - 0.5) * 7, e = 0.7 + 1.1 * r(); B.block(x, yy(x, z), z, e, { box: [1, 0.14 + 0.12 * r(), 0.6 + 0.3 * r()], tilt: 0.5, sink: 0.35, fresh: 0.7, cuts: 5 }); foot.push([x, z, e]); }
    for (let i = 0; i < 16; i++) { const x = -54 + (r() - 0.5) * 13, z = -65 + (r() - 0.5) * 11; B.block(x, yy(x, z), z, 0.12 + 0.2 * r(), { sink: 0.3, cuts: 4, fresh: 0.6 }); }
    for (let i = 0; i < 46; i++) { const a = r() * 6.28, q = 24 + 190 * r(), x = 80 + Math.cos(a) * q, z = -5 + Math.sin(a) * q; if (Math.hypot(x - LAKE.x, z - LAKE.z) < LAKE.r + 5 || weg(x, z)) continue; B.block(x, this.ground(x, z), z, 0.25 + 1.4 * r() ** 4, { sink: 0.35, cuts: 5 }); }
    // Reifkranz am Fuß der Blöcke auf dem See
    if (this.ice) { const v = this.ice.uniforms.uBl.value as Vector4[]; foot.filter((q) => Math.hypot(q[0] - LAKE.x, q[1] - LAKE.z) < LAKE.r + 4).slice(-12).forEach((q, i) => v[i].set(q[0] - CH.x, q[1] - CH.z, q[2], 1)); }
    const bm = new Mesh(this.own(B.geometry()), this.own(iceMaterial(this.T!, { old: [0.46, 0.52, 0.56], fresh: [0.34, 0.52, 0.60], frost: [0.80, 0.74, 0.70], stain: [0.62, 0.50, 0.45], k: [0.25, 0.15, 0.6, 0], glint: 0.8, sss: 1.0, edge: 0.5 }))); bm.name = 'schollen'; bm.castShadow = bm.receiveShadow = true; this.root.add(bm); this.solid(bm, 'ice');
    this.clearRocks(LA.x, LA.z, 28); this.clearRocks(LAKE.x, LAKE.z, LAKE.r);
    // ---- Anker ----
    this.setAnchor('landing', LA.x, LA.z); this.setAnchorAt('klareis', KI.x, this.level(KI.x, KI.z) + 0.1, KI.z); this.setAnchorAt('klopfer', KL.x, this.level(KL.x, KL.z) + 1, KL.z); this.setAnchor('geyser', 400, -300);
  }
  clear() { super.clear(); this.g.pipeline.expMax = 1e9; this.choir = null; this.ice = null; this.mix = null; this.acts = {}; this.knock = null; this.ind = null; }

  private play() { const k = this.acts.knock, w = this.acts.switch_on; if (!k) return; if (this.on) { w?.reset().play(); k.reset(); k.time = 0; k.startAt(this.mix!.time + 0.5).play(); this.kt = -0.5; } else { k.stop(); if (w) w.stop(); } }

  update(dt: number) {
    const g = this.g; if (this.front >= 0) { this.front += dt; if (this.front > 26) this.front = -1; }
    this.mix?.update(dt); this.hit += dt; if (this.on) { const a = this.kt; this.kt += dt; if (this.kt > 0 && Math.floor((this.kt - 0.9) / 1.6) > Math.floor((a - 0.9) / 1.6)) { this.hit = 0; g.events.emit('knock', { pos: this.anchor('klopfer') }); } }
    if (this.packed && this.knock?.visible) { this.packT += dt; if (this.packT > 1.1) this.knock.visible = false; }
  }
  late(dt: number) {
    const g = this.g, C = this.choir, ice = this.ice; if (!C || !ice) return; const L = g.pipeline.refLum, lamp = g.lamps[0].intensity;
    // Wer landet oder am Tag ankommt, soll den Chor nur ahnen; bei gelöschter Lampe gewöhnt sich das Auge
    this.amp = damp(this.amp, g.lamps[0].intensity > 1e-7 ? 0.55 : 1, 0.8, dt); C.light(L * 1.25 * this.amp, L * 9, lamp * 0.6);
    const t = this.front, R = t < 0 ? -1e4 : 7 * t + 11.5 * t * t, W = 5 + R * 0.10; C.setFront(R, Math.max(5, W), t < 0 ? 0 : 1.9 * smoothstep(0, 0.35, t) * (1 - smoothstep(14, 24, t)) * (1 + 0.0012 * Math.max(0, R)));
    const c = this.ctx(C.object, 5, this.mood); C.update(dt, c); C.uniforms.uCam.value.copy(g.view.pos); C.object.worldToLocal(C.uniforms.uCam.value.sub(g.world.camera));
    const u = ice.uniforms; (u.uRot.value as Matrix3).setFromMatrix4(this.root.matrixWorld).transpose(); u.uLum.value = L; u.uHit.value.set(KL.x - CH.x, KL.z - CH.z, this.hit, 1); this.aW = damp(this.aW, this.mood === 'silent' ? 0.25 : 1, 0.6, dt); u.uSoft.value = this.aW;
    // Neptun als Spiegelbild: Richtung, Winkelradius, Leuchtdichte der beleuchteten Scheibe
    const w = g.world, N = BODY.neptune, d = _v.copy(w.bodyPos('neptune')).sub(w.camera), D = d.length(); d.divideScalar(D); const ph = 0.5 - 0.5 * d.dot(U.uSunDir.value), e = (N.geoAlbedo * w.sunE() * ph) / 3.1416, m = Math.max(...N.albedo); u.uNep.value.set(d.x, d.y, d.z, N.R / D); u.uNepCol.value.setRGB((e * N.albedo[0]) / m, (e * N.albedo[1]) / m, (e * N.albedo[2]) / m);
    const E = U.uSunColor.value; this.haze.value.set(E.r * 0.011, E.g * 0.0112, E.b * 0.0135);
    // Nachtbild: die Belichtung hellt das dunkle Eis nicht auf, sonst brennt Neptun aus und die Tiefe wird grau
    g.pipeline.expMax = this.toLocal(g.view.pos, _w).length() < 2500 && g.mode !== 'cruise' ? 0.85 / L : 1e9;
    if (this.ind) this.ind.emissiveIntensity = L * (this.on ? 3 + 9 * Math.exp(-this.hit * 5) : 1.2 * (Math.sin(g.time * 2.6) > 0.9 ? 1 : 0.05));
  }

  /** Klareis: dunkle Tiefe, lange Bruchflächen als Vorhänge im Eis, gestapelte Gasblasen, Neptun als rau gespiegelte Scheibe, Reif, Licht des Chors von unten */
  private iceMat(nrm: Texture, snA: Texture, snN: Texture) {
    for (const t of [nrm, snA, snN]) t.anisotropy = 8; const T = this.T!;
    return new ShaderMaterial({ name: 'klareis', lights: true, uniforms: { ...T.mat.uniforms, ...this.choir!.uniforms, uPlanet: U.uPlanet, uNr: { value: nrm }, uSnA: { value: snA }, uSnN: { value: snN }, uRot: { value: new Matrix3() }, uNep: { value: new Vector4(0, 1, 0, 0.07) }, uNepCol: { value: new Color(0, 0, 0) }, uLum: { value: 1 }, uHit: { value: new Vector4(0, 0, 99, 0) }, uSoft: { value: 1 }, uOff: { value: new Vector3(CH.x, this.choir!.object.position.y, CH.z) }, uLake: { value: new Vector3(LAKE.x - CH.x, LAKE.z - CH.z, LAKE.r) }, uBl: { value: Array.from({ length: 12 }, () => new Vector4(0, 0, 1, 0)) }, uKol: { value: this.colonies }, uHz: this.haze },
      vertexShader: `#include <common>
#include <shadowmap_pars_vertex>
uniform vec4 uPlanet; uniform vec3 uOff; out vec3 vRel; out vec3 vO;
void main(){ vRel=(modelMatrix*vec4(position,1.)).xyz; vO=position-uOff; vec3 NRM=normalize(vRel-uPlanet.xyz); gl_Position=projectionMatrix*viewMatrix*vec4(vRel,1.);
 #if defined(USE_SHADOWMAP) && NUM_DIR_LIGHT_SHADOWS > 0
  for(int i=0;i<NUM_DIR_LIGHT_SHADOWS;i++) vDirectionalShadowCoord[i]=directionalShadowMatrix[i]*vec4(vRel+NRM*directionalLightShadows[i].shadowNormalBias*1.4,1.);
 #endif
}`, fragmentShader: `precision highp sampler2DArray;
#include <common>
#include <packing>
#include <lights_pars_begin>
#include <shadowmap_pars_fragment>
in vec3 vRel; in vec3 vO; uniform sampler2D uNr,uSnA,uSnN; uniform mat3 uRot; uniform vec4 uBl[12],uNep,uHit,uPlanet,uKol[${KOL.length}]; uniform vec3 uNepCol,uLake,uHz; uniform float uLum,uSoft; uniform vec2 uRad;
uniform vec3 uSunDir,uSunColor,uAmbSky,uAmbGround;
${LAMP_GLSL}${NOISE_GLSL}${SURF_GLSL}${FARSH_GLSL}${CSM_SEL}
${CR_NOISE.includes('crFbm') && !CHOIR_GLSL.includes('float crFbm') ? CR_NOISE : ''}${CHOIR_GLSL}
/* Dichte des Chors: nah die gesetzten Kolonien, fern Inseln gleicher Art mit viel dunklem Eis dazwischen */
float dens(vec2 a){ float s=0.; for(int i=0;i<${KOL.length};i++){ vec2 q=(a-uKol[i].xy)/uKol[i].z; s+=uKol[i].w*exp(-dot(q,q)*.9); } float f=smoothstep(.50,.66,crFbm(a*.0092+2.)+.22*(crFbm(a*.05)-.5)); return max(min(s,1.),f*smoothstep(uRad.x*.62,uRad.x,length(a))); }
/* Schar fast senkrechter Bruchflächen, Abstand L, Richtung d. x = Linie an der Oberfläche, y = Vorhang darunter (dort, wo der gebrochene Sehstrahl die Fläche trifft) */
float zick(float x, float s){ float i=floor(x); return mix(crH2(vec2(i,s)),crH2(vec2(i+1.,s)),x-i)-.5; } // geknickt, nicht geschwungen
vec2 bruch(vec2 p, vec2 par, vec2 d, float L, float sd, float dep, float fw){ vec2 g=vec2(-d.y,d.x); float al=dot(p,g), t=dot(p,d)/L+.05*sin(al*.9/L+sd)+(1.7*zick(al*.16,sd)+.55*zick(al*.63,sd+2.)+.10*zick(al*3.1,sd+4.))/L, i=floor(t), h=crH2(vec2(i,sd)), sg=(t-i-.25-.5*h)*L;
 float on=smoothstep(.34,.44,crN2(vec2(al/(L*1.3)+h*37.,i+sd))), w=.003+.012*h*h*crH2(vec2(floor(al*.63),i)), line=on*smoothstep(w+fw,w*.3,abs(sg))*min(1.,w*2.2/fw), k=dot(par,d)+(h-.5)*1.1; k=abs(k)<.03?(k<0.?-.03:.03):k; float z=-sg/k, cur=0.;
 if(z>0.&&z<dep){ float a2=al+dot(par,g)*z, dp=dep*(.20+.80*crN2(vec2(a2*.45,i*3.+sd))), f=.25+1.5*crN2(vec2(a2*1.3+z*2.2,z*1.6+h*20.))*crN2(vec2(a2*.5-z*.6,9.+h*7.)); f+=.6*smoothstep(.75,1.,sin((z+.35*crN2(vec2(a2*.8,h*9.)))*13.)); f*=.35+1.5*crN2(vec2(a2*5.3+z*2.,z*2.6+h*31.))*(.5+crN2(vec2(a2*17.,z*5.+h*13.))); /* Rastlinien und Splitterfasern */ cur=on*smoothstep(dp,dp*.1,z)*exp(-z*.65)*f; } return vec2(line,cur); }
/* Gasblasen: flache Scheiben, beim Zufrieren übereinander gefangen */
float blasen(vec2 p, vec2 par, float dist, float fw){ float m=smoothstep(.55,.70,crFbm(p*.085+20.))*(1.-smoothstep(5.,17.,dist)), s=0.; if(m<=0.) return 0.; for(int k=0;k<5;k++){ float z=.08+.24*float(k)*(1.+.12*float(k)); vec2 q=p+par*z; q+=.9*vec2(crN2(q*.75),crN2(q*.75+9.))+.16*vec2(crN2(q*3.1+3.),crN2(q*3.1+17.)); q=mat2(.83,.56,-.56,.83)*q/.34; vec2 c=floor(q); float id=crH2(c); if(id<.58||crH2(c+float(k)*3.7+1.)<.3) continue; vec2 o=.5+.30*vec2(crH2(c+4.)-.5,crH2(c+8.)-.5); float R=(.07+.17*id*id)*(.55+.8*crH2(c+float(k)*7.)), d=length(q-c-o)*(1.+.12*sin(atan(q.y-c.y-o.y,q.x-c.x-o.x)*3.+id*40.)), e=.03+fw*3.; s=max(s,(.34*smoothstep(R+e,R-.12,d)+.34*smoothstep(e+.018,0.,abs(d-R+.02)))*exp(-z*.75)); } return s*m; }
void main(){ vec3 V=normalize(-vRel), up=normalize(vRel-uPlanet.xyz); float dist=length(vRel); vec2 xz=vO.xz; vec3 Vl=uRot*V, Sl=uRot*uSunDir; // lokale Achsen: y = oben
 float cosV=max(Vl.y,.0015); vec3 Rf=refract(-Vl,vec3(0.,1.,0.),1./1.31); vec2 par=Rf.xz/max(.2,-Rf.y); float fw=max(length(dFdx(xz)),length(dFdy(xz))), fq=sqrt(length(dFdx(xz))*length(dFdy(xz)))+1e-4;
 // Oberfläche: fast poliert, lange flache Wellen
 vec3 n1=texture(uNr,xz/6.).xyz*2.-1., n2=texture(uNr,xz.yx/31.+.3).xyz*2.-1.; float nf=exp(-dist*.02); vec2 nn=n1.xy*.075*nf+n2.xy*(.035+.04*nf)*exp(-dist*.0012);
 // Schneerand am Ufer, wenige verwehte Reifinseln
 float shore=length(xz-uLake.xy)-uLake.z, sn=crFbm(xz*.11+7.)-.5, fr=crFrost(xz), rim=smoothstep(-11.,1.,shore+sn*26.); float grain=crFbm(xz*2.3); fr=max(fr,smoothstep(.35,.62,rim+(grain-.5)*.6)); float hauch=smoothstep(.46,.70,crFbm(xz*vec2(.05,.12)+20.))*(.35+.65*crFbm(xz*vec2(1.1,3.)+3.))*.04;
 for(int i=0;i<12;i++) if(uBl[i].w>0.){ vec2 q=xz-uBl[i].xy; q.x*=q.x>0.?.5:1.; fr=max(fr,smoothstep(1.5,.7,length(q)/uBl[i].z+(grain-.5)*.9)); } // Schnee am Fuß der Blöcke, im Windschatten länger
 vec3 sA=texture(uSnA,xz/4.3).rgb, sN=texture(uSnN,xz/4.3).xyz*2.-1.; fr=clamp(fr,0.,1.);
 // Brüche in drei Größen, Blasen
 vec2 da=normalize(vec2(.82,.57)), db=normalize(vec2(-.35,.94)), dc=normalize(vec2(.98,-.20)); vec2 ba=bruch(xz,par,da,29.,1.,1.3,fq)*exp(-dist*.012), bb=bruch(xz,par,db,64.,5.,2.4,fq)*exp(-dist*.004), bc=bruch(xz,par,dc,150.,9.,3.6,fq);
 float la=.25+.95*abs(dot(da,Sl.xz)), lb=.25+.95*abs(dot(db,Sl.xz)), lc=.25+.95*abs(dot(dc,Sl.xz)), line=ba.x*.6+bb.x+bc.x, cur=ba.y*.55+bb.y*.8+bc.y, lit=ba.y*.55*la+bb.y*.8*lb+bc.y*lc+line*.75, bub=blasen(xz,par,dist,fq);
 float veil=smoothstep(.40,.78,crFbm((xz+par*1.6)*.06+1.7)); vec3 deep=mix(vec3(.0010,.0026,.0040),vec3(.0032,.0085,.0125),veil), alb=deep+vec3(.60,.62,.62)*hauch;
 vec3 sc=sA*vec3(1.62,1.40,1.28); alb=mix(alb,min(sc,.86)*(.82+.34*grain),fr);
 vec3 Nl=normalize(vec3(nn.x,1.,nn.y)); vec2 fn=sN.xy*.9*nf; Nl=normalize(mix(Nl,vec3(fn.x,1.,fn.y),fr)); float edge=fr*(1.-fr)*4.; vec3 N=normalize(transpose(uRot)*Nl);
 float sh=dot(up,uSunDir)>-.05?sunCsm():0.; if(sh>0.) sh*=farShadow(vRel+up*2.,up,0.); sh*=smoothstep(-.02,.012,dot(up,uSunDir)); vec4 M=vec4(0.,mix(.14,.85,fr),0.,mix(.75,.5,fr));
 vec3 col=surfBRDF(alb,N,V,uSunDir,M)*uSunColor*sh + alb*RECIPROCAL_PI*(uAmbSky*skyVis(N,up)+uAmbGround*.08); float clr=1.-fr;
 // Brüche und Blasen stehen im Eis: flaches Sonnenlicht trifft sie voll, tiefer wird es blau
 vec3 inE=uSunColor*mix(sh,1.,.72)*.8*smoothstep(-.02,.012,dot(up,uSunDir))+uAmbSky*.7; /* im klaren Eis streut das Licht von allen Seiten in den Schatten */ col+=clr*inE*RECIPROCAL_PI*(vec3(.50,.68,.78)*lit*1.05+vec3(.55,.66,.70)*bub*.30+vec3(.0020,.0062,.0095)*(.35+veil));
 // ---- Spiegelung ----
 float F=.018+.982*pow(1.-clamp(dot(N,V),0.,1.),5.); F*=1.-.95*fr; F=min(F,.88)*(1.-6.*hauch); vec3 Rl=reflect(-Vl,Nl); Rl.y=abs(Rl.y); Rl=normalize(Rl);
 { // Neptun: die Rauheit verwischt den Spiegelstrahl in der Höhe weit, quer dazu kaum (flacher Blick): gelängte, weiche Scheibe
  vec3 Q=uRot*uNep.xyz; float eN=asin(clamp(Q.y,-1.,1.)), el=asin(clamp(Rl.y,0.,1.)), dz=atan(Rl.x*Q.z-Rl.z*Q.x,dot(Rl.xz,Q.xz))*cos(eN), r=uNep.w, jt=h12(gl_FragCoord.xy)-.5, se=.050+.02*crN2(xz*.7), sa=se*max(sin(max(el,eN)),.10)+.016, cv=0., ws=0.;
  // Wellen und matte Stellen zerreißen das Bild in Querstreifen, zum Betrachter hin läuft es aus
  float ld=log(max(dist,.5)), azq=dz/r, str=crN2(vec2(ld*26.+azq*.5,azq*1.3+4.))*.6+crN2(vec2(ld*71.,azq*2.6+9.))*.4, mt=crFbm(xz*vec2(.35,.22)+31.); dz+=r*(1.1*(crN2(vec2(ld*11.,2.))-.5)+.8*(crN2(vec2(ld*37.,7.))-.5)); float aus=smoothstep(eN+r*1.25,eN-r*.7,el);
  for(int i=-4;i<=4;i++){ float x=(float(i)+jt)*.6, w=exp(-x*x*.5), y=(el+x*se-eN)/r, hw=y*y<1.?sqrt(1.-y*y)*r:0.; cv+=w*smoothstep(-sa,sa,hw-abs(dz))*smoothstep(1.12,.88,abs(y)); ws+=w; } cv/=ws; col+=F*uNepCol*cv*mix(1.,smoothstep(.22,.72,str)*1.35,.8)*(.35+1.1*smoothstep(.62,.38,mt))*mix(.25,1.,aus); 
  // Dunst über dem Horizont spiegelt sich als schmaler Saum
  col+=F*uHz*exp(-el*13.)*(.55+.45*dot(normalize(Rl.xz),normalize(Sl.xz))); }
 { vec3 H=normalize(uSunDir+V); float nh=max(dot(N,H),0.), a2=pow(.14,4.), D=a2/(3.14159*pow(nh*nh*(a2-1.)+1.,2.)); float Fh=.018+.982*pow(1.-max(dot(H,V),0.),5.); col+=uSunColor*sh*min(D*.25/max(cosV,.05)*Fh,30.)*max(dot(up,uSunDir),0.)*(1.-.95*fr); }
 for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vRel,L); if(E.r+E.g+E.b>0.){ vec4 Ml=M; Ml.z=.9*clr; Ml.y=mix(.22,.85,fr); col+=surfBRDF(alb+clr*(vec3(.006,.013,.017)+.30*vec3(.6,.72,.78)*(cur+line*.6+bub*.7)),N,V,L,Ml)*E; } }
 // ---- Licht des Chors ----
 vec2 pa=xz+par*1.7; float d=length(xz), wv=crWave(pa,0.), dn=dens(pa); vec3 tone=crTone(.40+.35*dn); float glow=(.012+wv)*uGlow*uInt, bahn; { // Front: heller Kamm, dahinter glimmt das ganze Eis nach
  float q=length(xz-uOrigin)-uFront.x+uFront.y*1.2*(crFbm(xz*.021)-.5), x=q/(uFront.y*.38); glow+=uFront.z*exp(-x*x)*uGlow*uInt*1.2; bahn=uFront.z*uInt*uGlow*(exp(-x*x)+(q<0.?.22*exp(q/(uFront.y*2.6)):0.)); }
 // weich im Eis verteilt; Brüche und Blasen fangen es ein, Reif darüber leuchtet milchig
 vec3 em=tone*glow*((.007+.12*dn*dn)*(.6+.6*veil)*clr+(cur*.32+line*.30+bub*.30)*(.10+.90*dn)*clr+(.035+.08*edge)*(.15+dn)*fr*(.6+.6*grain));
 em+=mix(vec3(.30,.74,.80),vec3(.95,.86,.66),smoothstep(.35,1.5,bahn/max(uFront.z*uInt*uGlow,1e-9)))*bahn*(.055+.05*veil+.22*dn+.35*(line+cur))*(1.-.6*fr);
 // jenseits der einzelnen Rosetten: gleich große Zellen, flach gesehen als Schimmer
 float ff=smoothstep(uRad.x*.66,uRad.x*.98,d); if(ff>0.&&dn>.004){ float wl=crWave(pa,.05); vec2 q=pa/2.7+.7*vec2(crN2(pa*.23),crN2(pa*.23+7.)); float cn=crH2(floor(q)), sm=clamp(fw/2.7*1.6,0.,1.); vec2 jo=.5+.3*vec2(crH2(floor(q)+5.)-.5,crH2(floor(q)+9.)-.5), e=fract(q)-jo; float ray=.5+.5*sin(atan(e.y,e.x)*7.+cn*40.); float cel=mix(exp(-dot(e,e)*(9.+10.*ray))*smoothstep(.30,1.,cn)*3.2,.52,smoothstep(.10,.55,sm)); em+=crTone(.45+.4*cn)*.34*uInt*uGlow*cel*dn*dn*(.016+wl)*ff*(1.-.82*fr); }
 // Schlag des Klopfers: Ring, der ausläuft
 { float r=length(xz-uHit.xy), x=r-uHit.z*24.; em+=vec3(.42,.78,.82)*uInt*uHit.w*.5*exp(-x*x*.35)*exp(-uHit.z*1.5)*(.05+cur+line*.6+bub+fr*.25); }
 col+=em*uSoft*(1.-.7*F); 
 // Dunstschleier in der Ferne
 col+=uHz*(1.-exp(-dist/9000.)); gl_FragColor=vec4(col,1.); }` });
  }
  private haze = { value: new Vector3() };
}
const _v = new Vector3(), _w = new Vector3();
