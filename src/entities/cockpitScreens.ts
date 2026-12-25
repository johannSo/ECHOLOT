import { CanvasTexture, Color, LinearFilter, LinearMipmapLinearFilter, Matrix4, Mesh, MeshStandardMaterial, Object3D, SRGBColorSpace, Texture, Vector2, Vector3 } from 'three';
import { BODIES } from '../world/bodies';
import { dec as num, L as LL } from '../core/i18n'; // L und dec sind hier als örtliche Namen vergeben
/** Cockpit der Kormoran: sechs Bildschirme (Canvas) und die Lichttechnik zum Modell ship/cockpit.glb.
 *  Winkel in rad. az: rechts positiv, el: oben positiv, bezogen auf die Schiffsnase. */
export interface ShipTelemetry {
  speed: number; vSpeed: number; altitude: number; altitudeRef: string; radarAlt: number | null; fuel: number; throttle: number; mode: string;
  heading: number; pitch: number; roll: number; targetName: string | null; targetDistance: number | null; targetEta: number | null; bodyName: string; gravity: number; pressure: number; outsideTemp: number;
  gear: number; lights: boolean; cruise: boolean; timeWarp: number; missionDate: string; missionDay: number; lightDelay: number; heartRate: number; o2: number;
  signal: Float32Array | null; signalStrength: number; signalBearing: { az: number; el: number } | null; warnings: string[]; velocityDir: { az: number; el: number } | null; gLoad: number;
  /** freiwillig */ slope?: number; hSpeed?: number; targetDir?: { az: number; el: number } | null; hullTemp?: number; /** Bordsystemmodell; ohne es bleiben die Felder leer */ sys?: { lox: number; ch4: number; cabinP: number; ppO2: number; co2: number; cabinT: number; busA: number; busB: number; load: number; soc: number; thrust: readonly number[]; chamber: readonly number[]; lift: number; liftChamber: number; nozzleT: number; liftT: number };
}
const W = 640, H = 496, HW = 640, HH = 401;
const C = { bg: '#06080a', ink: '#ede6d6', dim: '#9a9588', faint: '#3b3d3c', line: '#6a6a63', acc: '#ff7a33', ok: '#93bd86', warn: '#eaa53c', red: '#ea4a34', sky: '#3f6f8f', skyD: '#1f4058', gnd: '#7a5c3e', gndD: '#46331f', cool: '#8fb7c9' };
const MONO = '"B612 Mono", ui-monospace, monospace', TAU = Math.PI * 2, DEG = 180 / Math.PI;
const clamp = (x: number, a: number, b: number) => (x < a ? a : x > b ? b : x);
const de = (x: number, n = 0) => (Number.isFinite(x) ? num(x, n).replace(/^-(0([,.]0*)?)$/, '$1').replace('-', '−') : '––');
const thousands = (x: number) => de(Math.round(x)).replace(/\B(?=(\d{3})+(?!\d))/g, LL('\u2009', ','));
/** Warnungen sind Schlüssel (flight.ts); übersetzt wird nur die Anzeige */
const WARN = LL<Record<string, string>>({}, { TREIBSTOFF: 'FUEL', SINKRATE: 'SINK RATE', FAHRWERK: 'GEAR', AUSSENDRUCK: 'EXT PRESSURE' }), PC = LL(' %', '%');
/** Zahl + Einheit für Strecken */
export const fmtDist = (m: number): [string, string] => { const a = Math.abs(m); return a < 1e4 ? [thousands(m), 'm'] : a < 1e5 ? [de(m / 1e3, 1), 'km'] : a < 1e7 ? [thousands(m / 1e3), 'km'] : a < 1e9 ? [thousands(m / 1e3), 'km'] : a < 7.5e10 ? [de(m / 1e9, 2), LL('Mio km', 'M km')] : [de(m / 1.495978707e11, 3), LL('AE', 'AU')]; };
export const fmtSpeed = (v: number): [string, string] => { const a = Math.abs(v); return a < 100 ? [de(v, 1), 'm/s'] : a < 1e4 ? [de(v), 'm/s'] : a < 1e6 ? [de(v / 1e3, 2), 'km/s'] : [thousands(v / 1e3), 'km/s']; };
export const fmtTime = (s: number): string => { if (!Number.isFinite(s) || s < 0) return '––'; if (s >= 2 * 86400) return `${de(s / 86400, 1)} d`; const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), q = Math.floor(s % 60), p = (n: number) => String(n).padStart(2, '0'); return h ? `${p(h)}:${p(m)}:${p(q)}` : `${p(m)}:${p(q)}`; };

interface Page { canvas: HTMLCanvasElement; ctx: CanvasRenderingContext2D; tex: CanvasTexture; every: number; age: number; w: number; h: number; draw: (t: ShipTelemetry) => void }

/** Kopplung ans Auge: Selbstleuchtendes im Cockpit wird auf die wirkliche Belichtung des Bildes bezogen statt auf die Sonne am Ort, sonst brennt es im Dunkeln aus.
    cpA() = Leuchtdichte, die im Bild gleich hell erscheint wie bei gewöhnlicher Tagesbelichtung refLum; uExp ist das 1×1-Ziel der Belichtungsmessung (voriges Bild) */
export const EYE = { cpExp: { value: null as Texture | null }, cpEye: { value: new Vector2(3, 1) } };
const EYE_GLSL = 'uniform sampler2D cpExp; uniform vec2 cpEye; float cpA(float hi){ float e=texture2D(cpExp,vec2(.5)).r*cpEye.y; return e>0.?min(1./e,cpEye.x*hi):cpEye.x; }\n';
export class CockpitScreens {
  readonly pages: Page[] = []; readonly materials: MeshStandardMaterial[] = [];
  /** 0 = aus … 1 = an; Zwischenwerte zeigen den Selbsttest beim Hochfahren */ power = 1;
  /** Leuchtdichte der weißen Schrift relativ zu cpA() */ brightness = 0.6;
  enabled = true; private time = 0; private objective = ''; private hint = ''; private radio = { who: '', text: '' }; private hist: { r: number; a: number }[] = []; private histT = 0; private beat = 0; private last: ShipTelemetry | null = null; private next = 0; private lum = 1;
  /** scale: Auflösung der Leinwände (1 → 640 px, 1.2 → 768 px) */
  constructor(scale = 1.2) {
    const mk = (w: number, h: number, every: number, draw: Page['draw']) => { const c = document.createElement('canvas'); c.width = Math.round(w * scale); c.height = Math.round(h * scale); const ctx = c.getContext('2d', { alpha: false })!; const tex = new CanvasTexture(c); tex.colorSpace = SRGBColorSpace; tex.flipY = false; tex.anisotropy = 8; tex.minFilter = LinearMipmapLinearFilter; tex.magFilter = LinearFilter; this.pages.push({ canvas: c, ctx, tex, every, age: every, w, h, draw }); };
    mk(W, H, 1 / 14, (t) => this.pfd(t)); mk(W, H, 1 / 5, (t) => this.nav(t)); mk(W, H, 1 / 5, (t) => this.systems(t)); mk(W, H, 1 / 12, (t) => this.surface(t)); mk(W, H, 1 / 4, (t) => this.mission(t)); mk(HW, HH, 1 / 14, (t) => this.horcher(t));
    if (document.fonts) void Promise.all([document.fonts.load(`20px "B612 Mono"`), document.fonts.load(`700 20px "B612 Mono"`)]).then(() => this.pages.forEach((p) => (p.age = 9)));
  }
  get textures() { return this.pages.map((p) => p.tex); }
  /** ersetzt an den Knoten screen_0…screen_5 das Material */
  attach(root: Object3D) {
    this.pages.forEach((p, i) => { const o = root.getObjectByName(`screen_${i}`) as Mesh | undefined; if (!o) return; const m = new MeshStandardMaterial({ name: `screen_${i}`, color: 0x050607, roughness: 0.14, metalness: 0, emissive: 0xffffff, emissiveMap: p.tex, emissiveIntensity: 0.6 }); m.onBeforeCompile = (sh) => { Object.assign(sh.uniforms, EYE); sh.fragmentShader = sh.fragmentShader.replace('#include <common>', '#include <common>\n' + EYE_GLSL).replace('#include <lights_fragment_maps>', '#include <lights_fragment_maps>\n#ifdef RE_IndirectSpecular\nradiance*=.05; irradiance*=.05;\n#endif').replace('#include <emissivemap_fragment>', '{ vec2 u=vEmissiveMapUv,a=dFdx(u),b=dFdy(u); totalEmissiveRadiance*=.25*cpA(4.)*(texture2D(emissiveMap,u+a*.125+b*.375,-1.).rgb+texture2D(emissiveMap,u-a*.125-b*.375,-1.).rgb+texture2D(emissiveMap,u+a*.375-b*.125,-1.).rgb+texture2D(emissiveMap,u-a*.375+b*.125,-1.).rgb); }'); }; m.customProgramCacheKey = () => 'mfa'; /* schärfere Schrift: feinere Mip-Stufe, dafür vier Proben je Bildpunkt */ o.material = m; o.castShadow = false; o.receiveShadow = true; this.materials[i] = m; });
    this.setLuminance(this.lum); return this;
  }
  /** k: 1 = Tageshelligkeit; die Anpassung an die Belichtung geschieht im Shader */
  setLuminance(k: number) { this.lum = k; for (const m of this.materials) if (m) m.emissiveIntensity = k * this.brightness * (this.power > 0 ? 1 : 0); }
  setObjective(text: string, hint = '') { if (text !== this.objective || hint !== this.hint) { this.objective = text; this.hint = hint; this.pages[4].age = 9; } }
  setRadio(who: string, text: string) { this.radio = { who, text }; this.pages[4].age = 9; }
  /** höchstens eine Leinwand pro Bild; force zeichnet alle sofort */
  update(dt: number, t: ShipTelemetry, force = false) {
    this.time += dt; if (this.last && (this.last.altitudeRef !== t.altitudeRef || this.last.bodyName !== t.bodyName)) this.hist.length = 0; this.last = t; if (!this.enabled && !force) return; this.beat += dt * (t.heartRate / 60); this.histT += dt; if (this.histT > 0.25) { this.histT = 0; this.hist.push({ r: t.radarAlt ?? NaN, a: t.altitude }); if (this.hist.length > 120) this.hist.shift(); }
    for (const p of this.pages) p.age += dt; let best = -1, over = 1;
    if (force) { for (let i = 0; i < this.pages.length; i++) this.paint(i, t); return; }
    for (let k = 0; k < this.pages.length; k++) { const i = (this.next + k) % this.pages.length, q = this.pages[i], o = q.age / q.every; if (o >= over) { over = o; best = i; } }
    if (best >= 0) { this.paint(best, t); this.next = best + 1; }
  }
  private paint(i: number, t: ShipTelemetry) {
    const p = this.pages[i], c = p.ctx; p.age = 0; c.setTransform(p.canvas.width / p.w, 0, 0, p.canvas.height / p.h, 0, 0); c.globalAlpha = 1; c.fillStyle = C.bg; c.fillRect(0, 0, p.w, p.h); c.lineJoin = 'round'; c.lineCap = 'butt';
    const k = this.power * 1.25 - i * 0.05; if (k <= 0.02) { p.tex.needsUpdate = true; return; }
    // der Blendschutz verdeckt vom Pilotenplatz aus den obersten Rand: Bild etwas tiefer und kleiner
    if (i < 5) { const q = i === 2 || i === 4 ? 0.945 : 0.972; c.transform(q, 0, 0, q, (p.w * (1 - q)) / 2, p.h * (1 - q)); }
    if (k < 1) this.boot(c, p, i, k); else p.draw(t); p.tex.needsUpdate = true;
  }
  dispose() { this.pages.forEach((p) => p.tex.dispose()); this.materials.forEach((m) => m?.dispose()); }

  // ------------------------------------------------------------------ Hilfen
  private txt(c: CanvasRenderingContext2D, s: string, x: number, y: number, px: number, col: string = C.ink, al: CanvasTextAlign = 'left', bold = false) { c.font = `${bold ? 700 : 400} ${px}px ${MONO}`; c.fillStyle = col; c.textAlign = al; c.textBaseline = 'middle'; c.fillText(s, x, y); }
  private fit(c: CanvasRenderingContext2D, s: string, x: number, y: number, px: number, max: number, col: string = C.ink, al: CanvasTextAlign = 'left', bold = false) { c.font = `${bold ? 700 : 400} ${px}px ${MONO}`; const w = c.measureText(s).width; this.txt(c, s, x, y, w > max ? px * max / w : px, col, al, bold); }
  private line(c: CanvasRenderingContext2D, p: number[], col: string = C.ink, w = 2, dash?: number[]) { c.beginPath(); c.moveTo(p[0], p[1]); for (let i = 2; i < p.length; i += 2) c.lineTo(p[i], p[i + 1]); c.strokeStyle = col; c.lineWidth = w; c.setLineDash(dash ?? []); c.stroke(); c.setLineDash([]); }
  private box(c: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, col: string = C.line, lw = 2, fill?: string) { if (fill) { c.fillStyle = fill; c.fillRect(x, y, w, h); } if (lw) { c.strokeStyle = col; c.lineWidth = lw; c.strokeRect(x, y, w, h); } }
  private head(c: CanvasRenderingContext2D, title: string, right: string, col: string = C.dim) { this.txt(c, title, 14, 21, 21, C.dim); this.fit(c, right, W - 14, 21, 21, 360, col, 'right'); this.line(c, [0, 40, W, 40], C.faint, 2); }
  private val(c: CanvasRenderingContext2D, label: string, v: string, u: string, x: number, y: number, w: number, px = 32, col: string = C.ink) { this.txt(c, label, x, y, 19, C.dim); this.txt(c, u, x + w, y + px * 0.95 + 4, 19, C.dim, 'right'); c.font = `400 19px ${MONO}`; const uw = c.measureText(u).width; this.fit(c, v, x + w - uw - 8, y + px * 0.95, px, w - uw - 8, col, 'right'); }
  private boot(c: CanvasRenderingContext2D, p: Page, i: number, k: number) {
    const n = LL(['FLUGLAGE', 'NAVIGATION', 'BORDSYSTEME', 'OBERFLÄCHE', 'MISSION', 'EMPFÄNGER'], ['ATTITUDE', 'NAVIGATION', 'SYSTEMS', 'SURFACE', 'MISSION', 'RECEIVER'])[i], L = [`${LL('MFA', 'MFD')}-${i + 1}  ${n}`, LL('SPEICHER ........ OK', 'MEMORY .......... OK'), 'BUS A / BUS B ... OK', LL('SENSOREN ........ OK', 'SENSORS ......... OK'), LL('UHR SYNCHRON .... OK', 'CLOCK SYNC ...... OK')], m = Math.floor(k * 7);
    if (k < 0.16) { const g = c.createLinearGradient(0, 0, 0, p.h); g.addColorStop(0, '#20262a'); g.addColorStop(1, '#101315'); c.fillStyle = g; c.fillRect(0, 0, p.w, p.h); return; }
    for (let q = 0; q < Math.min(m, L.length); q++) this.txt(c, L[q], 40, 90 + q * 42, 26, q ? C.dim : C.ink); this.box(c, 40, p.h - 80, p.w - 80, 18, C.line, 2); c.fillStyle = C.acc; c.fillRect(43, p.h - 77, (p.w - 86) * clamp((k - 0.16) / 0.8, 0, 1), 12);
  }

  // ------------------------------------------------------------------ 0 Primärfluganzeige
  private pfd(t: ShipTelemetry) {
    const c = this.pages[0].ctx, cx = 318, cy = 226, R = 146; c.save(); this.fit(c, t.mode.toUpperCase(), cx, 24, 25, 270, t.cruise ? C.acc : C.ok, 'center'); this.txt(c, 'GS', 14, 24, 20, C.dim); this.txt(c, t.altitudeRef.toUpperCase().slice(0, 10), W - 14, 24, 20, C.dim, 'right');
    // Kugel: Breitenkreise = Nicklinien, Längenkreise = Kurs
    c.save(); c.beginPath(); c.arc(cx, cy, R, 0, TAU); c.clip(); c.translate(cx, cy); c.rotate(-t.roll); const sp = Math.sin(t.pitch), cp = Math.cos(t.pitch); const pt = (th: number, la: number): [number, number, number] => { const a = Math.cos(th) * Math.cos(la), y = Math.sin(th); return [R * Math.cos(th) * Math.sin(la), -R * (y * cp - a * sp), y * sp + a * cp]; };
    let g = c.createRadialGradient(-R * 0.3, -R * 0.4, R * 0.1, 0, 0, R); g.addColorStop(0, C.sky); g.addColorStop(1, C.skyD); c.fillStyle = g; c.fillRect(-R, -R, 2 * R, 2 * R);
    // Bodenhalbkugel: Horizontellipse plus unterer Kugelrand
    g = c.createRadialGradient(-R * 0.2, 0, R * 0.1, 0, 0, R); g.addColorStop(0, C.gnd); g.addColorStop(1, C.gndD); c.fillStyle = g; c.beginPath(); for (let i = 0; i <= 32; i++) { const a = -Math.PI / 2 + (Math.PI * i) / 32; c.lineTo(R * Math.sin(a), R * Math.cos(a) * sp); } c.arc(0, 0, R + 2, 0, Math.PI, false); c.closePath(); c.fill();
    const curve = (f: (s: number) => [number, number, number], n: number, col: string, w: number) => { c.beginPath(); let on = false; for (let i = 0; i <= n; i++) { const q = f(i / n); if (q[2] > 0.02) { on ? c.lineTo(q[0], q[1]) : c.moveTo(q[0], q[1]); on = true; } else on = false; } c.strokeStyle = col; c.lineWidth = w; c.stroke(); };
    for (let m = 0; m < 12; m++) { const la = (m * Math.PI) / 6 - t.heading, l = Math.atan2(Math.sin(la), Math.cos(la)); if (Math.cos(l) * cp < -0.6) continue; curve((s) => pt((s - 0.5) * 2.62, l), 26, m % 3 ? '#ede6d62e' : '#ede6d670', m % 3 ? 1.5 : 2.5); const q = pt(0, l); if (q[2] > 0.35) { c.save(); c.translate(q[0], q[1] - 13); this.txt(c, ['N', '3', '6', LL('O', 'E'), '12', '15', 'S', '21', '24', 'W', '30', '33'][m], 0, 0, 21, C.ink, 'center', true); c.restore(); } }
    for (let k = -8; k <= 8; k++) { const th = (k * Math.PI) / 18, w = k === 0 ? Math.PI : k % 3 === 0 ? 0.42 / Math.max(0.35, Math.cos(th)) : 0.2 / Math.max(0.35, Math.cos(th)); curve((s) => pt(th, (s - 0.5) * w), k === 0 ? 40 : 10, C.ink, k === 0 ? 3 : 2); if (k && k % 3 === 0) { const q = pt(th, w / 2 + 0.13); if (q[2] > 0.25) this.txt(c, String(Math.abs(k * 10)), q[0], q[1], 19, C.ink, 'center'); } }
    c.restore(); g = c.createRadialGradient(cx, cy, R * 0.72, cx, cy, R); g.addColorStop(0, '#00000000'); g.addColorStop(1, '#000000b0'); c.fillStyle = g; c.beginPath(); c.arc(cx, cy, R + 1, 0, TAU); c.fill(); c.strokeStyle = C.line; c.lineWidth = 2; c.stroke();
    // Rollskala
    for (const a of [-60, -45, -30, -20, -10, 0, 10, 20, 30, 45, 60]) { const r = (a - 90) / DEG, l = a % 30 ? 7 : 13; this.line(c, [cx + Math.cos(r) * (R + 3), cy + Math.sin(r) * (R + 3), cx + Math.cos(r) * (R + 3 + l), cy + Math.sin(r) * (R + 3 + l)], C.ink, a === 0 ? 4 : 2); }
    c.save(); c.translate(cx, cy); c.rotate(clamp(-t.roll, -Math.PI, Math.PI)); c.fillStyle = C.ink; c.beginPath(); c.moveTo(0, -R + 1); c.lineTo(-9, -R + 17); c.lineTo(9, -R + 17); c.fill(); c.restore();
    // Geschwindigkeitsvektor und Ziel
    const mark = (d: { az: number; el: number }, f: (x: number, y: number, inside: boolean) => void) => { const z = Math.cos(d.el) * Math.cos(d.az); let x = R * Math.cos(d.el) * Math.sin(d.az), y = -R * Math.sin(d.el), l = Math.hypot(x, y) || 1; const inside = z > 0 && l < R * 0.93; if (!inside) { x = (x / l) * R * 0.93; y = (y / l) * R * 0.93; } f(cx + x, cy + y, inside); };
    if (t.velocityDir) mark(t.velocityDir, (x, y, i) => { c.strokeStyle = C.ok; c.lineWidth = 3; c.beginPath(); c.arc(x, y, 9, 0, TAU); c.moveTo(x - 9, y); c.lineTo(x - 21, y); c.moveTo(x + 9, y); c.lineTo(x + 21, y); c.moveTo(x, y - 9); c.lineTo(x, y - 17); c.globalAlpha = i ? 1 : 0.55; c.stroke(); c.globalAlpha = 1; });
    if (t.targetDir) mark(t.targetDir, (x, y, i) => { c.strokeStyle = C.acc; c.lineWidth = 3; c.globalAlpha = i ? 1 : 0.55; c.beginPath(); c.moveTo(x, y - 12); c.lineTo(x + 12, y); c.lineTo(x, y + 12); c.lineTo(x - 12, y); c.closePath(); c.stroke(); c.globalAlpha = 1; });
    // Schiffssymbol
    this.line(c, [cx - 74, cy, cx - 30, cy, cx - 30, cy + 11], '#000', 9); this.line(c, [cx + 74, cy, cx + 30, cy, cx + 30, cy + 11], '#000', 9); this.line(c, [cx - 74, cy, cx - 30, cy, cx - 30, cy + 11], C.acc, 5); this.line(c, [cx + 74, cy, cx + 30, cy, cx + 30, cy + 11], C.acc, 5); c.fillStyle = C.acc; c.fillRect(cx - 4, cy - 4, 8, 8);
    // Bänder
    this.tape(c, 14, 58, 122, 336, t.speed, true); this.tape(c, 502, 58, 124, 336, t.altitude, false);
    // Sinkrate
    const vs = t.vSpeed, [vv, vu] = fmtSpeed(vs); const vy = 58 + 168 - clamp(Math.sign(vs) * Math.log10(1 + Math.abs(vs)) / 3, -1, 1) * 160; c.fillStyle = vs < -0.5 && t.radarAlt !== null && t.radarAlt < 60 && vs < -4 ? C.red : C.ink; c.fillRect(488, Math.min(226, vy), 7, Math.max(2, Math.abs(vy - 226))); this.line(c, [484, 226, 500, 226], C.dim, 2);
    // Kursband
    const y0 = 420; this.box(c, 150, y0 - 16, 336, 42, C.faint, 2, '#0d1012'); c.save(); c.beginPath(); c.rect(150, y0 - 16, 336, 42); c.clip(); const hd = ((t.heading * DEG) % 360 + 360) % 360; for (let a = Math.floor(hd / 10) * 10 - 40; a <= hd + 50; a += 10) { const x = cx + (a - hd) * 4.4, q = ((a % 360) + 360) % 360; this.line(c, [x, y0 - 16, x, y0 - (q % 30 ? 9 : 5)], C.dim, 2); if (q % 30 === 0) this.txt(c, q === 0 ? 'N' : q === 90 ? LL('O', 'E') : q === 180 ? 'S' : q === 270 ? 'W' : String(q / 10), x, y0 + 9, 20, C.ink, 'center'); } c.restore(); c.fillStyle = C.acc; c.beginPath(); c.moveTo(cx, y0 - 15); c.lineTo(cx - 8, y0 - 28); c.lineTo(cx + 8, y0 - 28); c.fill();
    this.txt(c, LL('KURS', 'HDG'), 160, 470, 19, C.dim); this.txt(c, String(Math.round(hd) % 360).padStart(3, '0') + '°', 224, 469, 26); this.txt(c, 'V/S', 316, 470, 19, C.dim); this.fit(c, `${vs > 0 ? '+' : ''}${vv}`, 442, 469, 26, 82, C.ink, 'right'); this.txt(c, vu, 448, 470, 17, C.dim);
    this.txt(c, LL('LAST', 'LOAD'), 14, 446, 19, C.dim); this.txt(c, `${de(t.gLoad, 2)} g`, 136, 470, 24, C.ink, 'right'); if (t.radarAlt !== null) { this.txt(c, 'RADAR', 502, 446, 19, C.dim); const [a, u] = fmtDist(t.radarAlt); this.fit(c, `${a} ${u}`, 626, 470, 26, 122, t.radarAlt < 100 ? C.acc : C.ink, 'right', t.radarAlt < 100); } else { this.txt(c, LL('SCHUB', 'THRUST'), 502, 446, 19, C.dim); this.txt(c, `${de(t.throttle * 100)}${PC}`, 626, 470, 24, C.ink, 'right'); }
    if (t.warnings.length && this.time % 1 < 0.7) { c.fillStyle = C.red; c.fillRect(cx - 128, 336, 256, 32); this.fit(c, (WARN[t.warnings[0]] ?? t.warnings[0]).toUpperCase(), cx, 353, 23, 244, '#fff4ea', 'center', true); }
    c.restore();
  }
  private tape(c: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, v: number, left: boolean) {
    const a = Math.abs(v), mio = !left && a >= 1e9, km = a >= 1e4, s = mio ? v / 1e9 : km ? v / 1e3 : v, m = Math.abs(s), step = m < 60 ? 5 : m < 300 ? 20 : m < 1500 ? 100 : m < 1e4 ? 500 : Math.pow(10, Math.floor(Math.log10(m)) - 1) * 2, ppu = 48 / step, cy = y + h / 2, dec = step < 1 ? 1 : 0; this.box(c, x, y, w, h, C.faint, 2, '#0d1012'); c.save(); c.beginPath(); c.rect(x, y, w, h); c.clip();
    for (let k = Math.floor(s / step) - 4; k <= Math.ceil(s / step) + 4; k++) { const q = k * step, yy = cy - (q - s) * ppu; this.line(c, left ? [x + w - 14, yy, x + w, yy] : [x, yy, x + 14, yy], C.dim, 2); this.line(c, left ? [x + w - 8, yy - 24, x + w, yy - 24] : [x, yy - 24, x + 8, yy - 24], C.line, 2); if (left && q < 0) continue; this.fit(c, de(q, dec), left ? x + w - 20 : x + w - 8, yy, 20, w - 34, C.dim, 'right'); }
    c.restore(); this.box(c, x - 2, cy - 23, w + 4, 46, C.ink, 2, '#000'); const txt = km ? (m < 100 ? de(s, 2) : m < 1000 ? de(s, 1) : thousands(s)) : m < 100 ? de(s, 1) : thousands(s); this.fit(c, txt, x + w - 8, cy + 1, 32, w - 14, C.ink, 'right', true); this.txt(c, km ? (left ? 'km/s' : mio ? LL('Mio km', 'M km') : 'km') : left ? 'm/s' : 'm', left ? x + 2 : x + w - 2, y + h + 18, 19, C.dim, left ? 'left' : 'right');
  }

  // ------------------------------------------------------------------ 1 Navigation
  private nav(t: ShipTelemetry) {
    const c = this.pages[1].ctx, b = BODIES_BY[t.bodyName.toLowerCase()], R = b?.R ?? 6.371e6, mu = b?.mu ?? t.gravity * R * R, r = R + Math.max(0, t.altitude), cx = 226, cy = 262;
    // Bahn aus Betrag und Steigrate: Kegelschnitt um den Zentralkörper
    const v = Math.max(1e-3, t.speed), vr = clamp(t.vSpeed, -v, v), vt = Math.sqrt(Math.max(0, v * v - vr * vr)), hh = r * vt, p = (hh * hh) / mu, en = (v * v) / 2 - mu / r, e = Math.sqrt(Math.max(0, 1 + (2 * en * hh * hh) / (mu * mu))), nu = Math.atan2((vr * hh) / mu, (hh * hh) / (mu * r) - 1), a = -mu / (2 * en), rp = p / (1 + e), ra = e < 1 ? a * (1 + e) : Infinity, bound = e < 0.985, far = r > R * 60, B = t.bodyName.toUpperCase(); this.head(c, 'NAV', t.cruise ? `${LL('REISEFLUG', 'CRUISE')} ×${thousands(t.timeWarp)}` : t.altitude < 50 && t.speed < 1 ? `${LL('AM BODEN', 'SURFACE')} ${B}` : bound && rp > R ? `ORBIT ${B}` : bound ? `${LL('ABSTIEG', 'DESCENT')} ${B}` : `${LL('ANFLUG', 'APPROACH')} ${B}`, t.cruise ? C.acc : C.ink); const ext = bound ? clamp(ra, r, r * 6) : r * 1.35, S = 196 / Math.max(ext, R * 1.25);
    c.save(); c.beginPath(); c.rect(0, 42, 452, 452); c.clip(); for (let k = 1; k < 5; k++) { c.strokeStyle = '#1c1f20'; c.lineWidth = 2; c.beginPath(); c.arc(cx, cy, k * 49, 0, TAU); c.stroke(); } this.line(c, [cx - 210, cy, cx + 210, cy], '#1c1f20', 2); this.line(c, [cx, cy - 210, cx, cy + 210], '#1c1f20', 2);
    const Rp = Math.max(5, R * S); if (!far || !t.cruise) { const g = c.createRadialGradient(cx - Rp * 0.35, cy - Rp * 0.4, Rp * 0.1, cx, cy, Rp); const q = b?.id === 'earth' ? [0.2, 0.34, 0.56] : b?.albedo ?? [0.5, 0.45, 0.4], mx = Math.max(...q), f = (k: number) => `rgb(${q.map((z) => Math.round(255 * Math.pow(Math.pow(z / mx, 1.9) * k, 1 / 2.2))).join()})`; g.addColorStop(0, f(0.32)); g.addColorStop(1, f(0.05)); c.fillStyle = g; c.beginPath(); c.arc(cx, cy, Rp, 0, TAU); c.fill(); c.strokeStyle = C.dim; c.lineWidth = 2; c.stroke(); }
    const P = (n: number): [number, number] => { const q = p / Math.max(1e-6, 1 + e * Math.cos(n)), th = n - nu; return [cx + q * S * Math.sin(th), cy - q * S * Math.cos(th)]; }; c.beginPath(); let on = false; const lim = e < 1 ? Math.PI : Math.acos(clamp(-1 / e, -1, 1)) * 0.985; for (let i = 0; i <= 120; i++) { const n = -lim + (2 * lim * i) / 120, [x, y] = P(n), under = p / (1 + e * Math.cos(n)) < R * 0.999; if (under) { on = false; continue; } on ? c.lineTo(x, y) : c.moveTo(x, y); on = true; } c.strokeStyle = C.ink; c.lineWidth = 3; c.stroke();
    const [sx, sy] = P(nu); c.fillStyle = C.acc; c.beginPath(); c.moveTo(sx + 13, sy); c.lineTo(sx - 8, sy - 9); c.lineTo(sx - 8, sy + 9); c.fill(); this.line(c, [sx, sy, sx, sy + (cy - sy) * 0.001], C.acc, 1);
    if (bound && ra - rp > R * 0.02) { if (rp > R) { const [x, y] = P(0); this.txt(c, 'PE', x, y, 18, C.ok, 'center', true); } if (ra * S < 230) { const [x, y] = P(Math.PI); this.txt(c, 'AP', x, y, 18, C.ok, 'center', true); } }
    if (rp < R && bound) this.txt(c, LL('BAHN SCHNEIDET OBERFLÄCHE', 'ORBIT HITS SURFACE'), 226, 474, 20, C.warn, 'center'); c.restore();
    // Zielpeilung am Rand
    if (t.targetDir) { const q = t.targetDir.az, x = cx + Math.sin(q) * 206, y = cy - Math.cos(q) * 206; this.line(c, [cx + Math.sin(q) * 186, cy - Math.cos(q) * 186, x, y], C.acc, 5); }
    this.line(c, [452, 40, 452, H], C.faint, 2); const X = 466, w = 160; this.txt(c, LL('ZIEL', 'TARGET'), X, 62, 19, C.dim); this.fit(c, (t.targetName ?? LL('KEINS', 'NONE')).toUpperCase(), X, 92, 30, w, t.targetName ? C.acc : C.dim, 'left', true);
    const D = t.targetDistance !== null ? fmtDist(t.targetDistance) : ['––', '']; this.val(c, LL('ENTFERNUNG', 'DISTANCE'), D[0], D[1], X, 130, w, 30); this.val(c, LL('ANKUNFT', 'ARRIVAL'), t.targetEta !== null ? fmtTime(t.targetEta) : '––', '', X, 200, w + 8, 30); this.line(c, [452, 262, W, 262], C.faint, 2);
    const pe = fmtDist(rp - R), ap = Number.isFinite(ra) ? fmtDist(ra - R) : ['∞', '']; const [vv, vu] = fmtSpeed(t.speed); this.val(c, LL('BAHNTEMPO', 'VELOCITY'), vv, vu, X, 284, w, 28); this.val(c, 'PERI', rp > R ? pe[0] : '––', rp > R ? pe[1] : '', X, 354, w, 26); this.val(c, 'APO', ap[0], ap[1], X, 420, w, 26);
  }

  // ------------------------------------------------------------------ 2 Bordsysteme
  private systems(t: ShipTelemetry) {
    const c = this.pages[2].ctx; this.head(c, LL('SYSTEME', 'SYSTEMS'), t.warnings.length ? LL('WARNUNG', 'WARNING') : 'NORMAL', t.warnings.length ? C.red : C.ok); const y0 = t.sys, NA = '––', fu = clamp(t.fuel, 0, 1), lox = y0?.lox ?? fu, ch4 = y0?.ch4 ?? fu, lift = !!y0 && y0.lift > 0.02 && y0.lift > y0.thrust[1], fc = fu < 0.1 ? C.red : fu < 0.25 ? C.warn : C.ok;
    const bar = (x: number, y: number, w: number, h: number, v: number, col: string) => { this.box(c, x, y, w, h, C.line, 2, '#0d1012'); c.fillStyle = col; c.fillRect(x + 4, y + h - 4 - (h - 8) * clamp(v, 0, 1), w - 8, (h - 8) * clamp(v, 0, 1)); for (let k = 1; k < 4; k++) this.line(c, [x, y + (h * k) / 4, x + 8, y + (h * k) / 4], C.line, 2); };
    // Tanks → Leitungen → Triebwerke
    this.txt(c, 'O₂', 52, 66, 21, C.dim, 'center'); this.txt(c, 'CH₄', 128, 66, 21, C.dim, 'center'); bar(24, 84, 56, 132, lox, fc); bar(100, 84, 56, 132, ch4, fc); this.txt(c, `${de(fu * 100)}${PC}`, 90, 240, 32, fu < 0.25 ? fc : C.ink, 'center', true);
    const fl = (i: number) => (y0 ? y0.thrust[i] : t.throttle), on = fl(1) > 0.01; this.line(c, [156, 118, 204, 118, 204, 84, 236, 84], on ? C.ok : C.line, 4); this.line(c, [204, 118, 236, 118], on ? C.ok : C.line, 4); this.line(c, [204, 118, 204, 152, 236, 152], on ? C.ok : C.line, 4);
    for (let i = 0; i < 3; i++) { const y = 84 + i * 34; c.strokeStyle = C.ink; c.lineWidth = 2; c.fillStyle = fl(i) > 0.01 ? C.acc : '#0d1012'; c.beginPath(); c.moveTo(238, y - 7); c.lineTo(252, y - 5); c.lineTo(270, y - 13); c.lineTo(270, y + 13); c.lineTo(252, y + 5); c.lineTo(238, y + 7); c.closePath(); c.fill(); c.stroke(); this.txt(c, `${LL('TW', 'ENG')} ${i + 1}`, 280, y, 20, C.dim); this.txt(c, `${de(fl(i) * 100)}${PC}`, 430, y, 22, C.ink, 'right'); }
    this.txt(c, lift ? LL('HUB', 'LIFT') : LL('KAMMER', 'CHAMBER'), 238, 196, 19, lift ? C.acc : C.dim); this.txt(c, y0 ? `${de(lift ? y0.liftChamber : y0.chamber[1])} bar` : NA, 430, 196, 21, C.ink, 'right'); this.txt(c, LL('DÜSE', 'NOZZLE'), 238, 226, 19, C.dim); this.txt(c, y0 ? `${thousands(lift ? y0.liftT : y0.nozzleT)} K` : NA, 430, 226, 21, C.ink, 'right');
    this.line(c, [440, 40, 440, 262, 0, 262], C.faint, 2); this.line(c, [440, 262, W, 262], C.faint, 2);
    // Fahrwerk
    this.txt(c, LL('FAHRWERK', 'LANDING GEAR'), 540, 64, 20, C.dim, 'center'); c.strokeStyle = C.line; c.lineWidth = 2; c.beginPath(); c.moveTo(540, 84); c.lineTo(558, 112); c.lineTo(562, 190); c.lineTo(552, 204); c.lineTo(528, 204); c.lineTo(518, 190); c.lineTo(522, 112); c.closePath(); c.stroke(); const g = t.gear, gc = g > 0.99 ? C.ok : g > 0.01 ? C.warn : C.faint; for (const [x, y] of [[504, 116], [576, 116], [496, 190], [584, 190]]) { this.line(c, [540 + (x - 540) * 0.5, y, x, y], gc, 4); c.beginPath(); c.arc(x, y, 11, 0, TAU); if (g > 0.99) { c.fillStyle = gc; c.fill(); } else { c.strokeStyle = g > 0.01 ? gc : C.line; c.lineWidth = 3; c.stroke(); } } this.txt(c, g > 0.99 ? LL('VERRIEGELT', 'LOCKED') : g > 0.01 ? LL('FÄHRT', 'MOVING') : LL('EINGEFAHREN', 'RETRACTED'), 540, 238, 21, g > 0.01 ? gc : C.ink, 'center');
    // Kabine, Strom, Außenhaut
    this.line(c, [217, 270, 217, H - 8], C.faint, 2); this.line(c, [427, 270, 427, H - 8], C.faint, 2);
    const col = (x: number, title: string, rows: [string, string, string, string?][]) => { this.txt(c, title, x, 284, 20, C.dim); rows.forEach(([a, v, u, k], i) => { const y = 320 + i * 40; this.txt(c, a, x, y, 20, C.dim); this.txt(c, u, x + 186, y, 18, C.dim, 'right'); c.font = `400 18px ${MONO}`; this.fit(c, v, x + 180 - c.measureText(u).width, y, 25, 80, k ?? C.ink, 'right'); }); };
    col(16, LL('KABINE', 'CABIN'), [[LL('DRUCK', 'PRESS'), y0 ? de(y0.cabinP, 3) : NA, 'bar'], ['O₂', y0 ? de(y0.ppO2, 1) : NA, 'kPa', y0 && y0.ppO2 < 17 ? C.red : C.ink], ['TEMP', y0 ? de(y0.cabinT, 1) : NA, '°C'], ['CO₂', y0 ? de(y0.co2, 2) : NA, 'kPa', y0 && y0.co2 > 0.7 ? C.warn : C.ink]]);
    col(226, LL('STROM', 'POWER'), [['BUS A', y0 ? de(y0.busA, 1) : NA, 'V'], ['BUS B', y0 ? de(y0.busB, 1) : NA, 'V'], [LL('LAST', 'LOAD'), y0 ? de(y0.load, 1) : NA, 'kW'], [LL('AKKU', 'BATT'), y0 ? de(y0.soc * 100) : NA, '%']]);
    const hot = t.hullTemp ?? t.outsideTemp; col(436, LL('AUSSEN', 'OUTSIDE'), [[LL('DRUCK', 'PRESS'), t.pressure <= 0 ? '0' : t.pressure > 1e3 ? de(t.pressure / 1e5, 2) : t.pressure < 0.01 ? LL('<0,01', '<0.01') : de(t.pressure, t.pressure < 10 ? 2 : 0), t.pressure > 1e3 ? 'bar' : 'Pa'], ['TEMP', thousands(t.outsideTemp - 273.15), '°C'], [LL('HÜLLE', 'HULL'), thousands(hot - 273.15), '°C', hot > 1300 ? C.red : hot > 900 ? C.warn : C.ink], ['g', de(t.gravity, 2), 'm/s²']]);
  }

  // ------------------------------------------------------------------ 3 Oberfläche / Landung
  private surface(t: ShipTelemetry) {
    const c = this.pages[3].ctx, ra = t.radarAlt; this.head(c, LL('OBERFLÄCHE', 'SURFACE'), ra === null ? LL('KEIN RADARECHO', 'NO RADAR ECHO') : t.gear > 0.99 ? LL('LANDEBEREIT', 'READY TO LAND') : LL('FAHRWERK EIN?', 'GEAR NOT DOWN'), ra === null ? C.dim : t.gear > 0.99 ? C.ok : C.warn);
    // Geländeprofil der letzten 30 s
    const x0 = 14, y0 = 54, w = 372, h = 238; this.box(c, x0, y0, w, h, C.faint, 2, '#0a0d0e'); const cur = ra ?? NaN, top = Number.isFinite(cur) ? Math.max(40, cur * 1.35) : 1000; c.save(); c.beginPath(); c.rect(x0, y0, w, h); c.clip(); const st = Math.pow(10, Math.floor(Math.log10(top))) / (top / Math.pow(10, Math.floor(Math.log10(top))) < 2.5 ? 2 : 1), shipY = y0 + 40; const Y = (a: number) => shipY + (a / top) * (h - 62) * 1.3;
    if (Number.isFinite(cur)) { for (let a = st; a < top; a += st) { this.line(c, [x0, Y(a), x0 + w, Y(a)], '#1c2021', 2); this.txt(c, thousands(a), x0 + 8, Y(a) - 11, 17, C.line); } const n = this.hist.length; c.beginPath(); c.moveTo(x0, y0 + h); let any = false; for (let i = 0; i < 120; i++) { const q = this.hist[n - 120 + i]; if (!q || !Number.isFinite(q.r)) continue; const x = x0 + (i / 119) * (w * 0.62), y = Y(q.r - (q.a - t.altitude)); if (!any) c.lineTo(x, y0 + h); c.lineTo(x, y); any = true; } const yg = Y(cur); c.lineTo(x0 + w * 0.62, yg); c.lineTo(x0 + w, yg); c.lineTo(x0 + w, y0 + h); c.closePath(); c.fillStyle = '#2a2620'; c.fill(); c.strokeStyle = C.gnd; c.lineWidth = 3; c.stroke(); this.line(c, [x0 + w * 0.62, shipY + 14, x0 + w * 0.62, yg], C.dim, 2, [6, 6]); }
    else for (let k = 0; k < 7; k++) this.line(c, [x0, y0 + 60 + k * 26, x0 + w, y0 + 60 + k * 26], '#141718', 2);
    const sx = x0 + w * 0.62; c.save(); c.translate(sx, shipY); c.rotate(-t.pitch); c.strokeStyle = C.ink; c.lineWidth = 3; c.fillStyle = '#0a0d0e'; c.beginPath(); c.moveTo(28, 2); c.lineTo(12, -8); c.lineTo(-24, -9); c.lineTo(-26, 7); c.lineTo(18, 8); c.closePath(); c.fill(); c.stroke(); if (t.gear > 0.5) { this.line(c, [12, 8, 17, 18], C.ink, 3); this.line(c, [-18, 8, -24, 18], C.ink, 3); } c.restore();
    const hs = t.hSpeed ?? Math.sqrt(Math.max(0, t.speed ** 2 - t.vSpeed ** 2)), vm = Math.hypot(hs, t.vSpeed), L = vm > 0.05 ? 26 + 46 * Math.min(1, Math.log10(1 + vm) / 3) : 0; if (L) { const ax = (hs / vm) * L, ay = (-t.vSpeed / vm) * L; this.line(c, [sx, shipY, sx + ax, shipY + ay], C.acc, 4); c.fillStyle = C.acc; c.beginPath(); const q = Math.atan2(ay, ax); c.moveTo(sx + ax + 11 * Math.cos(q), shipY + ay + 11 * Math.sin(q)); c.lineTo(sx + ax + 7 * Math.cos(q + 2.2), shipY + ay + 7 * Math.sin(q + 2.2)); c.lineTo(sx + ax + 7 * Math.cos(q - 2.2), shipY + ay + 7 * Math.sin(q - 2.2)); c.fill(); } c.restore();
    // Drift von oben
    const cx = 514, cy = 172, R = 104; c.strokeStyle = C.faint; c.lineWidth = 2; for (const k of [1 / 3, 2 / 3, 1]) { c.beginPath(); c.arc(cx, cy, R * k, 0, TAU); c.stroke(); } this.line(c, [cx - R, cy, cx + R, cy], C.faint, 2); this.line(c, [cx, cy - R, cx, cy + R], C.faint, 2); this.txt(c, 'DRIFT', 404, 64, 19, C.dim); const full = hs < 9 ? 9 : hs < 90 ? 90 : 900; this.txt(c, full < 900 ? `${full} m/s` : '900', W - 12, 64, 18, C.dim, 'right'); if (t.velocityDir) { const az = t.velocityDir.az, k = Math.min(1, hs / full) * R, x = cx + Math.sin(az) * k, y = cy - Math.cos(az) * k; this.line(c, [cx, cy, x, y], C.acc, 5); c.fillStyle = C.acc; c.beginPath(); c.arc(x, y, 8, 0, TAU); c.fill(); } this.line(c, [cx, cy - 14, cx - 9, cy + 11, cx + 9, cy + 11, cx, cy - 14], C.ink, 3);
    // Zahlen
    this.line(c, [0, 306, W, 306], C.faint, 2); const [a, u] = ra === null ? ['––––', 'm'] : fmtDist(ra); this.txt(c, LL('RADARHÖHE', 'RADAR ALT'), 16, 328, 20, C.dim); this.fit(c, a, 190, 376, 62, 176, ra !== null && ra < 100 ? C.acc : C.ink, 'right', true); this.txt(c, u, 198, 390, 24, C.dim); const sink = -t.vSpeed, lim = ra === null ? 1e9 : ra < 50 ? 3 : ra < 300 ? 15 : ra < 1000 ? 40 : ra / 12; const [sv, su] = fmtSpeed(sink), [dv, du] = fmtSpeed(hs); this.val(c, LL('SINKRATE', 'SINK RATE'), sv, su, 262, 328, 170, 38, sink > lim ? C.red : C.ink); this.val(c, LL('SEITENDRIFT', 'DRIFT'), dv, du, 456, 328, 170, 38, ra !== null && ra < 60 && hs > 3 ? C.warn : C.ink);
    const ok = (x: number, s: string, g: boolean, na = false) => { const k = na ? C.line : g ? C.ok : C.warn; this.box(c, x, 446, 146, 36, k, 2, !na && g ? '#15201a' : undefined); this.txt(c, s, x + 73, 465, 21, na ? C.dim : k, 'center'); }; const na = ra === null; ok(14, LL('FAHRWERK', 'GEAR'), t.gear > 0.99, na); ok(169, LL('SINKEN', 'SINK'), sink <= lim, na); ok(324, 'DRIFT', hs < 2 || (ra ?? 0) > 80, na); if (t.slope !== undefined) ok(479, `${LL('HANG', 'SLOPE')} ${de(t.slope * DEG)}°`, t.slope < 0.21, na); else ok(479, LL('LICHT', 'LIGHTS'), t.lights, na);
  }

  // ------------------------------------------------------------------ 4 Mission / Funk
  private mission(t: ShipTelemetry) {
    const c = this.pages[4].ctx; this.head(c, 'MISSION', `${LL('TAG', 'DAY')} ${t.missionDay}`, C.ink); this.fit(c, t.missionDate.toUpperCase(), 16, 74, 34, 390, C.ink, 'left'); this.txt(c, LL('BORDZEIT UTC', "SHIP'S TIME UTC"), 16, 106, 18, C.dim);
    // Lichtlaufzeit: Punkt wandert zur Erde
    const x0 = 24, x1 = 392, y = 148; this.line(c, [x0, y, x1, y], C.line, 2, [4, 8]); c.fillStyle = C.sky; c.beginPath(); c.arc(x0, y, 10, 0, TAU); c.fill(); c.fillStyle = C.acc; c.beginPath(); c.moveTo(x1 + 12, y); c.lineTo(x1 - 7, y - 8); c.lineTo(x1 - 7, y + 8); c.fill(); const f = (this.time / 6) % 1; c.fillStyle = C.ink; c.beginPath(); c.arc(x1 - (x1 - x0) * f, y, 4, 0, TAU); c.fill(); this.txt(c, LL('ERDE', 'EARTH'), 16, 176, 18, C.dim); this.txt(c, `${LL('FUNK EINFACH', 'RADIO ONE-WAY')} ${t.lightDelay < 1 ? '<1 s' : t.lightDelay < 90 ? `${de(t.lightDelay, 1)} s` : fmtTime(t.lightDelay) + (t.lightDelay >= 3600 ? '' : ' min')}`, 402, 176, 20, C.ink, 'right');
    // Pilot
    this.line(c, [424, 40, 424, 194], C.faint, 2); this.txt(c, LL('PULS', 'PULSE'), 440, 64, 19, C.dim); this.txt(c, de(t.heartRate), 626, 70, 38, C.ink, 'right', true); c.beginPath(); for (let i = 0; i <= 92; i++) { const q = (this.beat - (92 - i) / 46) % 1, u = q < 0 ? q + 1 : q; const e = 5 * Math.exp(-(((u - 0.18) / 0.03) ** 2)) - 7 * Math.exp(-(((u - 0.275) / 0.01) ** 2)) + 34 * Math.exp(-(((u - 0.3) / 0.013) ** 2)) - 11 * Math.exp(-(((u - 0.33) / 0.013) ** 2)) + 8 * Math.exp(-(((u - 0.52) / 0.05) ** 2)); const X = 438 + i * 2.03, Y = 134 - e; i ? c.lineTo(X, Y) : c.moveTo(X, Y); } c.strokeStyle = C.ok; c.lineWidth = 3; c.stroke(); this.txt(c, 'O₂', 440, 174, 19, C.dim); this.txt(c, `${de(t.o2 > 1.5 ? t.o2 : t.o2 * 100)}${PC}`, 626, 174, 24, C.ink, 'right');
    // Auftrag
    this.line(c, [0, 194, W, 194], C.faint, 2); this.txt(c, LL('AUFTRAG', 'OBJECTIVE'), 16, 216, 19, C.acc); const L = this.wrap(c, this.objective || LL('Kein aktiver Auftrag. Freies Erkunden.', 'No active objective. Free exploration.'), 604, 31, 3, 700); L.forEach((s, i) => this.txt(c, s, 16, 248 + i * 36, 31, C.ink, 'left', true)); if (this.hint && L.length < 3) { const K = this.wrap(c, this.hint, 604, 22, 1); this.txt(c, K[0], 16, 250 + L.length * 36, 22, C.dim); }
    // letzter Funkspruch
    this.line(c, [0, 358, W, 358], C.faint, 2); this.txt(c, LL('FUNK', 'RADIO'), 16, 380, 19, C.dim); if (this.radio.text) { this.txt(c, this.radio.who.toUpperCase(), 84, 380, 20, C.warn); this.wrap(c, this.radio.text, 604, 22, 4).forEach((s, i) => this.txt(c, s, 16, 406 + i * 24.5, 22, '#cfc8b8')); } else this.txt(c, LL('KEINE NACHRICHT', 'NO MESSAGE'), 84, 380, 20, C.line);
  }
  private wrap(c: CanvasRenderingContext2D, s: string, w: number, px: number, max: number, wt = 400) { c.font = `${wt} ${px}px ${MONO}`; const o: string[] = []; let l = ''; for (const q of s.split(/\s+/)) { const n = l ? l + ' ' + q : q; if (c.measureText(n).width > w && l) { o.push(l); l = q; } else l = n; } if (l) o.push(l); if (o.length > max) { o.length = max; let q = o[max - 1]; while (c.measureText(q + ' …').width > w) q = q.slice(0, q.lastIndexOf(' ')); o[max - 1] = q + ' …'; } return o; }

  // ------------------------------------------------------------------ 5 Horcher
  private horcher(t: ShipTelemetry) {
    const c = this.pages[5].ctx, w = HW, h = HH, k = C.cool; c.fillStyle = '#04090c'; c.fillRect(0, 0, w, h); for (let x = 1; x < 10; x++) this.line(c, [x * 64, 0, x * 64, 292], x === 5 ? '#23343c' : '#122028', 2); for (let y = 1; y < 6; y++) this.line(c, [0, y * 48.7, w, y * 48.7], y === 3 ? '#23343c' : '#122028', 2);
    const s = t.signal; if (s && s.length > 2) { const n = s.length, tr = (lw: number, a: number) => { c.beginPath(); for (let i = 0; i < n; i++) { const x = (i / (n - 1)) * w, y = 146 - clamp(s[i], -1.05, 1.05) * 128; i ? c.lineTo(x, y) : c.moveTo(x, y); } c.globalAlpha = a; c.strokeStyle = k; c.lineWidth = lw; c.stroke(); c.globalAlpha = 1; }; tr(11, 0.14); tr(4, 1); } else { this.line(c, [0, 146, w, 146], k, 3); this.txt(c, LL('EMPFÄNGER AUS', 'RECEIVER OFF'), w / 2, 96, 30, '#5d7986', 'center'); }
    this.line(c, [0, 294, w, 294], '#2b3f48', 3); this.txt(c, LL('PEGEL', 'LEVEL'), 14, 322, 24, '#6f8f9d'); const v = clamp(t.signalStrength, 0, 1); for (let i = 0; i < 16; i++) { c.fillStyle = i < v * 16 ? k : '#14242c'; c.fillRect(112 + i * 19, 308, 14, 28); } this.txt(c, `${de(v * 100)}`, 474, 323, 34, k, 'right', true); this.txt(c, '%', 480, 325, 22, '#6f8f9d');
    const b = t.signalBearing; this.txt(c, LL('PEILUNG', 'BEARING'), 14, 372, 24, '#6f8f9d'); this.txt(c, b ? `${b.az >= 0 ? 'R' : 'L'}${de(Math.abs(b.az) * DEG).padStart(3, '0')}°  ${b.el >= 0 ? LL('H', 'U') : LL('T', 'D')}${de(Math.abs(b.el) * DEG).padStart(2, '0')}°` : '–––', 474, 372, 30, k, 'right'); const X = 570, Y = 348, R = 44; c.strokeStyle = '#2b3f48'; c.lineWidth = 3; c.beginPath(); c.arc(X, Y, R, 0, TAU); c.moveTo(X - R, Y); c.lineTo(X + R, Y); c.moveTo(X, Y - R); c.lineTo(X, Y + R); c.stroke(); if (b) { const m = Math.min(1, Math.hypot(b.az, b.el) / 0.8), q = Math.atan2(b.az, b.el); c.fillStyle = C.acc; c.beginPath(); c.arc(X + Math.sin(q) * m * R, Y - Math.cos(q) * m * R, 8, 0, TAU); c.fill(); }
  }
}
const BODIES_BY: Record<string, { id: string; R: number; mu: number; albedo: [number, number, number] }> = {}; for (const b of (Array.isArray(BODIES) ? BODIES : Object.values(BODIES as any)) as any[]) BODIES_BY[b.name.toLowerCase()] = BODIES_BY[b.id] = b;

// ====================================================================== Lichttechnik und bewegliche Teile
/** Fensterflächen in Cockpitachsen (tools/ship/canopy.json): Ebene (nach außen) und vier Kantenebenen; daraus wird das Sonnenlicht in der Kabine exakt begrenzt. */
const PANES: number[][][] = [
  [[-1.6431, -0.3892, 0.28], [-1.1809, 0.5404, 0.28], [-1.0115, 0.4873, -0.2346], [-1.2726, -0.3892, -0.6937]], [[-1.2164, -0.4113, -0.7955], [-0.9503, 0.4821, -0.3275], [-0.5202, 0.4411, -0.7253], [-0.6381, -0.4113, -1.2875]], [[-0.5394, -0.4124, -1.3252], [-0.4216, 0.4399, -0.763], [0.4216, 0.4399, -0.763], [0.5394, -0.4124, -1.3252]],
  [[0.6381, -0.4113, -1.2875], [0.5202, 0.4411, -0.7253], [0.9503, 0.4821, -0.3275], [1.2164, -0.4113, -0.7955]], [[1.2726, -0.3892, -0.6937], [1.0115, 0.4873, -0.2346], [1.1809, 0.5404, 0.28], [1.6431, -0.3892, 0.28]], [[-0.46, 0.5106, -0.53], [-0.46, 0.588, 0.22], [0.46, 0.588, 0.22], [0.46, 0.5106, -0.53]]];
const paneGLSL = () => { const f = (v: Vector3, d: number) => `vec4(${v.x.toFixed(5)},${v.y.toFixed(5)},${v.z.toFixed(5)},${d.toFixed(5)})`; const pl: string[] = [], ed: string[] = []; for (const q of PANES) { const p = q.map((a) => new Vector3(...(a as [number, number, number]))), ce = p.reduce((s, a) => s.add(a), new Vector3()).multiplyScalar(0.25); const n = p[1].clone().sub(p[0]).cross(p[2].clone().sub(p[0])).normalize(); if (n.dot(ce) < 0) n.negate(); pl.push(f(n, n.dot(p[0]))); for (let i = 0; i < 4; i++) { const a = p[i], m = p[(i + 1) % 4].clone().sub(a).cross(n).normalize(); if (m.dot(ce.clone().sub(a)) < 0) m.negate(); ed.push(f(m, m.dot(a))); } } return `const vec4 cpPl[6]=vec4[6](${pl.join()}); const vec4 cpEd[24]=vec4[24](${ed.join()});`; };
/** Anteil der Sonne, der durch die Scheiben an p kommt */ const WINDOW = `float cpWin(vec3 p){ float w=0.; for(int i=0;i<6;i++){ float c=dot(cpPl[i].xyz,cpSun); if(c<=.01) continue; float t=(cpPl[i].w-dot(cpPl[i].xyz,p))/c; if(t<-.02) continue; vec3 q=p+cpSun*t; float e=9.; for(int k=0;k<4;k++) e=min(e,dot(cpEd[i*4+k].xyz,q)-cpEd[i*4+k].w); float s=.004+.006*max(t,0.); w=max(w,smoothstep(-s,s,e)*mix(.55,.88,smoothstep(.05,.5,c))); } return w; }`;
export interface RigInput {
  /** g.pipeline.refLum: Leuchtdichte einer weißen Fläche in der Sonne am Ort */ refLum: number;
  /** Richtung zur Sonne und Beleuchtungsstärke (U.uSunDir, U.uSunColor), Szenenachsen */ sunDir: Vector3; sunColor: Color;
  /** gefühlte Beschleunigung (ohne Schwerkraft-Freifall) in Schiffsachsen, m/s²; auf dem Boden = g nach oben */ accel?: Vector3;
  /** Steuerausschläge −1..1: x Nicken, y Gieren, z Rollen */ stick?: { x: number; y: number; z: number }; /** Schub 0..1 */ throttle?: number;
}
export type LampName = 'gear' | 'lights' | 'cruise' | 'caution' | 'master';
/** Verdrahtet cockpit.glb: Lichtkarte (R Fensterlicht, G Flutlicht, B Bildschirme), beleuchtete Beschriftung, Lampen, Hebel, Lot. */
export class CockpitRig {
  /** selbsttätige Dimmung: ohne Sonne am Schiff erscheinen Anzeigen und Lampen mit nightDim der Tageshelligkeit */ nightDim = 0.85; private day = -1;
  /** Helligkeiten relativ zu refLum */ flood = 0.08; legends = 0.22; lampLevel = 0.55; glow = 1; readonly floodColor = new Color(1, 0.87, 0.72); readonly lamps: Record<LampName, number> = { gear: 0, lights: 0, cruise: 0, caution: 0, master: 0 };
  readonly nodes: Record<string, Object3D> = {}; private lampMat: Partial<Record<LampName, MeshStandardMaterial>> = {}; private floodMat: MeshStandardMaterial | null = null;
  readonly u = { cpFlood: { value: new Color() }, cpScreen: { value: new Color() }, cpBounce: { value: new Color() }, cpLegend: { value: new Color() }, cpToShip: { value: new Matrix4() }, cpSun: { value: new Vector3(0, 1, 0) }, cpCanopy: { value: new Vector3(0, 0, -1) } };
  private stick = new Vector3(); private thr = 0; private bob = new Vector3(0, -1, 0); private bobV = new Vector3();
  constructor(readonly root: Object3D, readonly screens?: CockpitScreens) {
    const glsl = paneGLSL(); const done = new Set<MeshStandardMaterial>();
    root.traverse((o) => { this.nodes[o.name] = o; const m = o as Mesh; if (!m.isMesh) return; const mat = m.material as MeshStandardMaterial; m.castShadow = !/^(glass|screen|btn|flood|cabin_detail)/.test(o.name); m.receiveShadow = true; for (const t of [mat.map, mat.normalMap, mat.roughnessMap]) if (t) t.anisotropy = 8; const b = /^btn_(\w+)/.exec(mat.name); if (b) this.lampMat[b[1] as LampName] = mat; if (mat.name === 'flood_lamps') this.floodMat = mat; if (mat.name === 'glass') { m.renderOrder = 5; mat.depthWrite = false; } if (mat.aoMap && !done.has(mat)) { done.add(mat); this.patch(mat, glsl); } else if ((b || mat.name === 'flood_lamps') && !done.has(mat)) { done.add(mat); mat.onBeforeCompile = (s) => { Object.assign(s.uniforms, EYE); s.fragmentShader = s.fragmentShader.replace('#include <common>', '#include <common>\n' + EYE_GLSL).replace('#include <emissivemap_fragment>', '#include <emissivemap_fragment>\ntotalEmissiveRadiance*=cpA(1.);'); }; mat.customProgramCacheKey = () => 'cpbtn'; } });
    screens?.attach(root);
  }
  private patch(m: MeshStandardMaterial, glsl: string) {
    m.onBeforeCompile = (s) => {
      Object.assign(s.uniforms, this.u, EYE); s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nvarying vec3 vCp; uniform mat4 cpToShip;').replace('#include <project_vertex>', '#include <project_vertex>\nvCp=(cpToShip*(modelMatrix*vec4(transformed,1.))).xyz;');
      s.fragmentShader = s.fragmentShader.replace('#include <common>', `#include <common>
varying vec3 vCp; uniform mat4 cpToShip; uniform vec3 cpFlood0,cpScreen0,cpBounce,cpLegend0,cpSun,cpCanopy; ${EYE_GLSL}${glsl}
${WINDOW}`)
        .replace('#include <map_fragment>', '#include <map_fragment>\nfloat cpLeg=clamp((1.-diffuseColor.a)*1.34,0.,1.); diffuseColor.a=1.; float cpAe=cpA(1.); vec3 cpFlood=cpFlood0*cpA(.01), cpScreen=cpScreen0*cpAe, cpLegend=cpLegend0*cpA(.4);')
        .replace('#include <emissivemap_fragment>', '#include <emissivemap_fragment>\ntotalEmissiveRadiance*=cpAe; totalEmissiveRadiance+=cpLegend*cpLeg*sampledDiffuseColor.rgb;')
        .replace('#include <lights_fragment_begin>', '#include <lights_fragment_begin>\n{ float w=cpWin(vCp); reflectedLight.directDiffuse*=w; reflectedLight.directSpecular*=w'+(m.name === 'canvas' ? '*.3' : '')+'; }')
        .replace('#include <lights_fragment_maps>', `vec3 cpL=texture2D(aoMap,vAoMapUv).rgb; cpL*=cpL;
#if defined( USE_ENVMAP ) && ( defined( ENVMAP_TYPE_PMREM ) || defined( ENVMAP_TYPE_CUBE_UV ) )
vec3 cpSky=getIBLIrradiance(normalize((viewMatrix*vec4(cpCanopy,0.)).xyz));
#else
vec3 cpSky=vec3(0.);
#endif
irradiance+=cpL.r*(cpSky*1.15+cpBounce)+PI*(cpL.g*cpFlood+cpL.b*cpScreen);
{ vec3 r=mat3(cpToShip)*inverseTransformDirection(reflect(-geometryViewDir,geometryNormal),viewMatrix); float ro=material.roughness; float st=exp(-pow((abs(r.x)-.5)/(.10+.45*ro),2.))*smoothstep(.1,.55,r.y)+.7*exp(-pow((r.y+.15)/(.07+.4*ro),2.))*smoothstep(.1,-.5,r.z); float win=smoothstep(-.45,-.05,r.y)*smoothstep(.6,-.05,r.z);
radiance+=cpFlood*(cpL.g*.55+.05+st*(1.-.65*ro)*(.15+cpL.g))+cpScreen*cpL.b*.5+(cpSky/PI+cpBounce*.12)*(cpL.r*.7+win*min(1.,cpL.r*3.+.12)*(1.-.5*ro)*.8); }`)
        .replace('#include <aomap_fragment>', '');
    };
    m.customProgramCacheKey = () => 'cockpit3' + (m.name === 'canvas' ? 'c' : ''); m.needsUpdate = true;
  }
  /** gemeinsames Spiel: Stoff und Haut der Leute in der Kabine (crew/cabincrew.ts). Dasselbe Licht wie an den Wänden, nur gerechnet statt gebacken: Flutlicht von oben, Bildschirme von vorn unten, Himmel durch die Scheiben, Sonne genau durch die Fenster. suit: Anzug, sein Rucksack bleibt in der Kabine abgelegt */
  person(m: MeshStandardMaterial, suit: boolean) {
    const was = m.onBeforeCompile, own = was !== MeshStandardMaterial.prototype.onBeforeCompile, key = m.customProgramCacheKey; m.onBeforeCompile = (s, r) => {
      if (own) was.call(m, s, r); Object.assign(s.uniforms, this.u, EYE); s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nvarying vec3 vCp; uniform mat4 cpToShip;').replace('#include <project_vertex>', '#include <project_vertex>\nvCp=(cpToShip*(modelMatrix*vec4(transformed,1.))).xyz;');
      s.fragmentShader = s.fragmentShader.replace('#include <common>', `#include <common>
varying vec3 vCp; uniform mat4 cpToShip; uniform vec3 cpFlood,cpScreen,cpBounce,cpSun,cpCanopy; ${EYE_GLSL}${paneGLSL()}
${WINDOW}`).replace('#include <clipping_planes_fragment>', '#include <clipping_planes_fragment>' + (suit ? '\nif(vCb.z>.144&&vCb.y>.98&&length(vCb-vec3(0.,1.685,0.))>.205) discard;' : '')).replace('#include <emissivemap_fragment>', '#include <emissivemap_fragment>\ntotalEmissiveRadiance*=cpA(1.)/max(cpEye.x,1e-6);')
        .replace('#include <lights_fragment_begin>', '#include <lights_fragment_begin>\n{ float w=cpWin(vCp); reflectedLight.directDiffuse*=w; reflectedLight.directSpecular*=w; }')
        .replace('#include <lights_fragment_maps>', `#include <lights_fragment_maps>
{ vec3 N=mat3(cpToShip)*inverseTransformDirection(geometryNormal,viewMatrix), D=vec3(clamp(vCp.x,-.6,.6),-.34,-.74)-vCp; float up=.5+.5*N.y, sc=max(0.,dot(N,normalize(D))*.8+.2)/(.55+dot(D,D)*1.6), fl=.05+.30*up*up+.05*max(0.,N.z), sk=(.10+.24*max(0.,dot(N,normalize(vec3(0.,.55,-.83)))))*smoothstep(1.7,.1,vCp.z);
#if defined( USE_ENVMAP ) && ( defined( ENVMAP_TYPE_PMREM ) || defined( ENVMAP_TYPE_CUBE_UV ) )
vec3 sky=getIBLIrradiance(normalize((viewMatrix*vec4(cpCanopy,0.)).xyz));
#else
vec3 sky=vec3(0.);
#endif
vec3 F=cpFlood*cpA(.01), S=cpScreen*cpA(1.); irradiance=sk*(sky*1.15+cpBounce*1.6)+PI*(fl*F+sc*.8*S);
#ifdef RE_IndirectSpecular
radiance*=.12; radiance+=F*.10+S*sc*.5+sky*.05;
#endif
}`);
    }; m.customProgramCacheKey = () => 'kabine' + (suit ? 1 : 0) + key.call(m); m.needsUpdate = true;
  }
  /** nach dem Setzen der Schiffslage (late) rufen */
  update(dt: number, i: RigInput) {
    const L = i.refLum, r = this.root; r.updateMatrixWorld(); const inv = this.u.cpToShip.value.copy(r.matrixWorld).invert(); this.u.cpSun.value.copy(i.sunDir).transformDirection(inv); this.u.cpCanopy.value.set(0, 0.55, -0.83).transformDirection(r.matrixWorld);
    // Blickrichtungsunabhängiger Rückwurf der Sonne im Innenraum: Summe der Fensterprojektionen
    let k = 0; for (const [x, y, z, a] of PANE_SUM) k += Math.max(0, x * this.u.cpSun.value.x + y * this.u.cpSun.value.y + z * this.u.cpSun.value.z) * a; this.u.cpBounce.value.copy(i.sunColor).multiplyScalar(0.075 * k);
    this.u.cpFlood.value.copy(this.floodColor).multiplyScalar(this.flood); this.u.cpLegend.value.setRGB(1, 0.66, 0.36).multiplyScalar(this.legends); if (this.floodMat) { this.floodMat.emissive.copy(this.floodColor); this.floodMat.emissiveIntensity = this.flood * 0.13; }
    const sl = (i.sunColor.r * 0.2126 + i.sunColor.g * 0.7152 + i.sunColor.b * 0.0722) / Math.max(1e-9, L), dt1 = clamp((sl - 0.1) / 0.9, 0, 1); this.day = this.day < 0 ? dt1 : this.day + (dt1 - this.day) * (1 - Math.exp(-dt * 0.8)); const D = this.nightDim + (1 - this.nightDim) * this.day;
    if (this.screens) { this.screens.setLuminance(D); this.u.cpScreen.value.setRGB(0.55, 0.72, 0.85).multiplyScalar(this.screens.brightness * this.glow * D * 0.32 * clamp(this.screens.power * 1.2, 0, 1)); }
    for (const n in this.lampMat) { const m = this.lampMat[n as LampName]!; m.emissiveIntensity = this.lamps[n as LampName] * this.lampLevel * D; }
    const e = 1 - Math.exp(-dt * 14); if (i.stick) { this.stick.x += (clamp(i.stick.x, -1, 1) - this.stick.x) * e; this.stick.y += (clamp(i.stick.y, -1, 1) - this.stick.y) * e; this.stick.z += (clamp(i.stick.z, -1, 1) - this.stick.z) * e; } this.nodes.stick?.rotation.set(-this.stick.x * 0.26, -this.stick.y * 0.3, -this.stick.z * 0.26); this.thr += ((i.throttle ?? 0) - this.thr) * e; this.nodes.throttle?.rotation.set(-0.42 * this.thr + 0.1, 0, 0);
    this.swing(dt, i.accel);
  }
  /** Lot am Faden: Pendel in der gefühlten Beschleunigung, schwerelos treibt es langsam */
  private swing(dt: number, acc?: Vector3) {
    const p = this.nodes.plumb; if (!p) return; const n = Math.min(6, Math.ceil(dt / 0.012)), h = Math.min(dt, 0.08) / Math.max(1, n), LEN = 0.21; for (let q = 0; q < n; q++) { _a.set(0, 0, 0); if (acc) _a.copy(acc).negate().clampLength(0, 40); _a.addScaledVector(_b.set(0, -1, 0), 0.02); _a.divideScalar(LEN); _a.addScaledVector(this.bob, -_a.dot(this.bob)); this.bobV.addScaledVector(_a, h).multiplyScalar(Math.exp(-h * 0.55)); this.bob.addScaledVector(this.bobV, h).normalize(); this.bobV.addScaledVector(this.bob, -this.bobV.dot(this.bob)); // nicht durch Scheibe und Rahmen
      if (this.bob.y > -0.45) { this.bobV.y *= -0.3; this.bob.y = -0.45; this.bob.normalize(); } if (this.bob.z < -0.62) { this.bobV.z *= -0.35; this.bob.z = -0.62; this.bob.normalize(); } }
    p.quaternion.setFromUnitVectors(_b.set(0, -1, 0), this.bob);
  }
}
const _a = new Vector3(), _b = new Vector3(); const PANE_SUM: [number, number, number, number][] = [[-0.848, 0.421, -0.323, 0.62], [-0.558, 0.509, -0.655, 0.58], [0, 0.551, -0.835, 0.98], [0.558, 0.509, -0.655, 0.58], [0.848, 0.421, -0.323, 0.62], [0, 0.995, -0.103, 0.69]];
