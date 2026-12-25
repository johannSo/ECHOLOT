import { Color, Group, Mesh, MeshStandardMaterial, Object3D, Quaternion, Texture, Vector3 } from 'three';
import type { Game } from '../../core/game';
import { EN, L } from '../../core/i18n';
import { eastNorth, latLonToDir, saturate, smoothstep } from '../../core/math';
import { U } from '../../render/shared';
import { date, day } from '../../ui/fmt';
import { BODY } from '../../world/bodies';
import { PLACE } from '../../world/places';
import type { ShipSystems } from '../../game/shipSystems';
import { CockpitRig, CockpitScreens, EYE, type ShipTelemetry } from '../cockpitScreens';
import LINES from '../../story/lines';

const WHO: Record<string, string> = { lot: 'LOT', falk: 'FALK · DARMSTADT', mika: 'MIKA' };
/** Innenraum: Modell, Anzeigen mit echten Werten, Steuerknüppel, Lampen, Scheibe. Nur in der Cockpitansicht sichtbar. */
export class Cockpit {
  readonly root = new Group(); rig: CockpitRig | null = null; screens: CockpitScreens | null = null; ready = false; power = 1; /** gefühlte Beschleunigung in Schiffsachsen */ readonly felt = new Vector3(); private stick = { x: 0, y: 0, z: 0 }; private blink = 0; private hr = 62; private obj = ['', '']; private tel: ShipTelemetry; private glassU = { cgSun: { value: new Vector3(0, 1, 0) }, cgCol: { value: new Color() }, cgHeat: { value: new Color(0, 0, 0) } }; private slow = 9; private shown = -99; private dir = { v: { az: 0, el: 0 }, t: { az: 0, el: 0 }, s: { az: 0, el: 0 } };
  constructor(private g: Game, private sys: ShipSystems) {
    this.root.name = 'cockpit'; this.root.visible = false; const e = g.events; e.on('objective', (o) => { this.obj = [strip(o?.text), strip(o?.hint)]; this.screens?.setObjective(this.obj[0], this.obj[1]); }); const T = new Map((LINES as any[]).map((l) => [l.id, l])); e.on('say', (l) => { const q = T.get(l.id); if (q) this.screens?.setRadio(WHO[q.who] ?? String(q.who).toUpperCase(), q.text); });
    this.tel = { speed: 0, vSpeed: 0, altitude: 0, altitudeRef: '', radarAlt: null, fuel: 1, throttle: 0, mode: '', heading: 0, pitch: 0, roll: 0, targetName: null, targetDistance: null, targetEta: null, bodyName: '', gravity: 0, pressure: 0, outsideTemp: 3, gear: 0, lights: false, cruise: false, timeWarp: 1, missionDate: '', missionDay: 1, lightDelay: 0, heartRate: 62, o2: 1, signal: null, signalStrength: 0, signalBearing: null, warnings: [], velocityDir: null, gLoad: 0, slope: undefined, hSpeed: 0, targetDir: null, hullTemp: 300, sys };
  }
  async load() {
    const gl = await this.g.assets.model('ship/cockpit.glb'); const q = this.g.settings.quality; this.screens = new CockpitScreens(q === 'hoch' ? 1.2 : q === 'mittel' ? 1 : 0.8); this.rig = new CockpitRig(gl.scene, this.screens); this.root.add(gl.scene); gl.scene.traverse((o: Object3D) => { const m = (o as Mesh).material as MeshStandardMaterial; if (m?.name === 'glass') this.glass(m); const h = o as Mesh; if (h.isMesh && h.castShadow) { const n = h.geometry.drawRange.count; h.onBeforeShadow = (_r, _o, _c, sc: any) => { if (sc.right > 5) h.geometry.setDrawRange(0, 0); }; h.onAfterShadow = () => h.geometry.setDrawRange(0, n); } /* Kabine nur in die feinste Kaskade */ }); this.screens.setObjective(this.obj[0], this.obj[1]); this.telemetry(0); this.screens.power = this.power; this.screens.update(0, this.tel, true); this.ready = true;
  }
  /** Scheibe: feine Wischkratzer, die nur im Gegenlicht als Kreisbögen um die Sonne aufleuchten, dazu ein Hauch Staub */
  private again = false;
  private glass(m: MeshStandardMaterial) {
    m.onBeforeCompile = (s) => {
      Object.assign(s.uniforms, this.glassU); s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nvarying vec3 vCg,vCw;').replace('#include <project_vertex>', '#include <project_vertex>\nvCg=position; vCw=(modelMatrix*vec4(transformed,1.)).xyz;');
      s.fragmentShader = s.fragmentShader.replace('#include <common>', `#include <common>
varying vec3 vCg,vCw; uniform vec3 cgSun,cgCol,cgHeat;
float cgh(vec2 p){ p=fract(p*vec2(.1031,.11369)); p+=dot(p,p.yx+19.19); return fract(p.x*p.y); }
// Kratzer: je Zelle ein gerader Strich zufälliger Richtung; sichtbar, wo er quer zur Richtung Sonne steht
float cgScr(vec2 p, vec2 s, float k){ vec2 c=floor(p), f=fract(p)-.5; float a=cgh(c)*6.2832; vec2 d=vec2(cos(a),sin(a)), o=vec2(cgh(c+7.1),cgh(c+3.7))-.5; float x=dot(f-o*.5,vec2(-d.y,d.x))+.06*dot(f,d)*dot(f,d), w=max(fwidth(x),.012); float al=pow(max(0.,1.-abs(dot(d,s))),k); return (1.-smoothstep(0.,w,abs(x)))*smoothstep(.5,.25,abs(dot(f,d)))*al*min(1.,.012/w*1.8); }`)
        .replace('#include <lights_fragment_maps>', '#include <lights_fragment_maps>\n#ifdef RE_IndirectSpecular\nradiance*=.3; irradiance*=.3;\n#endif').replace('#include <map_fragment>', '#include <map_fragment>\nfloat cgDirt=diffuseColor.a; diffuseColor.a*=.10; diffuseColor.rgb*=.06; /* Schmutz schluckt etwas Licht; hell wird er nur im Gegenlicht (unten), nie von selbst */').replace('#include <emissivemap_fragment>', `#include <emissivemap_fragment>
{ vec3 V=normalize(vCw); float c=max(dot(V,cgSun),0.); vec2 p=vec2(atan(vCg.x,-vCg.z),vCg.y/length(vCg.xz)); vec3 tv=cgSun-V*dot(cgSun,V); vec3 ex=normalize(dFdx(vCw)), ey=normalize(dFdy(vCw)); vec2 ds=vec2(dot(tv,ex),dot(tv,ey)); vec2 gx=dFdx(p), gy=dFdy(p); vec2 sd=normalize(ds.x*normalize(gx+1e-9)+ds.y*normalize(gy+1e-9)+1e-6);
 float s=cgScr(p*26.,sd,9.)+cgScr(p*41.+5.3,sd,14.)*.8+cgScr(p*73.+1.7,sd,20.)*.6; float g=(pow(c,24.)*.35+pow(c,220.)*1.2)*smoothstep(.80,.95,c); /* nur im Lichthof der Sonne */ float dust=step(.992,cgh(floor(p*210.)))*.06; float haze=pow(c,10.)*.0012+pow(c,60.)*.012; totalEmissiveRadiance+=cgCol*(s*g*.16+dust*pow(c,5.)*.35+haze); totalEmissiveRadiance+=cgCol*cgDirt*(pow(c,14.)*.02+pow(c,80.)*.05); totalEmissiveRadiance+=cgHeat*.02; }`);
    }; m.customProgramCacheKey = () => 'cockpitglass'; m.needsUpdate = true;
  }
  private bearing(d: Vector3, o: { az: number; el: number }) { _q.copy(d).applyQuaternion(_iq.copy(this.g.ship.quat).invert()).normalize(); o.az = Math.atan2(_q.x, -_q.z); o.el = Math.asin(Math.max(-1, Math.min(1, _q.y))); return o; }
  private telemetry(dt: number) {
    const g = this.g, s = g.ship, w = g.world, b = w.ref, t = this.tel, cr = g.get('cruise'), cruise = g.mode === 'cruise', r = s.pos.length(), up = _u.copy(s.pos).divideScalar(r); eastNorth(up, _e, _n); const f = _f.set(0, 0, -1).applyQuaternion(s.quat), su = _r.set(1, 0, 0).applyQuaternion(s.quat);
    t.speed = cruise ? cr?.speed ?? 0 : s.speed; t.vSpeed = cruise ? 0 : s.vSpeed; t.hSpeed = cruise ? 0 : s.hSpeed; t.altitude = s.alt; t.bodyName = b.name; t.altitudeRef = b.landable ? L('über Grund', 'alt ground') : b.kind === 'star' ? L('über Photosph.', 'photosph.') : b.kind === 'gas' ? L('über 1 bar', 'alt 1 bar') : L('über Normalnull', 'alt datum'); t.radarAlt = b.landable && s.alt < 6000 && !cruise ? s.radarAlt : null; t.fuel = s.fuel; t.throttle = this.sys.thrust[1];
    t.heading = Math.atan2(f.dot(_e), f.dot(_n)); t.pitch = Math.asin(Math.max(-1, Math.min(1, f.dot(up)))); const right0 = _w.crossVectors(f, up); if (right0.lengthSq() > 1e-6) { right0.normalize(); const u0 = _v.crossVectors(right0, f); t.roll = Math.atan2(-su.dot(u0), su.dot(right0)); }
    const fl = g.get('flight'); t.mode = cruise ? L('Reiseflug', 'Cruise') : s.landed ? L('Gelandet', 'Landed') : fl?.auto ? L('Landeautomatik', 'Autoland') : s.decoupled ? L('Entkoppelt', 'Decoupled') : s.gearTarget > 0.5 ? L('Landeanflug', 'Landing approach') : s.warp > 1.5 ? L('Zeitraffer', 'Time-lapse') : L('Flugregelung', 'Flight control'); t.cruise = cruise; t.timeWarp = cruise ? cr?.warp ?? 1 : s.warp; t.gravity = b.mu / (r * r); t.pressure = s.pressure; t.outsideTemp = s.outsideTemp; t.gear = s.gear; t.lights = s.lights; t.warnings = s.warnings; t.gLoad = this.felt.length() / 9.81; t.hullTemp = this.sys.hullT; t.slope = t.radarAlt !== null && (s.landed || s.radarAlt < 300) ? this.slope(up) : undefined;
    t.velocityDir = !cruise && s.speed > 0.3 ? this.bearing(s.vel, this.dir.v) : null; const rc = g.get('receiver'); t.signal = rc?.wave ?? null; t.signalStrength = rc?.on ? rc.level : 0; const src = rc?.on ? (rc.source ?? rc.ambient)?.pos?.() : null; t.signalBearing = src ? this.bearing(_v.copy(src).sub(s.pos), this.dir.s) : null; t.o2 = g.get('eva')?.o2 ?? 1;
    // Puls des Piloten: Ruhe 62, steigt mit Last, Warnungen und Bodennähe, fällt langsam
    const stress = 62 + 9 * Math.min(4, Math.max(0, t.gLoad - 1)) + (s.warnings.length ? 14 : 0) + (!s.landed && t.radarAlt !== null && t.radarAlt < 200 ? 16 * (1 - t.radarAlt / 200) : 0) + 20 * s.hullHeat; this.hr += (stress - this.hr) * (1 - Math.exp(-dt / (stress > this.hr ? 5 : 16))); t.heartRate = this.hr;
    this.slow += dt; if (this.slow > 0.4 || cruise) { this.slow = 0; t.missionDate = date(w.jd); t.missionDay = day(w.jd); t.lightDelay = b.id === 'earth' ? r / 299792458 : _v.copy(w.bodyPos('earth')).sub(s.pos).length() / 299792458; this.target(t, cruise, cr); }
    if (t.targetDir && this.tgt) this.bearing(_v.copy(this.tgt()).sub(s.pos), this.dir.t);
  }
  private slopeN = new Vector3(0, 1, 0); private slopeAge = 9; private slope(up: Vector3) { const g = this.g; if (g.terrain && g.surfaceId === g.world.ref.id) { if (++this.slopeAge > 12) { this.slopeAge = 0; g.terrain.normalAt(g.ship.pos, 5, this.slopeN); } return Math.acos(Math.min(1, this.slopeN.dot(up))); } return undefined; }
  private tgt: (() => Vector3) | null = null; private tp = new Vector3();
  private target(t: ShipTelemetry, cruise: boolean, cr: any) {
    const g = this.g, w = g.world, s = g.ship, st = g.get('story'), lt = st?.landTarget?.(), nav = cruise ? cr?.target : st?.nav; t.targetName = null; t.targetDistance = null; t.targetEta = null; t.targetDir = null; this.tgt = null;
    if (lt) { t.targetName = nav?.place && PLACE[nav.place] ? PLACE[nav.place].name : L('Landeplatz', 'Landing site'); this.tp.copy(lt); this.tgt = () => this.tp; }
    else if (nav) { const P = nav.place ? PLACE[nav.place] : null, B = BODY[nav.body]; if (!B) return; t.targetName = P && nav.body === w.ref.id ? P.name : B.name; if (P && nav.body === w.ref.id) { latLonToDir(P.lat, P.lon, this.tp).multiplyScalar(w.ref.R); this.tgt = () => this.tp; } else this.tgt = () => w.bodyPos(B.id); }
    if (this.tgt) { const d = _v.copy(this.tgt()).sub(s.pos), l = d.length(); t.targetDistance = cruise && Number.isFinite(cr?.remaining) ? cr.remaining : l; t.targetDir = this.bearing(d, this.dir.t); const c = d.dot(s.vel) / l; t.targetEta = cruise ? (cr.speed > 1 ? t.targetDistance! / cr.speed : null) : c > 1 ? l / c : null; }
  }
  /** Simulationstakt: Anzeigen auch bei Außenansicht nur, wenn sichtbar */
  update(dt: number, show: boolean, dv: Vector3) {
    const g = this.g, s = g.ship, b = g.world.ref; this.root.visible = show && this.ready;
    // gefühlte Beschleunigung = Bahnbeschleunigung minus Schwerkraft; im freien Fall null. Die Flugregelung schwebt gegen die Schwerkraft an.
    const up = _u.copy(s.pos).normalize(), gr = b.mu / s.pos.lengthSq(); if (g.mode === 'cruise') this.felt.set(0, 0, -9.81 * 0.35 * s.thrMain); else { const sup = s.landed ? 1 : saturate((this.sys.lift + this.sys.thrust[1]) * 13 / Math.max(0.3, gr)) * smoothstep(6e4, 3e4, s.alt); _v.copy(up).applyQuaternion(_iq.copy(s.quat).invert()).multiplyScalar(gr * sup).add(s.landed ? _w.set(0, 0, 0) : _w.copy(dv).clampLength(0, 30)); this.felt.lerp(_v, 1 - Math.exp(-dt * 9)); }
    if (!this.root.visible || !this.screens) return; this.telemetry(dt); this.screens.power = this.power; this.screens.update(dt, this.tel, g.frameNo - this.shown > 30); this.shown = g.frameNo; /* nach längerer Außenansicht alle Bildschirme sofort auffrischen */ this.blink += dt; const L = this.rig!.lamps, P = saturate(this.power * 3), warn = s.warnings.length > 0; L.gear = P * (s.gear > 0.99 ? 1 : s.gear > 0.01 ? (this.blink % 0.5 < 0.25 ? 1 : 0.1) : 0); L.lights = P * (s.lights ? 1 : 0); L.cruise = P * (g.mode === 'cruise' ? 1 : 0); L.caution = P * (warn || s.fuel < 0.25 ? 1 : 0); L.master = P * (s.hullHeat > 0.6 || s.warnings.includes('SINKRATE') ? (this.blink % 0.6 < 0.3 ? 1 : 0) : 0); if (this.power > 0.02 && this.power < 0.9) L.gear = L.lights = L.cruise = L.caution = L.master = saturate((this.power - 0.3) * 6); // Lampentest
  }
  late(dt: number, heat: number) {
    if (!this.root.visible || !this.rig) return; const g = this.g, s = g.ship, L = g.pipeline.refLum, r = this.rig, p = this.power; { /* Belichtung des vorigen Bildes; nach einem Schnitt ist sie wertlos: ein Bild lang Anzeigen dunkel messen, dann noch einmal frisch einstellen */ const P = g.pipeline, ex = (P as unknown as { exp: { texture: Texture }[] }).exp; EYE.cpExp.value = ex[0]?.texture ?? null; EYE.cpEye.value.set(L, P.exposureBias * P.sceneGain * (P.resetExposure && !this.again ? 1e3 : 1)); if (this.again) { P.resetExposure = true; this.again = false; } else if (P.resetExposure) this.again = true; } r.flood = 1.2 + 6.8 * saturate(p * 1.6 - 0.4); r.legends = 0.55 * saturate(p * 2); r.lampLevel = 0.55;
    this.glassU.cgSun.value.copy(U.uSunDir.value); this.glassU.cgCol.value.copy(U.uSunColor.value); this.glassU.cgHeat.value.setRGB(1, 0.42, 0.16).multiplyScalar(heat * L * 2); const st = this.stick; st.x = s.landed ? 0 : -s.rate.x * 0.9; st.y = s.landed ? 0 : -s.rate.y * 0.9; st.z = s.landed ? 0 : -s.rate.z * 1.2;
    r.update(dt, { refLum: L, sunDir: U.uSunDir.value, sunColor: U.uSunColor.value, accel: this.felt, stick: st, throttle: Math.max(s.throttle, g.mode === 'cruise' ? s.thrMain : 0, this.sys.thrust[1]) }); if (heat > 0.001) { const c = r.u.cpBounce.value; c.r += heat * L * 0.5; c.g += heat * L * 0.19; c.b += heat * L * 0.06; }
  }
}
const strip = (t: any) => (typeof t === 'function' ? String(t()) : String(t ?? '')).replace(/[*_]/g, '').replace(/\bLEER(?= {2})/g, EN ? 'SPACE' : 'LEER').replace(/\s+/g, ' ');
const _q = new Vector3(), _u = new Vector3(), _e = new Vector3(), _n = new Vector3(), _f = new Vector3(), _r = new Vector3(), _v = new Vector3(), _w = new Vector3(), _iq = new Quaternion();
