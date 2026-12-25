import { Matrix4, Object3D, Quaternion, Vector3 } from 'three';
import { AU, BODIES, BODY, BodyDef } from './bodies';
import { DEG } from '../core/math';

export const JD_START = 2480825.26; // 1. März 2080, 18:14 TT: Morgen über dem Zentralpazifik, dort beginnt die Handlung
export const SUN_E = 10; // Beleuchtungsstärke bei 1 AE in Szeneneinheiten
const OBL = 23.4392911 * DEG;

/** Äquatorial J2000 (RA/Dec in Grad) → Engine-Trägheitsachsen (X=ekl.x, Y=ekl. Nord, Z=−ekl.y) */
export function raDecToInertial(ra: number, dec: number, out = new Vector3()) {
  const a = ra * DEG, d = dec * DEG, x = Math.cos(d) * Math.cos(a), y = Math.cos(d) * Math.sin(a), z = Math.sin(d);
  const yE = y * Math.cos(OBL) + z * Math.sin(OBL), zE = -y * Math.sin(OBL) + z * Math.cos(OBL);
  return out.set(x, zE, -yE);
}
function kepler(M: number, e: number) { let E = M + e * Math.sin(M); for (let i = 0; i < 6; i++) E -= (E - e * Math.sin(E) - M) / (1 - e * Math.cos(E)); return E; }

/** Weltmodell: Zeit, Ephemeriden, Bezugssystem. Alles in Doubles. */
export class World {
  jd = JD_START;
  ref: BodyDef = BODY.earth;
  /** Kameraposition in Ref-Achsen, Zentrum = Ref-Körper */
  readonly camera = new Vector3();
  /** Richtung zur Sonne in Ref-Achsen vom Ref-Körper aus */
  readonly sunDir = new Vector3(1, 0, 0);
  sunDist = AU;
  private inertPos = new Map<string, Vector3>(); private inertQ = new Map<string, Quaternion>();
  private refPos = new Map<string, Vector3>(); private refQ = new Map<string, Quaternion>();
  private poleQ = new Map<string, Quaternion>();
  /** Trägheitsachsen → Ref-Achsen */
  readonly inertToRef = new Quaternion();
  constructor() { for (const b of BODIES) { this.inertPos.set(b.id, new Vector3()); this.inertQ.set(b.id, new Quaternion()); this.refPos.set(b.id, new Vector3()); this.refQ.set(b.id, new Quaternion()); } this.update(0); }

  /** Position im Trägheitssystem (Sonne = 0) zu einem Zeitpunkt. */
  inertialPosAt(id: string, jd: number, out = new Vector3()): Vector3 {
    const b = BODY[id]; if (!b.orbit) return out.set(0, 0, 0);
    this.orbitLocal(b, jd, out);
    if (b.parent && b.parent !== 'sun') { out.add(this.inertialPosAt(b.parent, jd, new Vector3())); }
    return out;
  }
  private orbitLocal(b: BodyDef, jd: number, out: Vector3): Vector3 {
    const o = b.orbit!, T = (jd - 2451545) / 36525, d = jd - 2451545;
    const a = o.a + (o.da ?? 0) * T, e = o.e + (o.de ?? 0) * T, inc = (o.i + (o.di ?? 0) * T) * DEG, node = (o.node + (o.dnode ?? 0) * T) * DEG, peri = (o.peri + (o.dperi ?? 0) * T) * DEG;
    const L = ((o.L + o.n * d) % 360) * DEG, w = peri - node, Mm = L - peri;
    const E = kepler(Math.atan2(Math.sin(Mm), Math.cos(Mm)), e), x = a * (Math.cos(E) - e), y = a * Math.sqrt(1 - e * e) * Math.sin(E);
    const cw = Math.cos(w), sw = Math.sin(w), cn = Math.cos(node), sn = Math.sin(node), ci = Math.cos(inc), si = Math.sin(inc);
    const X = (cw * cn - sw * sn * ci) * x + (-sw * cn - cw * sn * ci) * y, Y = (cw * sn + sw * cn * ci) * x + (-sw * sn + cw * cn * ci) * y, Z = sw * si * x + cw * si * y;
    out.set(X, Z, -Y);
    if (o.plane === 'equator' && b.parent) out.applyQuaternion(this.poleQuat(b.parent));
    return out;
  }
  /** Dreht +Y (Bahnebenen-Norden) auf den Pol des Körpers; X-Achse = aufsteigender Knoten. */
  private poleQuat(id: string): Quaternion {
    let q = this.poleQ.get(id); if (q) return q;
    const p = BODY[id].pole!; const up = raDecToInertial(p[0], p[1]);
    // Bei Venus/Uranus ist der IAU-Nordpol so definiert, dass die Rotation rückläufig ist (Wd<0): bleibt korrekt.
    const x = raDecToInertial(p[0] + 90, 0), z = new Vector3().crossVectors(x, up).normalize(); x.crossVectors(up, z).normalize();
    q = new Quaternion().setFromRotationMatrix(new Matrix4().makeBasis(x, up, z)); this.poleQ.set(id, q); return q;
  }
  /** körperfest → Trägheit */
  private bodyQuatInertial(b: BodyDef, jd: number, out: Quaternion): Quaternion {
    if (b.locked && b.parent) {
      const toP = this.orbitLocal(b, jd, new Vector3()).negate().normalize(), ahead = this.orbitLocal(b, jd + 0.001 * (360 / b.orbit!.n), new Vector3()).normalize();
      const north = new Vector3().crossVectors(toP.clone().negate(), ahead).normalize(); // Bahnnormale
      const x = toP, z = new Vector3().crossVectors(x, north).normalize(), y = new Vector3().crossVectors(z, x);
      return out.setFromRotationMatrix(new Matrix4().makeBasis(x, y, z));
    }
    const W = (((b.W0 ?? 0) + (b.Wd ?? 0) * (jd - 2451545)) % 360) * DEG;
    return out.copy(this.poleQuat(b.id)).multiply(_q.setFromAxisAngle(_y, W));
  }
  update(dt: number) {
    this.jd += dt / 86400;
    for (const b of BODIES) { this.inertialPosAt(b.id, this.jd, this.inertPos.get(b.id)!); this.bodyQuatInertial(b, this.jd, this.inertQ.get(b.id)!); }
    this.refresh();
  }
  private refresh() {
    this.inertToRef.copy(this.inertQ.get(this.ref.id)!).invert(); const rp = this.inertPos.get(this.ref.id)!;
    for (const b of BODIES) {
      this.refPos.get(b.id)!.copy(this.inertPos.get(b.id)!).sub(rp).applyQuaternion(this.inertToRef);
      this.refQ.get(b.id)!.copy(this.inertToRef).multiply(this.inertQ.get(b.id)!);
    }
    const s = this.refPos.get('sun')!; this.sunDist = Math.max(s.length(), 1e9); this.sunDir.copy(s).normalize();
    if (this.ref.id === 'sun') this.sunDir.copy(this.camera).negate().normalize();
  }
  setRef(id: string) { this.ref = BODY[id]; this.refresh(); }
  /** Position des Körperzentrums in Ref-Achsen */ bodyPos(id: string) { return this.refPos.get(id)!; }
  /** körperfest → Ref-Achsen */ bodyQuat(id: string) { return this.refQ.get(id)!; }
  inertialPos(id: string) { return this.inertPos.get(id)!; }
  inertialQuat(id: string) { return this.inertQ.get(id)!; }
  /** Umrechnung eines Zustands beim Wechsel des Ref-Körpers */
  convert(pos: Vector3, quat: Quaternion | null, vecs: Vector3[], toId: string) {
    const qFrom = this.inertQ.get(this.ref.id)!, pf = this.inertPos.get(this.ref.id)!, qTo = this.inertQ.get(toId)!, pt = this.inertPos.get(toId)!, inv = qTo.clone().invert();
    pos.applyQuaternion(qFrom).add(pf).sub(pt).applyQuaternion(inv);
    const r = inv.clone().multiply(qFrom); if (quat) quat.premultiply(r); for (const v of vecs) v.applyQuaternion(r);
  }
  /** Szenenobjekt kamerarelativ platzieren */
  place(o: Object3D, truePos: Vector3) { o.position.set(truePos.x - this.camera.x, truePos.y - this.camera.y, truePos.z - this.camera.z); return o; }
  rel(truePos: Vector3, out = new Vector3()) { return out.copy(truePos).sub(this.camera); }
  /** Sonnen-Beleuchtungsstärke am Ort (ohne Atmosphäre) */
  sunE(at?: Vector3) { const d = at ? _v.copy(this.refPos.get('sun')!).sub(at).length() : this.sunDist; const k = AU / Math.max(d, 1e9); return SUN_E * k * k; }
  /** Datum als UTC-Date (jd ≈ TT) */
  date() { return new Date((this.jd - 2440587.5) * 86400000); }
  lightDelayToEarth(at: Vector3) { return _v.copy(this.refPos.get('earth')!).sub(at).length() / 299792458; }
}
const _q = new Quaternion(), _y = new Vector3(0, 1, 0), _v = new Vector3();
