// What the two parts of the net fans of Enceladus share (src/entities/creatures/enc_fan.ts). Include after flesh.gdshaderinc.
// A row per fan: turn · place, size · random number, phase of the swaying, delay of the beat · normal of the wall in its axes.
#define CR_VOICES 2
#include "pulse.gdshaderinc"
#include "ring.gdshaderinc"

uniform sampler2D tNormal : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float uFanTime;
uniform float uBeat;
uniform float uGlow = 1.;

vec3 crTurn(vec4 q, vec3 v) { return v + 2. * cross(q.xyz, cross(q.xyz, v) + q.w * v); }

vec3 crSway(vec3 p, float phase) {
	float h = max(p.y, 0.), k = h * h;
	float a = .045 * sin(uFanTime * .52 + phase) + .020 * sin(uFanTime * 1.31 + phase * 2.3 + p.x * 1.5) + .05;
	p.z += k * a + k * .012 * sin(uFanTime * 3.1 + p.x * 6. + phase);
	p.y -= k * a * a * .5;
	return p;
}

// Straw to dusty rose tissue, paler to the rim where it is youngest
vec3 crFanCol(float t, float s, float n) {
	vec3 c = mix(vec3(.23, .085, .060), vec3(.56, .34, .15), smoothstep(.02, .50, t));
	c = mix(c, vec3(.74, .66, .50), smoothstep(.40, 1., t));
	c = mix(c, c * vec3(.88, .80, 1.02), s);
	return c * (.72 + .5 * n);
}
