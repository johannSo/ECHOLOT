shader_type spatial;
render_mode blend_mul, unshaded, depth_draw_never, fog_disabled, shadows_disabled, cull_disabled;
// Soft dark spots where soles and body keep the light of the sky away from the ground (contactMesh in src/entities/astronaut.ts).
// Three quads, VERTEX.z = number of the spot.
#include "ground_mark.gdshaderinc"
global uniform vec3 uScene;   // where the camera stands in the scene, see globals.gdshaderinc

uniform vec4 uSpot0;   // place in the axes of the figure, strength
uniform vec4 uSpot1;
uniform vec4 uSpot2;
uniform vec3 uNormal0 = vec3(0., 1., 0.);
uniform vec3 uNormal1 = vec3(0., 1., 0.);
uniform vec3 uNormal2 = vec3(0., 1., 0.);
varying vec2 vQ;
varying float vA;

void vertex() {
	int i = int(VERTEX.z + .5);
	vec4 spot = i == 0 ? uSpot0 : i == 1 ? uSpot1 : uSpot2;
	vec3 n = i == 0 ? uNormal0 : i == 1 ? uNormal1 : uNormal2;
	vec2 size = i == 2 ? vec2(.62, .52) : vec2(.17, .27);
	vec3 x = normalize(cross(n, vec3(0., 0., 1.))), z = cross(x, n);
	vQ = VERTEX.xy;
	vA = spot.w;
	VERTEX = spot.xyz + x * vQ.x * size.x + z * vQ.y * size.y + n * .01;
	vec3 rel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	POSITION = markPosition(PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * rel, 1.), length(rel), .05, .006);
}

void fragment() {
	float r = dot(vQ, vQ);
	if (r > 1.) discard;
	ALBEDO = vec3(1. - (1. - r) * (1. - r) * vA);
}
