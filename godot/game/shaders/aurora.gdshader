shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, blend_add, depth_draw_never, cull_disabled;
// VERT and FRAG of src/render/aurora.ts: polar light as three folded curtains on the oval around the magnetic pole, green
// below (oxygen, 558 nm, about 100 km), red above (630 nm, up to 300 km), with rays, only on the night side.
// The mesh (core/World/BodyMeshes) holds the angle around the oval, the height 0…1 and the number of the curtain.
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"
#include "behind_air.gdshaderinc"
#include "turned.gdshaderinc"
uniform vec3 uPole;
uniform vec3 uP1;
uniform vec3 uP2;
uniform vec3 uCamB;
uniform vec3 uSunB;
uniform vec4 uTurn;
uniform float uR = 6.371e6;
uniform float uK;
varying vec3 vC;
varying float vK;

void vertex() {
	float a = VERTEX.x, v = VERTEX.y, band = VERTEX.z, t = uTime * .012;
	vec2 c = vec2(cos(a), sin(a));
	float big = vn2(c * 2.1 + band * 7.3 + t * .6) - .5, mid = vn2(c * 9. + band * 3.1 - t * 1.7) - .5, fine = vn2(c * 46. + band * 5.7 + t * 4.) - .5;
	float th = .375 + .022 * (band - 1.) + big * .075 + mid * .030 + fine * .0085;
	vec3 d = uPole * cos(th) + (uP1 * c.x + uP2 * c.y) * sin(th);
	float h = mix(98e3, 290e3, v * v * .55 + v * .45);
	vec3 up = normalize(d + uPole * .06 * v), p = d * (uR + 98e3) + up * (h - 98e3) - uCamB;
	float night = sstep(-.02, -.22, dot(d, uSunB));
	float midnight = .35 + .65 * smoothstep(.1, .8, -dot(normalize(d - uPole * dot(d, uPole)), normalize(uSunB - uPole * dot(uSunB, uPole) + 1e-4)));
	float act = smoothstep(.30, .75, vn2(c * 3.3 + band * 11. + t * .9));
	vK = night * midnight * (.10 + .9 * act) * (band < .5 ? 1. : band < 1.5 ? .55 : .35);
	vC = vec3(a, v, band);
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * turned(uTurn, p), 1.);
}

void fragment() {
	float a = vC.x, v = vC.y, t = uTime;
	float r1 = vn2(vec2(a * 420. + t * .35, vC.z * 9.)), r2 = vn2(vec2(a * 1700. - t * .8, vC.z * 5. + 3.));
	float ray = .35 + .9 * r1 * r1 + .55 * r2 * r1, len = .35 + .65 * vn2(vec2(a * 150., t * .12 + vC.z));
	float g = smoothstep(0., .035, v) * exp(-v / (.13 * len + .05)), rd = smoothstep(.12, .45, v) * exp(-(v - .12) / (.34 * len)) * .20;
	float low = sstep(.05, 0., v) * smoothstep(0., .02, v) * .3;
	vec3 c = vec3(.10, 1., .36) * g + vec3(1., .12, .16) * rd + vec3(.55, .2, .9) * low;
	ALBEDO = behindAir(c * ray * vK * uK, SCREEN_UV);
}
