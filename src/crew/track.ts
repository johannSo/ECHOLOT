import { Quaternion, Vector3 } from 'three';
/** Ein empfangener Stand: Uhr der Mannschaft (s), Körper, wahre Lage in dessen Achsen. `data` = das ganze Paket */
export interface Sample<T = unknown> { t: number; ref: string | null; pos: Vector3; vel: Vector3; quat: Quaternion; data?: T }
export const newSample = (): Sample => ({ t: 0, ref: null, pos: new Vector3(), vel: new Vector3(), quat: new Quaternion() });
const N = 24, /** weiter wird nie vorausgerechnet, s */ AHEAD = 0.25, /** Ausgleich nach einem Irrtum, s */ BLEND = 0.2, MIN = 0.12, MAX = 0.35;
/** Sprung statt Bewegung: weder von vorn noch von hinten passt der Weg zum Tempo */
const cut = (a: Sample, b: Sample) => { const h = b.t - a.t, lim = Math.max(30, 0.5 * (a.vel.length() + b.vel.length()) * h * 0.6); return _a.copy(a.vel).multiplyScalar(h).add(a.pos).distanceTo(b.pos) > lim && _a.copy(b.vel).multiplyScalar(-h).add(b.pos).distanceTo(a.pos) > lim; };
/** Bahn eines fremden Körpers: Ring aus 24 Ständen, 120 bis 350 ms in der Vergangenheit gezeigt (so viel, wie die Leitung braucht), dazwischen Hermite mit den Geschwindigkeiten (docs/CREW.md 3.8) */
export class Track<T = unknown> {
  private s: Sample<T>[] = []; /** Verzug der Anzeige, s */ delay = 0.2; private late = 0.15; private told = -1e9; private err = new Vector3(); private eq = new Quaternion(); private left = 0; private was: Sample | null = null; /** vorausgerechnet oder nach neuem Stand umgerechnet: Irrtum weich ausgleichen */ private raw = false;
  /** gezeigtes Paar und Anteil: Übriges (Blick, Schalter) nimmt der Aufrufer daraus */ a: Sample<T> | null = null; b: Sample<T> | null = null; k = 0;
  /** neuer Stand; now = Uhr der Mannschaft beim Eintreffen, daraus lernt der Verzug */
  push(s: Sample<T>, now = s.t) { const L = this.s; if (L.length && s.t <= L[L.length - 1].t) return; if (L.length) { const gap = Math.min(0.2, s.t - L[L.length - 1].t), l = now - s.t + gap; this.late = l > this.late ? Math.min(MAX, l) : this.late + (l - this.late) * 0.02; } L.push(s); if (L.length > N) L.shift(); this.raw = true; }
  /** Stand zur Zeit t (Uhr der Mannschaft), gezeigt um den Verzug früher; false = noch nichts da */
  at(t: number, out: Sample): boolean {
    const L = this.s; if (!L.length) return false; const dt = Math.max(0, Math.min(0.1, t - this.told)), want = Math.max(MIN, Math.min(MAX, this.late + 0.02)); this.delay += Math.max(-0.05 * dt, Math.min(0.15 * dt, want - this.delay)); const x = t - this.delay; let i = L.length - 1; while (i > 0 && L[i].t > x) i--; const a = L[i], b = L[i + 1] ?? null; this.a = a; this.b = b; this.k = 0; out.ref = a.ref; out.t = x;
    if (b && b.ref === a.ref && x > a.t && !cut(a, b)) { const h = b.t - a.t, k = (this.k = (x - a.t) / h), k2 = k * k, k3 = k2 * k; out.pos.copy(a.pos).multiplyScalar(2 * k3 - 3 * k2 + 1).addScaledVector(a.vel, (k3 - 2 * k2 + k) * h).addScaledVector(b.pos, 3 * k2 - 2 * k3).addScaledVector(b.vel, (k3 - k2) * h); out.vel.copy(a.vel).lerp(b.vel, k); out.quat.copy(a.quat).slerp(b.quat, k); }
    else { const h = Math.max(0, Math.min(AHEAD, x - a.t)); out.pos.copy(a.pos).addScaledVector(a.vel, h); out.vel.copy(a.vel); out.quat.copy(a.quat); if (x - a.t > AHEAD) out.vel.set(0, 0, 0); }
    // Irrtum: der neue Stand sagt für jetzt etwas anderes als das eben Gezeigte
    const w = this.was; if (this.raw && w && w.ref === out.ref && dt > 0) { _b.copy(w.vel).multiplyScalar(t - this.told).add(w.pos); const d = _a.copy(_b).sub(out.pos).length(), far = Math.max(30, out.vel.length() * 0.3); if (d > far) { this.left = 0; } else if (d > 0.02 + out.vel.length() * dt * 0.25) { this.err.copy(_a); this.eq.copy(out.quat).invert().premultiply(w.quat); this.left = BLEND; } } this.raw = false;
    if (w && w.ref !== out.ref) this.left = 0; if (this.left > 0) { this.left = Math.max(0, this.left - dt); const k = this.left / BLEND; out.pos.addScaledVector(this.err, k * k * (3 - 2 * k)); out.quat.premultiply(_q.identity().slerp(this.eq, k)); } this.told = t; this.was ??= newSample(); this.was.ref = out.ref; this.was.pos.copy(out.pos); this.was.vel.copy(out.vel); this.was.quat.copy(out.quat); return true;
  }
  get last(): Sample<T> | null { return this.s[this.s.length - 1] ?? null; } /** Alter des neuesten Standes */ age(t: number) { return this.s.length ? t - this.last!.t : Infinity; } clear() { this.s.length = 0; this.was = this.a = this.b = null; this.left = 0; }
}
const _a = new Vector3(), _b = new Vector3(), _q = new Quaternion();
