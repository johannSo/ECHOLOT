import { BufferAttribute, BufferGeometry, Mesh, Object3D, Vector3 } from 'three';
import { markThin, thin } from './csm';
/** Große zusammengefasste, unbewegte Netze (Schollenfelder, Schutt) in räumliche Stücke teilen. Ein Netz über hunderte Meter liegt sonst immer im Blick und in jeder Schattenkaskade und wird stets ganz gezeichnet.
 *  Die Stücke teilen sich die Eckpunktpuffer, nur die Indizes sind eigene. Das ursprüngliche Netz bleibt als Elternteil stehen (Sichtbarkeit, Name, Verweise) und zeichnet selbst nichts mehr. */
export function chunkStatic(root: Object3D, own: (g: BufferGeometry) => unknown, minTris = 12000, minRadius = 45) {
  const big: Mesh[] = []; root.traverse((o) => { const m = o as Mesh, g = m.geometry as BufferGeometry | undefined; if (!m.isMesh || (m as any).isInstancedMesh || (m as any).isSkinnedMesh || (g as any).isInstancedBufferGeometry || Array.isArray(m.material) || (m.material as any).transparent || !m.frustumCulled || m.userData.whole || m.children.length || g!.groups.length || g!.morphAttributes.position || g!.drawRange.count !== Infinity) return; if ((g!.index ?? g!.attributes.position).count < minTris * 3) return; if (!g!.boundingSphere) g!.computeBoundingSphere(); if (g!.boundingSphere!.radius * m.scale.x >= minRadius) big.push(m); });
  for (const m of big) split(m, own);
}
function split(m: Mesh, own: (g: BufferGeometry) => unknown) {
  const g = m.geometry, p = g.attributes.position, ix = g.index, n = (ix ?? p).count, cell = Math.max(26, g.boundingSphere!.radius / 3), by = new Map<number, number[]>(), at = ix ? (i: number) => ix.getX(i) : (i: number) => i;
  for (let i = 0; i < n; i += 3) { const a = at(i), b = at(i + 1), c = at(i + 2), x = (p.getX(a) + p.getX(b) + p.getX(c)) / 3, z = (p.getZ(a) + p.getZ(b) + p.getZ(c)) / 3, k = (Math.floor(x / cell) + 512) * 1024 + Math.floor(z / cell) + 512; let l = by.get(k); if (!l) by.set(k, (l = [])); l.push(a, b, c); }
  if (by.size < 2) return; const wire = thin(g);
  for (const l of by.values()) { const q = new BufferGeometry(); for (const k in g.attributes) q.setAttribute(k, g.attributes[k]); q.setIndex(new BufferAttribute(p.count > 65535 ? new Uint32Array(l) : new Uint16Array(l), 1)); const s = g.boundingSphere!.clone(); s.center.set(0, 0, 0); for (const i of l) s.center.add(_v.fromBufferAttribute(p as BufferAttribute, i)); s.center.divideScalar(l.length); let r = 0; for (const i of l) r = Math.max(r, s.center.distanceToSquared(_v.fromBufferAttribute(p as BufferAttribute, i))); s.radius = Math.sqrt(r); q.boundingSphere = s;
    const c = new Mesh(q, m.material); c.name = m.name; c.castShadow = m.castShadow; c.receiveShadow = m.receiveShadow; c.renderOrder = m.renderOrder; c.layers.mask = m.layers.mask; c.customDepthMaterial = m.customDepthMaterial; c.onBeforeRender = m.onBeforeRender; c.onBeforeShadow = m.onBeforeShadow; c.onAfterShadow = m.onAfterShadow; m.add(c); own(q); markThin(q, wire); }
  m.layers.mask = 0; m.castShadow = false; // Geometrie bleibt unverändert: sie kann einem Modell gehören, das wieder geladen wird, und dient der Begehbarkeit
}
const _v = new Vector3();
