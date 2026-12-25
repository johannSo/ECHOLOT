import * as THREE from 'three';
import type { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';

/** Load a GLB and return its meshes as plain float geometries (quantisation and node transforms resolved), by node name. */
export async function loadGeometries(loader: GLTFLoader, url: string): Promise<Record<string, THREE.BufferGeometry>> {
  const gltf = await loader.loadAsync(url); gltf.scene.updateMatrixWorld(true);
  const out: Record<string, THREE.BufferGeometry> = {};
  gltf.scene.traverse((o) => {
    const m = o as THREE.Mesh; if (!m.isMesh) return;
    const g = new THREE.BufferGeometry();
    for (const k in m.geometry.attributes) {
      const a = m.geometry.attributes[k], f = new Float32Array(a.count * a.itemSize);
      for (let i = 0; i < a.count; i++) for (let c = 0; c < a.itemSize; c++) f[i * a.itemSize + c] = a.getComponent(i, c);
      g.setAttribute(k, new THREE.BufferAttribute(f, a.itemSize));
    }
    g.setIndex(m.geometry.index); g.applyMatrix4(m.matrixWorld); g.computeBoundingSphere();
    out[m.name || o.parent!.name] = g; (m.material as THREE.Material).dispose();
  });
  return out;
}
