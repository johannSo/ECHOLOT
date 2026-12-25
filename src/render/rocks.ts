import { LinearFilter, LinearMipmapLinearFilter, NoColorSpace, OrthographicCamera, PlaneGeometry, RepeatWrapping, Scene, SRGBColorSpace, type Texture, WebGLRenderer, WebGLRenderTarget, BufferAttribute, DataTexture, DoubleSide, FloatType, FrontSide, InstancedBufferAttribute, InstancedBufferGeometry, Mesh, MeshStandardMaterial, NearestFilter, Object3D, Quaternion, RGBAFormat, ShaderMaterial, UniformsLib, UniformsUtils, Vector3, Vector4 } from 'three';
import type { Game, GameSystem } from '../core/game';
import { cubeDir, dirToCube, ROCK_CLASSES, ROCK_STRIDE } from '../world/height';
import { CSM_SEL, FARSH_GLSL, SURF_GLSL } from './terrain';
import { LAMP_GLSL, NOISE_GLSL, U } from './shared';
import { CASTER } from './csm'; import { tier } from './quality';

/** Geröll um die Kamera: deterministische Zellen je Größenklasse (Höhen im Worker), drei LOD-Netze mit je einem Draw Call.
 *  Alle Steinvarianten liegen in einer Vertextextur; gl_VertexID + Variante wählt den Punkt. */
export interface RockHit { pos: Vector3; r: number; top: number }
interface Cell { key: string; cls: number; o: Vector3; n: number; data: Float64Array | null; used: number; pending: boolean; /** Mitte und Halbmesser der Steine; rel = Lage gegen c samt Einsinken, Größe, Drehung (7+1 je Stein) */ c: Vector3; r: number; rel: Float32Array | null; /** darf gezeigt werden: das Gelände darunter steht in seiner endgültigen Stufe */ ok: boolean }
/** ein Zeichenaufruf: Netz lod für das Bild (k = −1) oder nur für den Schatten in Kaskade k */
interface Lod { mesh: Mesh; geo: InstancedBufferGeometry; a: Float32Array; b: Float32Array; c: Float32Array; n: number; max: number; k: number }
const VERT = (shadow: boolean) => /* glsl */ `
${shadow ? '' : '#include <common>\n#include <shadowmap_pars_vertex>'}
precision highp sampler2D;
in vec4 aA; in vec4 aB; in vec4 aC; uniform sampler2D uVtx; uniform int uTris; uniform vec3 uShift; uniform vec4 uPlanet;
${shadow ? '' : 'out vec3 vRel; out vec3 vN; out vec2 vUv; out vec3 vUp; out float vY; flat out vec4 vI; out vec3 vG;'}
vec3 qrot(vec4 q,vec3 v){ return v+2.*cross(q.xyz,cross(q.xyz,v)+q.w*v); }
void main(){ int id=int(aC.x+.5)*uTris*3+gl_VertexID; ivec2 t=ivec2((id*2)%1024,(id*2)/1024); vec4 p=texelFetch(uVtx,t,0), n=texelFetch(uVtx,t+ivec2(1,0),0);
 vec3 c=aA.xyz+uShift; float f=1.-smoothstep(.78,1.,length(c)/aC.w); vec3 up=normalize(c-uPlanet.xyz); vec3 rel=c+qrot(aB,p.xyz)*aA.w*f-up*((1.-f)*aA.w*.12+min(max(length(c)-60.,0.)*.0014,aA.w*.5)); // ferne Geländestufen sind gröber: Steine etwas tiefer setzen, sonst schweben sie am Horizont
 ${shadow ? '' : 'vRel=rel; vN=qrot(aB,n.xyz); vUv=vec2(p.w,n.w); vUp=up; vY=p.y; vI=vec4(aC.xyz,aA.w); vG=qrot(aB,vec3(0.,1.,0.));'}
 gl_Position=projectionMatrix*viewMatrix*vec4(rel,1.);
 ${shadow ? '' : `
 #if defined(USE_SHADOWMAP) && NUM_DIR_LIGHT_SHADOWS > 0
  for(int i=0;i<NUM_DIR_LIGHT_SHADOWS;i++) vDirectionalShadowCoord[i]=directionalShadowMatrix[i]*vec4(rel+normalize(vN)*directionalLightShadows[i].shadowNormalBias,1.);
 #endif`}
}`;
const FRAG = /* glsl */ `
precision highp sampler2DArray;
${'#include <common>'}
${'#include <packing>'}
${'#include <lights_pars_begin>'}
${'#include <shadowmap_pars_fragment>'}
in vec3 vRel; in vec3 vN; in vec2 vUv; in vec3 vUp; in float vY; flat in vec4 vI; in vec3 vG;
uniform sampler2D uCol,uOrm,uNor,uMap; uniform float uMapV,uMapGain,uMean,uFlat; uniform vec4 uTint,uL1,uL2,uR,uPlanet; uniform vec3 uCast,uBright,uDark,uSunDir,uSunColor,uAmbSky,uAmbGround;
${LAMP_GLSL}${NOISE_GLSL}${SURF_GLSL}${FARSH_GLSL}${CSM_SEL}
void main(){ vec3 V=normalize(-vRel), up=normalize(vUp), N=normalize(vN); if(!gl_FrontFacing) N=-N; float dist=length(vRel);
 vec3 fd=normalize(cross(dFdx(vRel),dFdy(vRel))); if(dot(fd,V)<0.) fd=-fd; N=normalize(mix(N,fd,uFlat));
 vec3 t; vec4 orm=vec4(1.,.95,0.,1.);
 if(uFlat<.1){ t=texture(uCol,vUv).rgb; orm=texture(uOrm,vUv); vec3 m=texture(uNor,vUv).xyz*2.-1.; vec3 q0=dFdx(vRel),q1=dFdy(vRel); vec2 s0=dFdx(vUv),s1=dFdy(vUv); vec3 q1p=cross(q1,N),q0p=cross(N,q0); vec3 T=q1p*s0.x+q0p*s1.x,B=q1p*s0.y+q0p*s1.y; float d=max(dot(T,T),dot(B,B)); if(d>0.){ d=inversesqrt(d); N=normalize(T*m.x*d+B*m.y*d+N*max(m.z,.2)); } }
 else t=vec3(uMean)*(.75+.5*h12(vI.xz*91.7));
 vec2 uv=vec2(atan(-up.z,up.x)/6.28318530718+.5,uMapV*asin(clamp(up.y,-1.,1.))/3.14159265359+.5); vec3 g=textureLod(uMap,uv,0.).rgb*uMapGain; g=mix(g,uTint.rgb,uTint.a*smoothstep(6000.,60.,dist))*kanal(clamp(vI.y,-1.,1.),uBright,uDark);
 float gl=dot(g,vec3(.3333)), tl=dot(t,vec3(.3333))/uMean; vec3 alb=mix(t*uR.z,g*tl*uR.z,uR.x)*(.82+.36*vI.z);
 // Staubauflage oben, Staubkeil am Fuß
 float n2=vn2(vUv*46.+vI.z*37.), du=uR.y*smoothstep(.55,.95,dot(N,up)+(n2-.5)*.5), ft=smoothstep(.17,.02,vY+(n2-.5)*.10); alb=mix(alb,g,clamp(max(du*.75,ft),0.,1.)); N=normalize(mix(N,up,ft*.55)); alb*=uCast;
 float sh=sunCsm()*mix(1.,smoothstep(-.12,.12,dot(normalize(vN),uSunDir)),smoothstep(.4,.1,vY)); if(sh>0.) sh*=farShadow(vRel,up,0.); sh*=smoothstep(-.09,0.,dot(up,uSunDir)+.045);
 vec4 M=vec4(uL1.x*.75,clamp(uL1.y*orm.g,.12,1.),uL1.z*(1.-du),uL2.z*.7); float ao=orm.r*mix(.45,1.,smoothstep(0.,.32,vY));
 vec3 col=surfBRDF(alb,N,V,uSunDir,M)*uSunColor*sh; float hs=skyVis(N,up); col+=alb*RECIPROCAL_PI*(uAmbSky*hs+uAmbGround*(.09+.4*(1.-dot(N,up))))*ao*(1.+M.w*vec3(-.05,-.02,.17));
 for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vRel,L); if(E.r+E.g+E.b>0.) col+=surfBRDF(alb,N,V,L,M)*E; }
 gl_FragColor=vec4(col,1.); }`;

export class Rocks implements GameSystem {
  name = 'rocks'; /** sichtbare Instanzen, offene Zellen */ count = 0; pending = 0; enabled = true; /** Kreise ohne Streugeröll (Schauplätze); danach refresh() */ readonly exclude = new Set<{ c: Vector3; r: number }>(); refresh() { this.dirty = true; }
  /** Zelle z Stein o liegt in einem freigehaltenen Kreis */ private out(d: Float64Array, o: number) { for (const q of this.exclude) { const x = d[o] - q.c.x, y = d[o + 1] - q.c.y, w = d[o + 2] - q.c.z, r = q.r + d[o + 3] * 0.4; if (x * x + y * y + w * w < r * r) return true; } return false; }
  private cells = new Map<string, Cell>(); private lods: Lod[] = []; private tex: WebGLRenderTarget[] = []; private vtx: DataTexture[] = []; private body = ''; private loadId = 0; private anchor = new Vector3(1e99, 0, 0); private dirty = false; private waiting = false; private look = new Vector3(); private lookFov = 0; private ext = [0, 0, 0]; private lastScan = new Vector3(1e99, 0, 0); private frame = 0; private levels: number[] = []; private variants = 8; private group = new Object3D(); private shift = { value: new Vector3() }; private seed = 1;
  constructor(private g: Game) { g.scene.add(this.group); g.events.on('surface', (id: string) => void this.load(id)); }
  onRef() { this.clear(); }
  private clear() { this.loadId++; for (const l of this.lods) { this.group.remove(l.mesh); l.geo.dispose(); const m = l.mesh.material as ShaderMaterial; m.dispose(); } for (const t of this.vtx) t.dispose(); this.vtx = []; for (const t of this.tex) t.dispose(); this.tex = []; this.lods = []; this.cells.clear(); this.body = ''; this.count = this.pending = 0; }
  private async load(id: string) {
    this.clear(); const T = this.g.terrain, my = this.loadId; if (!T || !T.look.rocks) return; const cfg = T.look.rocks; let gl; try { gl = await this.g.assets.model(cfg.glb); } catch (e) { console.warn('Geröll', cfg.glb, e); return; } if (my !== this.loadId || this.g.terrain !== T) return;
    const hi: Mesh[] = [], lo: Mesh[] = []; gl.scene.updateMatrixWorld(true); gl.scene.traverse((o) => { const m = o as Mesh; if (m.isMesh) (/lod1/.test(m.name) || /lod1/.test(m.parent?.name ?? '') ? lo : hi).push(m); }); if (!hi.length) return; const L1 = lo.length === hi.length ? lo : hi; this.variants = hi.length; const M = hi[0].material as MeshStandardMaterial, q = this.g.settings.quality, big = q === 'niedrig' ? 0.5 : 1;
    const mean = await meanLum(M.map?.image).catch(() => 0.15); if (my !== this.loadId || this.g.terrain !== T) return; this.tex = [fillAtlas(this.g.renderer, M.map!, new Vector4(mean, mean, mean, 1)), fillAtlas(this.g.renderer, (M.roughnessMap ?? M.aoMap)!, new Vector4(1, 0.95, 0, 0)), fillAtlas(this.g.renderer, M.normalMap!, new Vector4(0.5, 0.5, 1, 0))]; const R = [soup(hi), soup(L1), ico(L1)];
    this.vtx = R.map((s) => s.tex); const tu = T.mat.uniforms, mk = (i: number, k: number, max: number, mat: ShaderMaterial) => {
      const s = R[i], geo = new InstancedBufferGeometry(), at = (n: string) => { const a = new InstancedBufferAttribute(new Float32Array(max * 4), 4); a.setUsage(35048); geo.setAttribute(n, a); return a.array as Float32Array; }, a = at('aA'), b = at('aB'), c = at('aC'); geo.setDrawRange(0, s.tris * 3); geo.instanceCount = 0;
      const mesh = new Mesh(geo, mat); mesh.frustumCulled = false; mesh.renderOrder = 4; mesh.visible = false; if (k < 0) { mesh.receiveShadow = true; mesh.name = 'rocks_lod' + i; } else { mesh.castShadow = true; mesh.customDepthMaterial = mat; mesh.layers.set(CASTER + k); mesh.name = 'rocks_schatten' + i; } this.group.add(mesh); const lod: Lod = { mesh, geo, a, b, c, n: 0, max, k }; this.lods.push(lod); return lod; };
    const own = R.map((s) => ({ uVtx: { value: s.tex }, uTris: { value: s.tris }, uShift: this.shift, uPlanet: U.uPlanet })), max = [48, 520, 8000].map((m) => Math.round(m * big));
    this.view = R.map((_, i) => mk(i, -1, max[i], new ShaderMaterial({ vertexShader: VERT(false), fragmentShader: FRAG, lights: true, side: FrontSide, uniforms: { ...UniformsUtils.clone(UniformsLib.lights), ...U, ...T.farU, ...own[i], uCol: { value: this.tex[0].texture }, uOrm: { value: this.tex[1].texture }, uNor: { value: this.tex[2].texture }, uMean: { value: mean }, uFlat: { value: i === 2 ? 0.55 : 0 }, uR: { value: new Vector4(cfg.tint, cfg.dust, cfg.gain, 0) }, uMap: tu.uMap, uMapV: tu.uMapV, uMapGain: tu.uMapGain, uTint: tu.uTint, uL1: tu.uL1, uL2: tu.uL2, uBright: tu.uBright, uDark: tu.uDark, uCast: tu.uCast } })));
    const dm = own.map((u) => new ShaderMaterial({ vertexShader: VERT(true), fragmentShader: 'void main(){ gl_FragColor=vec4(1.); }', uniforms: u, side: DoubleSide })); this.cast = [0, 1, 2].map((k) => [0, 1, 2].map((i) => (k > 0 && i === 0 ? null : mk(i, k, [max[0], max[1], [2400, 5000, 2400][k]][i], dm[i]))));
    const face = (T.R * Math.PI) / 2; this.levels = ROCK_CLASSES.map((c) => Math.max(1, Math.round(Math.log2(face / c.cell)))); let h = 17; for (const ch of id) h = (h * 31 + ch.charCodeAt(0)) | 0; this.seed = h; this.body = id; this.lastScan.set(1e99, 0, 0);
  }
  late(_dt: number) {
    const g = this.g, T = g.terrain, C = g.world.camera; { // Bildton des Bodens, klingt mit der Höhe aus
      const h = T && g.mode !== 'dive' && g.surfaceId === g.world.ref.id ? (C.length() - T.R) / T.R : 9, w = h < 0.4 ? 1 : h > 2.5 ? 0 : (2.5 - h) / 2.1, t = T?.look.tone; g.pipeline.sceneGain = 1 + ((t?.[0] ?? 1) - 1) * w; g.pipeline.contrast = 1.09 + ((t?.[1] ?? 1.09) - 1.09) * w; g.pipeline.keepGrain = 0.45 * w; }
    const on = this.enabled && !!T && !!this.lods.length && this.body === g.world.ref.id && g.surfaceReady && C.length() - T.R < 25000 && g.mode !== 'dive'; this.group.visible = on; if (!on) return; this.frame++;
    const alt = T.altitude(C); if (this.pending > 0 || this.lastScan.distanceToSquared(C) > 4) this.scan(T, C, alt); if (this.waiting && this.frame % 6 === 0) this.dirty = true;
    // neu auswählen bei Ortswechsel, Blickschwenk (Auswahl reicht 10° über den Bildrand) und neuen Kaskadengrößen
    const mv = this.anchor.distanceTo(C), v = g.view, x = g.shadows.extents; g.camera.getWorldDirection(_f); if (this.dirty || mv > Math.max(0.4, Math.min(20, alt * 0.03)) || _f.dot(this.look) < 0.9903 || Math.abs(v.fov - this.lookFov) > 2 || x[0] !== this.ext[0]) this.rebuild(C, alt); this.shift.value.copy(this.anchor).sub(C);
  }
  /** benötigte Zellen bestimmen und nachfordern */
  private scan(T: any, C: Vector3, alt: number) {
    this.lastScan.copy(C); const up = _u.copy(C).normalize(), e = _e.set(up.z, 0, -up.x).normalize(), n = _n.crossVectors(up, e), cfg = T.look.rocks; let open = 0;
    for (let k = 0; k < 4; k++) { const c = ROCK_CLASSES[k], lv = this.levels[k], N = 1 << lv, m = (T.R * Math.PI) / 2 / N; const cr = c.range * this.q.rocks; if (alt > cr) continue; const r = Math.sqrt(cr * cr - alt * alt) + m * 0.7, s = Math.ceil(r / (m * 0.7));
      for (let i = -s; i <= s; i++) for (let j = -s; j <= s; j++) { const a = i * m * 0.7, b = j * m * 0.7; if (a * a + b * b > r * r) continue; _d.copy(up).addScaledVector(e, a / T.R).addScaledVector(n, b / T.R).normalize(); const q = dirToCube(_d.x, _d.y, _d.z), ix = Math.min(N - 1, Math.floor(((q.u + 1) / 2) * N)), iy = Math.min(N - 1, Math.floor(((q.v + 1) / 2) * N)), id = ((q.f * 4 + k) * 4294967296 + ((ix * 2097152) % 4294967296)) + iy, key = id + '/' + ix; let z = this.cells.get(key);
        if (!z) { cubeDir(q.f, -1 + ((ix + 0.5) * 2) / N, -1 + ((iy + 0.5) * 2) / N, _c3); z = { key, cls: k, o: new Vector3(_c3[0], _c3[1], _c3[2]).multiplyScalar(T.R), n: 0, data: null, used: 0, pending: false, c: new Vector3(), r: 0, rel: null, ok: false }; this.cells.set(key, z); }
        if (z.used < this.frame - 600) z.ok = false;
        z.used = this.frame; if (!z.data && !z.pending) { const cell = z, my = this.loadId; if (T.requestRocks({ key, f: q.f, level: lv, ix, iy, cls: k, k: cfg.k, exp: cfg.exp, clump: cfg.clump, variants: this.variants, seed: this.seed }, (d: Float64Array) => { if (my !== this.loadId) return; cell.data = d; cell.n = d.length / ROCK_STRIDE; cell.pending = false; bake(cell); this.dirty = true; })) z.pending = true; }
        if (!z.data) open++; } }
    this.pending = open; if (this.cells.size > 500) for (const [k, z] of this.cells) if (z.used < this.frame - 200) this.cells.delete(k);
  }
  /** Stufe der Qualität; gilt ab der nächsten Auswahl */ private get q() { return tier(this.g.settings); }
  private view: Lod[] = []; private cast: (Lod | null)[][] = [];
  private rebuild(C: Vector3, alt: number) {
    const g = this.g, T = g.terrain!, v = g.view, tan = Math.tan((v.fov * Math.PI) / 360), px = g.pipeline.h / (2 * tan), L = this.view, F = this.look.copy(_f), S = g.shadows, cs = S.cascades; this.dirty = this.waiting = false; this.anchor.copy(C); this.lookFov = v.fov; for (let k = 0; k < 3; k++) this.ext[k] = S.size(k); for (const l of this.lods) l.n = 0;
    const Q = this.q; // Bildkegel: halbe Bilddiagonale + 10°
    const A = Math.min(1.5, Math.atan(tan * Math.hypot(1, g.camera.aspect)) + 0.175), cA = Math.cos(A), sA = Math.sin(A); for (let k = 0; k < 3; k++) { if (v.focusOn) _k[k].copy(v.focus).sub(C); else _k[k].copy(F).multiplyScalar(S.size(k) * 0.55); }
    const Z = U.uSunDir.value, mg = [0, 1, 2].map((k) => S.size(k) * 1.42 + (v.focusOn ? 0 : S.size(k) * 0.08) + 1);
    for (let cls = 3; cls >= 0; cls--) { const R = ROCK_CLASSES[cls].range * Q.rocks; if (alt > R) continue;
      for (const z of this.cells.values()) { if (z.cls !== cls || !z.rel || !z.n) continue; if (!z.ok) { if (T.settled(z.c, z.r)) z.ok = true; else { this.waiting = true; continue; } }
        const ox = z.c.x - C.x, oy = z.c.y - C.y, oz = z.c.z - C.z, od = Math.sqrt(ox * ox + oy * oy + oz * oz); if (od - z.r > R) continue; const e = z.rel, d = z.data!, al = ox * F.x + oy * F.y + oz * F.z, seen = al * sA - Math.sqrt(Math.max(0, od * od - al * al)) * cA > -z.r; let sh = 0; for (let k = Math.min(cls, 2); k >= 0; k--) { const x = ox - _k[k].x, y = oy - _k[k].y, w = oz - _k[k].z, u = x * Z.x + y * Z.y + w * Z.z; if (x * x + y * y + w * w - u * u < (mg[k] + z.r) ** 2) sh |= 1 << k; } if (!seen && !sh) continue;
        for (let i = 0, o = 0; i < z.n; i++, o += 8) { const x = ox + e[o], y = oy + e[o + 1], w = oz + e[o + 2], r2 = x * x + y * y + w * w; if (r2 > R * R) continue; const r = Math.sqrt(r2), D = e[o + 3], p = (D / r) * px; if (p < Q.rockMin || (this.exclude.size && this.out(d, i * ROCK_STRIDE))) continue; const q = i * ROCK_STRIDE; let k = p > Q.rockHi ? 0 : p > Q.rockLo ? 1 : 2;
          if (seen) { const a = x * F.x + y * F.y + w * F.z; if (a * sA - Math.sqrt(Math.max(0, r2 - a * a)) * cA > -D) { let j = k; while (j < 2 && L[j].n >= L[j].max) j++; put(L[j], x, y, w, e, o, d, q, R); } }
          // Schatten: nur in Kaskaden, deren Texel den Stein auflösen; fern genügt das grobe Netz
          for (let c = 0; c < 3; c++) if (sh & (1 << c) && D > cs[c].texel * 1.6) { const X = x - _k[c].x, Y = y - _k[c].y, W = w - _k[c].z, u = X * Z.x + Y * Z.y + W * Z.z, m = mg[c] + D; if (X * X + Y * Y + W * W - u * u > m * m) continue; let j = c === 0 ? k : D > cs[c].texel * 14 && k < 2 ? 1 : 2; let l = this.cast[c][j]!; while (j < 2 && l.n >= l.max) l = this.cast[c][++j]!; put(l, x, y, w, e, o, d, q, R); } } } }
    this.count = 0; for (const l of this.lods) { l.geo.instanceCount = l.n; l.mesh.visible = l.n > 0; if (l.k < 0) this.count += l.n; if (l.n) for (const n of ATT) { const a = l.geo.getAttribute(n) as InstancedBufferAttribute; a.clearUpdateRanges(); a.addUpdateRange(0, l.n * 4); a.needsUpdate = true; } }
  }
  /** Steine ab 0,3 m Durchmesser im Umkreis r um p (wahr), nächster zuerst: Mittelpunkt, Kollisionsradius, Höhe der Oberkante über dem Boden. Ergebnis wird wiederverwendet. */
  nearest(p: Vector3, r: number): RockHit[] {
    const out = this.hits; out.length = 0; let k = 0; _d.copy(p).setLength(this.g.world.ref.R); for (const z of this.cells.values()) { if (!z.data || z.cls < 1) continue; const reach = r + ROCK_CLASSES[z.cls].cell * 1.3; if (z.o.distanceToSquared(_d) > reach * reach) continue; const d = z.data;
      for (let i = 0, o = 0; i < z.n; i++, o += ROCK_STRIDE) { const D = d[o + 3]; if (D < 0.3 || (this.exclude.size && this.out(d, o))) continue; const x = d[o] - p.x, y = d[o + 1] - p.y, w = d[o + 2] - p.z, q = r + D * 0.5; if (x * x + y * y + w * w > q * q) continue; const h = (this.pool[k] ??= { pos: new Vector3(), r: 0, top: 0 }); k++; const s = D * (0.06 + 0.2 * d[o + 9]), l = Math.hypot(d[o], d[o + 1], d[o + 2]), up = (D * 0.33 - s) / l; h.pos.set(d[o] * (1 + up), d[o + 1] * (1 + up), d[o + 2] * (1 + up)); h.r = D * 0.42; h.top = D * 0.62 - s; out.push(h); } }
    return out.sort((a, b) => a.pos.distanceToSquared(p) - b.pos.distanceToSquared(p));
  }
  /** Figur (Radius rad) seitlich aus Blöcken schieben, die höher als eine Stufe sind; v gleitet an ihnen ab */
  push(p: Vector3, v: Vector3, up: Vector3, rad = 0.3) {
    if (!this.group.visible) return; for (const h of this.nearest(p, rad)) { if (h.top < 0.38) continue; _v.copy(p).sub(h.pos); const y = _v.dot(up); if (y > h.top * 0.55) continue; _v.addScaledVector(up, -y); const d = _v.length(), q = h.r * 0.92 + rad; if (d >= q || d < 1e-4) continue; _v.divideScalar(d); p.addScaledVector(_v, q - d); const n = v.dot(_v); if (n < 0) v.addScaledVector(_v, -n); }
  }
  private hits: RockHit[] = []; private pool: RockHit[] = [];
}
const ATT = ['aA', 'aB', 'aC'], _f = new Vector3(), _k = [new Vector3(), new Vector3(), new Vector3()];
function put(l: Lod, x: number, y: number, z: number, e: Float32Array, o: number, d: Float64Array, s: number, R: number) { if (l.n >= l.max) return; const q = l.n++ * 4, { a, b, c } = l; a[q] = x; a[q + 1] = y; a[q + 2] = z; a[q + 3] = e[o + 3]; b[q] = e[o + 4]; b[q + 1] = e[o + 5]; b[q + 2] = e[o + 6]; b[q + 3] = e[o + 7]; c[q] = d[s + 8]; c[q + 1] = d[s + 10]; c[q + 2] = d[s + 11]; c[q + 3] = R; }
/** Lage und Drehung der Steine einer Zelle einmal ausrechnen: teils eingesunken, halb am Hang ausgerichtet */
function bake(z: Cell) {
  const d = z.data!, n = z.n, e = (z.rel = new Float32Array(n * 8)), c = z.c.set(0, 0, 0); if (!n) return; for (let o = 0; o < d.length; o += ROCK_STRIDE) { c.x += d[o]; c.y += d[o + 1]; c.z += d[o + 2]; } c.divideScalar(n); let r = 0;
  for (let i = 0, o = 0, q = 0; i < n; i++, o += ROCK_STRIDE, q += 8) { const D = d[o + 3], sink = D * (0.06 + 0.2 * d[o + 9]); _u2.set(d[o], d[o + 1], d[o + 2]).normalize(); _v.set(d[o + 4], d[o + 5], d[o + 6]); e[q] = d[o] - c.x - _u2.x * sink; e[q + 1] = d[o + 1] - c.y - _u2.y * sink; e[q + 2] = d[o + 2] - c.z - _u2.z * sink; e[q + 3] = D; r = Math.max(r, Math.hypot(e[q], e[q + 1], e[q + 2]) + D); _v.lerp(_u2, 0.35).normalize(); _q.setFromUnitVectors(_y, _v).multiply(_q2.setFromAxisAngle(_y, d[o + 7])); e[q + 4] = _q.x; e[q + 5] = _q.y; e[q + 6] = _q.z; e[q + 7] = _q.w; }
  z.r = r;
}
/** Varianten als Dreieckssuppe in eine Textur: Texel 0 = Position,u · Texel 1 = Normale,v */
function pack(parts: Float32Array[]): { tex: DataTexture; tris: number } {
  const tris = Math.max(...parts.map((p) => p.length / 24)), n = parts.length * tris * 3 * 2, h = Math.ceil(n / 1024), D = new Float32Array(1024 * h * 4); parts.forEach((p, i) => D.set(p, i * tris * 24)); const t = new DataTexture(D, 1024, h, RGBAFormat, FloatType); t.minFilter = t.magFilter = NearestFilter; t.needsUpdate = true; return { tex: t, tris };
}
const attrs = (m: Mesh) => { const g = m.geometry; return { p: g.getAttribute('position') as BufferAttribute, n: g.getAttribute('normal') as BufferAttribute, t: g.getAttribute('uv') as BufferAttribute, i: g.index }; };
function soup(ms: Mesh[]) {
  return pack(ms.map((m) => { const { p, n, t, i } = attrs(m), c = i ? i.count : p.count, o = new Float32Array(c * 8); for (let k = 0; k < c; k++) { const j = i ? i.getX(k) : k; _v.fromBufferAttribute(p, j).applyMatrix4(m.matrixWorld); o.set([_v.x, _v.y, _v.z, t ? t.getX(j) : 0], k * 8); _v.fromBufferAttribute(n, j).transformDirection(m.matrixWorld); o.set([_v.x, _v.y, _v.z, t ? t.getY(j) : 0], k * 8 + 4); } return o; }));
}
/** fernste Stufe: Ikosaeder auf die Umrissform gezogen (20 Dreiecke), ohne Textur */
function ico(ms: Mesh[]) {
  const g = (1 + Math.sqrt(5)) / 2, V = [[-1, g, 0], [1, g, 0], [-1, -g, 0], [1, -g, 0], [0, -1, g], [0, 1, g], [0, -1, -g], [0, 1, -g], [g, 0, -1], [g, 0, 1], [-g, 0, -1], [-g, 0, 1]].map((v) => new Vector3(v[0], v[1], v[2]).normalize()), F = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
  return pack(ms.map((m) => { const { p } = attrs(m), P: Vector3[] = [], c = new Vector3(); for (let i = 0; i < p.count; i++) { const v = new Vector3().fromBufferAttribute(p, i).applyMatrix4(m.matrixWorld); P.push(v); c.add(v); } c.divideScalar(P.length); const W = V.map((d) => { let b = -1, bv = P[0]; for (const v of P) { _v.copy(v).sub(c); const s = _v.dot(d) / Math.max(1e-6, _v.length()); if (s > b) { b = s; bv = v; } } return bv; }); const o = new Float32Array(F.length * 8); F.forEach((k, i) => { o.set([W[k].x, W[k].y, W[k].z, V[k].x], i * 8); o.set([V[k].x, V[k].y, V[k].z, V[k].z], i * 8 + 4); }); return o; }));
}
/** Die Kacheln der Steintexturen liegen auf schwarzem Grund, der in den groben Stufen durchschlägt (Steine wirken aus der Ferne zu dunkel).
 *  Einmaliger Durchgang füllt die Lücken aus gröberen Stufen, auf den Mittelwert gebracht (z: w>0), oder mit festem Wert. */
function fillAtlas(r: WebGLRenderer, t: Texture, z: Vector4) {
  const w = Math.min(2048, (t.image as any)?.width || 1024), col = z.w > 0, rt = new WebGLRenderTarget(w, w, { depthBuffer: false, generateMipmaps: true, minFilter: LinearMipmapLinearFilter, magFilter: LinearFilter, colorSpace: col ? SRGBColorSpace : NoColorSpace, anisotropy: 4 }); rt.texture.wrapS = rt.texture.wrapT = RepeatWrapping;
  const m = new ShaderMaterial({ depthTest: false, depthWrite: false, uniforms: { t: { value: t }, z: { value: z } }, vertexShader: 'out vec2 v; void main(){ v=uv; gl_Position=vec4(position.xy,0.,1.); }', fragmentShader: `uniform sampler2D t; uniform vec4 z; in vec2 v; void main(){ vec3 c=textureLod(t,v,0.).rgb; float s=dot(c,vec3(1.)); if(s<${col ? '.008' : '.05'}){ c=z.rgb; if(z.w>0.) for(int k=2;k<8;k++){ vec3 q=textureLod(t,v,float(k)).rgb; s=dot(q,vec3(.3333)); if(s>.004){ c=q*z.x/s; break; } } } gl_FragColor=vec4(c,1.); }` });
  const q = new Mesh(new PlaneGeometry(2, 2), m), sc = new Scene(), old = r.getRenderTarget(), auto = r.autoClear; q.frustumCulled = false; sc.add(q); r.setRenderTarget(rt); r.render(sc, new OrthographicCamera(-1, 1, 1, -1, 0, 1)); r.setRenderTarget(old); r.autoClear = auto; q.geometry.dispose(); m.dispose(); t.dispose(); return rt;
}
/** mittlere lineare Leuchtdichte der Farbtextur (belegte Texel) */
async function meanLum(img: any): Promise<number> { if (!img?.width) return 0.15; const c = new OffscreenCanvas(48, 48).getContext('2d')!; c.drawImage(img, 0, 0, 48, 48); const d = c.getImageData(0, 0, 48, 48).data; let s = 0, n = 0; for (let i = 0; i < d.length; i += 4) { const l = (d[i] + d[i + 1] + d[i + 2]) / 765; if (l > 0.06) { s += Math.pow(l, 2.2); n++; } } return n ? s / n : 0.15; }
const _u = new Vector3(), _u2 = new Vector3(), _e = new Vector3(), _n = new Vector3(), _d = new Vector3(), _v = new Vector3(), _y = new Vector3(0, 1, 0), _q = new Quaternion(), _q2 = new Quaternion(), _c3 = [0, 0, 0];
