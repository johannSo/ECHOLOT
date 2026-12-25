import * as THREE from 'three';

/**
 * Camera-facing hair/tube ribbons with analytic anti-aliasing: a strand never gets thinner than ~1.8 px,
 * it fades instead. Needs uniform `uResY` (bindResolution).
 */
export const HAIR_GLSL = /* glsl */`
uniform float uResY;
/** p: centre, d: tangent (object space), side -1..1, r: radius. Returns position, writes coverage (0..1) */
vec3 crHair(vec3 p, vec3 d, float side, float r, out float cover, out vec3 nrm){
  #ifdef USE_INSTANCING
  mat4 modelViewMatrixI = modelViewMatrix * instanceMatrix;
  #define crMV modelViewMatrixI
  #else
  #define crMV modelViewMatrix
  #endif
  vec3 vp = (crMV * vec4(p, 1.0)).xyz;
  vec3 vd = normalize(mat3(crMV) * d + 1e-6);
  vec3 toEye = normalize(-vp);
  vec3 sd = normalize(cross(vd, toEye) + 1e-6);
  float px = max(-vp.z, 0.01) * 2.0 / (projectionMatrix[1][1] * uResY);
  r *= length(crMV[0].xyz); // body units -> metres
  float w = max(r, px * 0.9);
  cover = clamp(r / w, 0.0, 1.0);
  mat3 inv = transpose(mat3(crMV)); float k = 1.0 / dot(inv[0], inv[0]);
  nrm = normalize(inv * toEye);
  return p + inv * (sd * side * w) * k;
}
`;

const v2 = new THREE.Vector2();
export function bindResolution(mesh: THREE.Object3D, u: THREE.IUniform): void {
  mesh.onBeforeRender = (r: THREE.WebGLRenderer) => {
    const rt = r.getRenderTarget();
    u.value = rt ? rt.height : r.getDrawingBufferSize(v2).y;
  };
}
