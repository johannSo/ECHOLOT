// Optional shader polish for astronaut.glb. Copy into the game (src/entities) - pure three.js, no dependencies.
import * as THREE from 'three';
export function patchAstronaut(root) {
  root.traverse((o) => {
    if (!o.isMesh) return; const m = o.material;
    if (m.name === 'skin') skin(m); else if (m.name === 'eyes') m.envMapIntensity = 2.4; else if (m.name === 'visor_clear') glass(m, o); else if (m.name === 'visor_gold') { m.envMapIntensity = 1.6; } else if (m.name === 'suit_soft') sheen(m);
  });
}
// cheap subsurface look: wrapped, red shifted terminator + skin F0
export function skin(m) {
  m.onBeforeCompile = (s) => {
    s.fragmentShader = s.fragmentShader.replace('#include <lights_physical_pars_fragment>', `#include <lights_physical_pars_fragment>
      void RE_Direct_Skin( const in IncidentLight directLight, const in vec3 gp, const in vec3 gn, const in vec3 gv, const in vec3 gcn, const in PhysicalMaterial material, inout ReflectedLight reflectedLight ) {
        RE_Direct_Physical( directLight, gp, gn, gv, gcn, material, reflectedLight );
        float nl = dot( gn, directLight.direction ); vec3 w = vec3( .34, .13, .07 );
        vec3 wrap = pow( clamp( ( nl + w ) / ( 1. + w ), 0., 1. ), vec3( 1.35 ) ) - clamp( nl, 0., 1. );
        reflectedLight.directDiffuse += max( wrap, 0. ) * directLight.color * BRDF_Lambert( material.diffuseColor );
      }
      #undef RE_Direct
      #define RE_Direct RE_Direct_Skin`)
      .replace('#include <lights_physical_fragment>', '#include <lights_physical_fragment>\nmaterial.specularColor *= .72;');
  }; m.needsUpdate = true;
}
// fabric: very light fuzz at grazing angles
export function sheen(m) {
  m.onBeforeCompile = (s) => { s.fragmentShader = s.fragmentShader.replace('#include <opaque_fragment>', `float fz = pow( 1. - saturate( dot( normalize( vViewPosition ), normal ) ), 3. ); outgoingLight += ( reflectedLight.directDiffuse + reflectedLight.indirectDiffuse ) * fz * .22;\n#include <opaque_fragment>`); };
  m.needsUpdate = true;
}
// clear bubble: full strength reflections over an almost invisible body
export function glass(m, o) {
  m.transparent = true; m.depthWrite = false; m.premultipliedAlpha = true; m.envMapIntensity = 1.3; if (o) o.renderOrder = 5;
  m.onBeforeCompile = (s) => { s.fragmentShader = s.fragmentShader.replace('#include <opaque_fragment>', `float fr = pow( 1. - saturate( dot( normalize( vViewPosition ), normal ) ), 4. ); vec3 spec = reflectedLight.directSpecular + reflectedLight.indirectSpecular * ( .55 + 2.2 * fr );
      vec3 body = ( reflectedLight.directDiffuse + reflectedLight.indirectDiffuse ) * ( .010 + .10 * fr ); gl_FragColor = vec4( body + spec, clamp( .015 + .22 * fr + max( spec.r, spec.g ) * .2, 0., 1. ) );`).replace('#include <premultiplied_alpha_fragment>', ''); };
  m.needsUpdate = true;
}
// first person: scale the helmet rim so it just frames the picture for any field of view / aspect (designed for 70 deg, 16:9)
export function fitRim(rim, camera, inset = 1) {
  const t = Math.tan(camera.fov * Math.PI / 360) / Math.tan(35 * Math.PI / 180); rim.scale.set(t * camera.aspect / (16 / 9) * inset, t * inset, 1);
}
