import { BufferAttribute, BufferGeometry, Color, Group, Mesh, MeshStandardMaterial, PointLight, Vector3 } from 'three';
import type { Game } from '../../core/game';
import { damp, smoothstep } from '../../core/math';
import { A, fbm } from './layout';
import type { Ceiling } from './ceiling';
import { waterize, W } from './water';
/** Wrack der Sonde Nereus (2049), kopfüber ans Eis gewachsen. Ihr Ping-Licht schlägt im Herztakt; mit der Leuchte wird das Riff um sie warm. */
export class Nereus {
  readonly group = new Group(); readonly pos = new Vector3(); /** Mitte der Sonde */ readonly mid = new Vector3(); readonly light = new PointLight(new Color(1, 0.27, 0.07), 0, 16, 2); private led?: MeshStandardMaterial; private own: { dispose(): void }[] = []; /** Leuchte an? */ on = false; private k = 0; /** Zusatzhelligkeit für die Regie */ boost = 1; private ledL = new Vector3(0.32, -1.88, 0.35);
  async load(g: Game, ceil: Ceiling) {
    const [n, r] = await Promise.all([g.assets.model('props/nereus.glb'), g.assets.model('props/nereus_reef.glb')]); let m0 = ceil.heightAt(A.nereus.x, A.nereus.z); for (let i = 0; i < 12; i++) m0 += ceil.heightAt(A.nereus.x + Math.cos((i / 12) * 6.283) * 2.2, A.nereus.z + Math.sin((i / 12) * 6.283) * 2.2); m0 /= 13; this.pos.set(A.nereus.x, m0 - 0.12, A.nereus.z); /* unter der Decke: die Kruste reicht sichtbar bis hinter die äußersten Zapfen */ this.mid.copy(this.pos).add(_v.set(0.35, -1.7, 0.2));
    const colony = 'float nz=vn3((vWr+uCamL)*3.1), tp=smoothstep(.62,.9,vn3((vWr+uCamL)*13.)); float be=wPulse(uWBeat-distance(wL,uNer)*.02), aw=smoothstep(0.,14.,uAwake); wGlow+=mix(vec3(.05,.48,.60),vec3(.20,.62,.40),nz)*tp*(.10*uTrail*(.5+.8*be)+aw*(.10+1.1*be))+vec3(.12,.6,.65)*wShell(vWr)*(.05+tp);';
    for (const s of [n.scene, r.scene]) { const o = s.clone(true), kill: Mesh[] = []; o.traverse((q) => { const m = q as Mesh; if (!m.isMesh) return; if (/^collider/.test(m.name)) { kill.push(m); return; } const src = m.material as MeshStandardMaterial, c = src.clone(); this.own.push(c); c.envMapIntensity = 0.55; if (src.name === 'ping_led') { this.led = c; waterize(c, { key: 'ping' }); } else waterize(c, { key: src.name, sss: src.name === 'nereus' ? undefined : [0.02, 0.03, 0.025], glow: src.name === 'nereus' ? 'wGlow+=vec3(.12,.6,.65)*wShell(vWr)*.05;' : colony }); m.material = c; if (s === r.scene) { m.geometry = this.settle(m.geometry, ceil, m0); this.own.push(m.geometry); } m.castShadow = m.receiveShadow = src.name !== 'ping_led'; }); kill.forEach((m) => m.removeFromParent()); this.group.add(o); }
    const l = this.group.getObjectByName('ping_led'); if (l) this.ledL.copy(l.position); W.uNer.value.copy(this.mid); this.group.add(this.light);
  }
  /** Riff an die Decke schmiegen: der Kopf folgt ihrem Relief, der Krustensaum läuft unregelmäßig aus. Eigene Kopie, das Modell ist geteilt */
  private settle(src: BufferGeometry, ceil: Ceiling, m0: number): BufferGeometry {
    const g = src.clone(), P = src.getAttribute('position'), a = new Float32Array(P.count * 3); for (let i = 0; i < P.count; i++) { const x = P.getX(i), y = P.getY(i), z = P.getZ(i), w = smoothstep(-0.8, 0, y); a[i * 3] = x; a[i * 3 + 1] = w > 0 ? y + w * (ceil.heightAt(this.pos.x + x, this.pos.z + z) - m0 + 0.13 * fbm(x * 0.9 + 5, z * 0.9 + 2, 3) * smoothstep(1.6, 2.6, Math.hypot(x, z))) : y; a[i * 3 + 2] = z; }
    g.setAttribute('position', new BufferAttribute(a, 3)); g.computeBoundingSphere(); g.boundingBox = null; return g;
  }
  /** beat 0..1 Hüllkurve des Pings */
  update(dt: number, beat: number, cam: Vector3) {
    this.k = damp(this.k, this.on ? 1 : 0, 1.2, dt); const e = (0.25 + 0.75 * this.k) * this.boost, p = 0.04 + beat; if (this.led) { this.led.emissive.setRGB(1, 0.42, 0.12); this.led.emissiveIntensity = 14 * p * e; }
    this.light.position.copy(this.ledL).add(_v.set(-0.9, -0.5, 1.9)); this.light.intensity = (26 * this.k + 85 * beat * (0.1 + 0.9 * this.k)) * (0.6 + 0.4 * this.boost); /* warm gegen das Blaugrün: das Wrack ist die Hauptfigur */ const b = W.uBio.value[0]; b.set(this.pos.x + this.ledL.x - cam.x, this.pos.y + this.ledL.y - cam.y, this.pos.z + this.ledL.z - cam.z, 0.05); W.uBioC.value[0].setRGB(1, 0.2, 0.03).multiplyScalar(4.2 * p * e) /* röter als die Lampe: das Wasser nimmt es unterwegs weg */;
  }
  dispose() { this.own.forEach((o) => o.dispose()); this.group.clear(); }
}
const _v = new Vector3();
