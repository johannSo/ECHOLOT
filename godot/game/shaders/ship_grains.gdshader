shader_type spatial;
render_mode unshaded, blend_premul_alpha, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;
// Grit thrown by the lift engines, short lines on ballistic paths. GR_V in src/entities/ship/fx.ts.
// VERTEX = random phase, UV and UV2.x = more random numbers, UV2.y = which end of the line.
#include "globals.gdshaderinc"
uniform sampler2D uHistory : filter_linear, repeat_enable;
uniform sampler2D uGround : filter_linear, repeat_disable;
uniform vec3 uOrigin;
uniform vec3 uEast;
uniform vec3 uNormal;
uniform vec3 uSouth;
uniform vec2 uImpact;
uniform vec4 uFlight;    // time, gravity, drag, speed
uniform float uHead;
uniform float uShare = .35;
uniform vec3 uColour;
uniform vec3 uShipPos;
uniform vec3 uShipX;
uniform vec3 uShipY;
uniform vec3 uShipZ;

varying vec4 vLight;

float hash1(float x) { return fract(sin(x * 127.1) * 43758.5453); }
float hull(vec3 w, vec3 L) {
	vec3 size = vec3(3., 1.9, 9.6), q = w - uShipPos, l = L;
	q = vec3(dot(q, uShipX), dot(q, uShipY), dot(q, uShipZ)) / size;
	l = vec3(dot(l, uShipX), dot(l, uShipY), dot(l, uShipZ)) / size;
	return smoothstep(.9, 1.4, length(q + l * max(0., -dot(q, l) / dot(l, l))));
}

void vertex() {
	float end = UV2.y, cycle = uFlight.x / 3. + VERTEX.x, n = floor(cycle), age = fract(cycle) * 3.;
	float s1 = hash1(UV.x + n * .37), s2 = hash1(UV.y + n * .71), s3 = hash1(UV2.x + n * .13);
	float turn = 6.2831853 * s1, v = uFlight.w * (.25 + 1.1 * s2 * s2), rise = .03 + .30 * s3 * s3 * s3;
	float t = max(0., age - end * .028), drag = uFlight.z, e = drag > .01 ? (1. - exp(-drag * t)) / drag : t;
	float r = 1.2 + 2. * hash1(s1 * 9.) + v * cos(rise) * e;
	float y = .05 + v * sin(rise) * e - (drag > .01 ? uFlight.y * (t / drag - e / drag) : .5 * uFlight.y * t * t);
	vec3 p = vec3(cos(turn) * r, y, sin(turn) * r);
	p.y += textureLod(uGround, (p.xz + uImpact) / 128. + .5, 0.).r;
	vec3 w = uOrigin + uEast * p.x + uNormal * p.y + uSouth * p.z;
	float a = textureLod(uHistory, vec2(uHead - min(age, 2.95) / 3.2, .5), 0.).r * step(0., y) * (1. - smoothstep(30., 64., r)) * smoothstep(0., .05, age) * uShare;
	a *= min(1., 14. / length(w)) * (.3 + .7 * hash1(s2 * 5. + floor(uFlight.x * 23. + s1 * 9.) * .5));
	vLight = vec4(uColour * (uSunColor * .5 * hull(w, uSunDir) + uAmbSky) * .6, a * (1. - end * .8));
	POSITION = a > .004 ? PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.) : vec4(2., 2., 2., 1.);
}

void fragment() {
	ALBEDO = vLight.rgb * vLight.a;
	ALPHA = vLight.a * .6;
}
