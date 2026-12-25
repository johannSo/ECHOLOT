import * as THREE from 'three';

/**
 * Shared living-tissue shading on top of MeshStandardMaterial (all three.js lights, no transmission pass).
 * Tissue is treated as a thin scattering volume:
 *  - colour is premultiplied: `diffuseColor.a` is the optical coverage, silhouettes get denser because the light path is longer
 *  - `cr.thin`  light that passes through from behind (0..1), tinted by `cr.through`
 *  - `cr.volume` 0 = surface-like shading, 1 = isotropic volume scattering
 *  - wet highlights stay unattenuated by coverage; under water F0 is tiny
 */
export interface FleshSpec {
  name: string;
  uniforms?: Record<string, THREE.IUniform>;
  /** attributes, varyings, functions */
  vertexPars?: string;
  /** must assign `vec3 crPos` and `vec3 crNormal` (object space) */
  vertexMain: string;
  fragmentPars?: string;
  /** may change `diffuseColor`, `normal`, `roughnessFactor`, `totalEmissiveRadiance`, `cr.*`. `crV` = view dir, `crNV` = N.V */
  fragmentMain: string;
  /** specular reflectance at normal incidence: water 0.004, air 0.035 */
  f0?: number;
  roughness?: number;
  transparent?: boolean;
  depthWrite?: boolean;
  side?: THREE.Side;
  /** use screen derivatives normals etc. */
  defines?: Record<string, string>;
}

/** Shared medium (water, haze). Extinction per metre and in-scattered radiance; zero = off (engine does volumetrics). */
export interface Medium { extinction: THREE.Vector3; inscatter: THREE.Color }
export const makeMedium = (): Medium => ({ extinction: new THREE.Vector3(0, 0, 0), inscatter: new THREE.Color(0, 0, 0) });

export const NOISE_GLSL = /* glsl */`
float crH1(float n){ return fract(sin(n * 127.1) * 43758.5453); }
float crH2(vec2 p){ vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float crN2(vec2 p){ vec2 i = floor(p), f = fract(p); f = f*f*(3.0-2.0*f);
  return mix(mix(crH2(i), crH2(i+vec2(1,0)), f.x), mix(crH2(i+vec2(0,1)), crH2(i+vec2(1,1)), f.x), f.y); }
float crFbm(vec2 p){ float a = 0.5, s = 0.0; for(int i=0;i<4;i++){ s += a*crN2(p); p = mat2(1.6,1.2,-1.2,1.6)*p + 3.1; a *= 0.5; } return s; }
`;

const LIGHTING = /* glsl */`
float crSpec = 1.0; // coverage of highlights (thin strands)
float crAmbSpec = 1.0; // ambient reflection; 0 if the shader brings its own
struct CrTissue { float thin; float volume; vec3 through; float wrap; float forward; vec3 inner; vec3 innerN; };
// inner / innerN: colour and (view space) outward normal of a lit wall seen through the skin, e.g. the far side of a balloon
CrTissue cr = CrTissue(0.3, 0.3, vec3(1.0), 0.35, 0.6, vec3(0.0), vec3(0.0));
void RE_Direct_Flesh( const in IncidentLight directLight, const in vec3 geometryPosition, const in vec3 geometryNormal, const in vec3 geometryViewDir, const in vec3 geometryClearcoatNormal, const in PhysicalMaterial material, inout ReflectedLight reflectedLight ) {
  vec3 L = directLight.direction;
  float nl = dot(geometryNormal, L);
  float front = saturate((nl + cr.wrap) / (1.0 + cr.wrap));
  front *= mix(front, 1.0, cr.volume);
  front = mix(front, 0.55, cr.volume * 0.7);
  float back = saturate((cr.wrap - nl) / (1.0 + cr.wrap)) * cr.thin;
  float fs = pow(saturate(dot(geometryViewDir, -L)), 5.0) * cr.forward * cr.thin * 2.5;
  vec3 e = directLight.color * RECIPROCAL_PI;
  reflectedLight.directDiffuse += e * material.diffuseColor * (vec3(front) + cr.through * (back + fs));
  reflectedLight.directDiffuse += e * cr.inner * saturate((dot(cr.innerN, L) + 0.2) / 1.2);
  reflectedLight.directSpecular += saturate(nl) * directLight.color * BRDF_GGX(L, geometryViewDir, geometryNormal, material);
}
#undef RE_Direct
#define RE_Direct RE_Direct_Flesh
`;

export function fleshMaterial(spec: FleshSpec, medium: Medium): THREE.MeshStandardMaterial {
  const transparent = spec.transparent ?? true;
  const m = new THREE.MeshStandardMaterial({
    color: 0xffffff, roughness: spec.roughness ?? 0.35, metalness: 0,
    transparent, premultipliedAlpha: transparent, depthWrite: spec.depthWrite ?? !transparent, side: spec.side ?? THREE.FrontSide,
  });
  m.forceSinglePass = true;
  m.name = spec.name;
  if (spec.defines) m.defines = { ...m.defines, ...spec.defines };
  const own: Record<string, THREE.IUniform> = {
    ...(spec.uniforms ?? {}),
    uCrExtinction: { value: medium.extinction }, uCrInscatter: { value: medium.inscatter },
  };
  m.userData.uniforms = own;
  const f0 = (spec.f0 ?? 0.035).toFixed(4);
  m.onBeforeCompile = (sh) => {
    Object.assign(sh.uniforms, own);
    sh.vertexShader = sh.vertexShader
      .replace('#include <common>', '#include <common>\n' + (spec.vertexPars ?? ''))
      .replace('#include <beginnormal_vertex>', `vec3 crPos; vec3 crNormal;\n{\n${spec.vertexMain}\n}\nvec3 objectNormal = crNormal;`)
      .replace('#include <begin_vertex>', 'vec3 transformed = crPos;');
    sh.fragmentShader = sh.fragmentShader
      .replace('#include <common>', '#include <common>\nuniform vec3 uCrExtinction; uniform vec3 uCrInscatter;\n')
      .replace('#include <lights_physical_pars_fragment>', '#include <lights_physical_pars_fragment>\n' + LIGHTING + (spec.fragmentPars ?? ''))
      .replace('#include <normal_fragment_maps>', `
        vec3 crV = normalize(vViewPosition);
        #ifdef DOUBLE_SIDED
        normal = dot(normal, crV) < 0.0 ? -normal : normal;
        #endif
        float crNV = clamp(abs(dot(normal, crV)), 0.02, 1.0);
        {\n${spec.fragmentMain}\n}`)
      .replace('#include <lights_physical_fragment>', `#include <lights_physical_fragment>
        material.specularColor = vec3(${f0}); material.specularColorBlended = vec3(${f0});`)
      .replace('vec3 outgoingLight = totalDiffuse + totalSpecular + totalEmissiveRadiance;', `
        #ifndef OPAQUE
        totalDiffuse *= diffuseColor.a;
        #endif
        vec3 outgoingLight = totalDiffuse + (reflectedLight.directSpecular + reflectedLight.indirectSpecular * crAmbSpec) * crSpec + totalEmissiveRadiance;
        { vec3 crT = exp(-uCrExtinction * length(vViewPosition));
          #ifdef OPAQUE
          outgoingLight = outgoingLight * crT + uCrInscatter * (1.0 - crT);
          #else
          outgoingLight = outgoingLight * crT + uCrInscatter * (1.0 - crT) * diffuseColor.a;
          #endif
        }`)
      .replace('#include <premultiplied_alpha_fragment>', '');
  };
  m.customProgramCacheKey = () => 'flesh:' + spec.name;
  return m;
}

/** Attach a manual bounding sphere so that shader-deformed meshes are culled correctly. */
export function setBounds(o: THREE.Object3D, center: THREE.Vector3, radius: number): void {
  const x = o as THREE.Object3D & { boundingSphere?: THREE.Sphere };
  if (!x.boundingSphere) x.boundingSphere = new THREE.Sphere();
  x.boundingSphere.center.copy(center); x.boundingSphere.radius = radius;
}

/** Growable indexed geometry writer with arbitrary float attributes. */
export class GeoBuilder {
  readonly idx: number[] = [];
  readonly data: Record<string, number[]> = {};
  count = 0;
  constructor(readonly layout: Record<string, number>) { for (const k in layout) this.data[k] = []; }
  vert(v: Record<string, number[]>): number {
    for (const k in this.layout) { const a = v[k]; for (let i = 0; i < this.layout[k]; i++) this.data[k].push(a[i]); }
    return this.count++;
  }
  /** grid (nu+1)x(nv+1); fn returns attributes; wrap closes u with shared indices kept separate for uv seams */
  grid(nu: number, nv: number, fn: (u: number, v: number, i: number, j: number) => Record<string, number[]>, flip = false): void {
    const base = this.count;
    for (let j = 0; j <= nv; j++) for (let i = 0; i <= nu; i++) this.vert(fn(i / nu, j / nv, i, j));
    for (let j = 0; j < nv; j++) for (let i = 0; i < nu; i++) {
      const a = base + j * (nu + 1) + i, b = a + 1, c = a + nu + 1, d = c + 1;
      if (flip) this.idx.push(a, c, b, b, c, d); else this.idx.push(a, b, c, b, d, c);
    }
  }
  build(): THREE.BufferGeometry {
    const g = new THREE.BufferGeometry();
    for (const k in this.layout) g.setAttribute(k, new THREE.BufferAttribute(new Float32Array(this.data[k]), this.layout[k]));
    g.setIndex(this.count > 65535 ? new THREE.BufferAttribute(new Uint32Array(this.idx), 1) : new THREE.BufferAttribute(new Uint16Array(this.idx), 1));
    return g;
  }
}

export async function loadTex(url: string, opts: { srgb?: boolean; repeat?: boolean; aniso?: number } = {}): Promise<THREE.Texture> {
  const t = await new THREE.TextureLoader().loadAsync(url);
  t.colorSpace = opts.srgb ? THREE.SRGBColorSpace : THREE.NoColorSpace;
  if (opts.repeat !== false) t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.anisotropy = opts.aniso ?? 8;
  return t;
}
