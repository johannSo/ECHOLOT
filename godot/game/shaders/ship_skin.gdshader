shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled;
// Hull and mechanics of the ship, whose skin glows after an entry (patch in src/entities/ship/exterior.ts).
#define STD_VERTEX
#define STD_EMIT entryGlow(s.albedo)
#include "turned.gdshaderinc"
varying vec3 vSkinAt;
varying vec3 vSkinNormal;
uniform vec3 uShip;                   // where the ship is in the scene
uniform vec4 uShipTurn = vec4(0., 0., 0., 1.);   // from the scene to the ship
uniform vec3 uFlow = vec3(0., 0., -1.);   // where it drives into the air, in its own axes
uniform vec3 uGlow = vec3(0.);        // light of the skin at its hottest point

vec3 entryGlow(vec3 albedo) {
	if (uGlow.r <= 0.) return vec3(0.);
	float w = dot(normalize(vSkinNormal), uFlow), al = dot(albedo, vec3(.333));
	// Hottest at the stagnation point and at edges, cooler towards the back; joints and light tiles glow less
	float k = smoothstep(.12, 1., w), run = dot(vSkinAt, -uFlow) + 8.5;
	float q = k * k * mix(1., .30, smoothstep(0., 11., run));
	// White blankets, frame of the canopy and fins stay cold
	q *= 1. - smoothstep(.10, .24, al);
	q *= 1. - smoothstep(.35, 1.15, vSkinAt.y);
	vec3 tile = floor(vSkinAt * 4.);
	q *= clamp(sqrt(al / .05), .3, 1.4) * (.55 + .6 * fract(sin(dot(tile, vec3(12.98, 78.2, 37.7))) * 43758.5) * smoothstep(0., .6, q));
	return vec3(q, q * q * .55, q * q * q * .35) * uGlow;
}

#include "standard_body.gdshaderinc"

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vSkinAt = turned(uShipTurn, (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uShip);
	vSkinNormal = turned(uShipTurn, mat3(MODEL_MATRIX) * NORMAL);
}
