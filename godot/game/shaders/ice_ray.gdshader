shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Measuring beam on the ice: light scattered by the dust of the fountain (BV and BF of src/render/icechunks.ts). Both ends
// are relative to the camera; the place of the node does not matter. VERTEX: x -0.5…0.5 across, y 0…1 along.
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"
uniform vec3 uA;
uniform vec3 uB;
uniform float uT;
uniform float uK;

varying vec2 vQ;
varying float vL;

void vertex() {
	float t = VERTEX.y;
	vec3 p = mix(uA, uB, t * t), s = normalize(cross(uB - uA, p));
	float d = length(p);
	vQ = vec2(VERTEX.x * 2., t);
	vL = t * t * length(uB - uA);
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * (p + s * VERTEX.x * max(.16, d * .0052)), 1.);
}

void fragment() {
	float x = vQ.x * vQ.x, g = exp(-x * 26.) + .16 * exp(-x * 3.2) * (1. - x);
	float n = .55 + .6 * vn2(vec2(vL * .21 - uT * 9., 3.)) + .5 * pow(vn2(vec2(vL * 1.7 + uT * 31., 9.)), 4.);
	ALBEDO = vec3(.36, .84, 1.) * g * n * uRefLum * uK * 1.1 * sstep(0., .10, vQ.y);
}
