shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, fog_disabled, shadows_disabled;
// Fine droplets of the haze close to the visor (second shader of src/entities/creatures/venus_filament.ts).
// VERTEX = random place 0…1 in a box of 7 m that wraps around.
#include "sstep.gdshaderinc"
uniform float uCrTime;
uniform vec3 uP;
uniform vec3 uDrift;

varying float vA;

void vertex() {
	vec3 q = mod(VERTEX * 7. + uDrift * 1.4 + .15 * sin(uCrTime * vec3(.7, .5, .6) + VERTEX.zxy * 40.) - uP + 3.5, 7.) - 3.5;
	VERTEX = uP + q;
	float d = max(-(MODELVIEW_MATRIX * vec4(VERTEX, 1.)).z, .05), s = .0035 * abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y / d;
	POINT_SIZE = clamp(s, 1.5, 14.);
	vA = min(1., s * s / 2.25) * sstep(3.4, 1.8, length(q)) * smoothstep(.25, .6, d) * mix(1., .25, smoothstep(3., 14., s));
}

void fragment() {
	vec2 q = POINT_COORD * 2. - 1.;
	float r = length(q);
	ALBEDO = vec3(.95, .80, .52) * (.75 + .5 * smoothstep(.2, .9, r) * -q.y);
	ALPHA = vA * sstep(1., .6, r) * .5;
}
