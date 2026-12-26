shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, fog_disabled, shadows_disabled;
// Bubbles of air (Bubbles in src/entities/dive/snow.ts). Point i stands in column i of uBubbles: place and radius, then a
// random number.
#include "speck.gdshaderinc"
uniform sampler2D uBubbles : filter_nearest, repeat_disable;
uniform vec3 uO;
uniform float uPx = 500.;
uniform float uDay;

varying vec3 vC;
varying float vR;

void vertex() {
	vec4 at = texelFetch(uBubbles, ivec2(VERTEX_ID, 0), 0);
	vec3 p = at.xyz + uO, e = mat3(VIEW_MATRIX) * p;
	float px = uPx * at.w / max(-e.z, .1);
	vR = texelFetch(uBubbles, ivec2(VERTEX_ID, 1), 0).x;
	vC = vec3(0.);
	POSITION = vec4(2., 2., -1., 1.);
	POINT_SIZE = clamp(px, 1.5, 60.);
	if (at.w > 0. && e.z < 0.) {
		POSITION = PROJECTION_MATRIX * vec4(e, 1.);
		vC = (speck(p) * .5 + vec3(.1, .3, .4) * uDay) * min(1., px * px / 2.2) * step(.001, at.w);
		vC /= 1. + dot(vC, vec3(.9));
	}
}

void fragment() {
	vec2 q = (POINT_COORD - .5) * 2.;
	q.y *= -(1. + .25 * vR);
	float r = length(q);
	if (r > 1.) discard;
	float rim = smoothstep(.62, .96, r) * sstep(1., .95, r), hi = sstep(.34, 0., length(q - vec2(-.32, .42))), lo = sstep(.5, .1, length(q - vec2(.2, -.5))) * .25;
	ALBEDO = vC * (rim * .75 + hi * 2.2 + lo + .03);
}
