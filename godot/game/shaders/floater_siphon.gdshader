shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Folded siphon under the floaters of Jupiter (floater-siphon in src/entities/creatures/jup_floater.ts): second surface of
// the mesh, VERTEX = angle, 1 … 1.16
#define CR_F0 .012
#define CR_ROUGHNESS .5
#define CR_CLOUDS
#define CR_DOUBLE
#include "flesh.gdshaderinc"
#include "floater_shape.gdshaderinc"

uniform sampler2D tDetail : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tNormal : filter_linear_mipmap_anisotropic, repeat_enable;

varying vec4 vI;
varying vec3 vAV;
varying vec3 vUx;
varying vec3 vUy;
varying vec3 vUz;
varying float vD;

void vertex() {
	float a = VERTEX.x, v = VERTEX.y, b = crBreath(INSTANCE_CUSTOM, v);
	vec3 p = crShape(INSTANCE_CUSTOM, a, v, b);
	vec3 da = crShape(INSTANCE_CUSTOM, a + .008, v, b) - crShape(INSTANCE_CUSTOM, a - .008, v, b);
	vec3 dv = crShape(INSTANCE_CUSTOM, a, v + .004, b) - crShape(INSTANCE_CUSTOM, a, v - .004, b);
	NORMAL = normalize(cross(dv, da));
	VERTEX = p;
	vI = INSTANCE_CUSTOM;
	vAV = vec3(a, (v - 1.) / .16, b);
	mat3 m = mat3(MODELVIEW_MATRIX);
	vD = length(m[0]);
	vUx = m[0] / vD;
	vUy = m[1] / vD;
	vUz = m[2] / vD;
}

void crPaint(inout CrSurface s, vec3 view) {
	float a = vAV.x, t = vAV.y;
	vec2 m = vec2(t * .95, a * .24) * vD;
	vec3 d1 = texture(tDetail, m / 30. + vI.x).rgb, d2 = texture(tDetail, m / 8.).rgb, n1 = texture(tNormal, m / 14.).rgb;
	vec3 Ta = mat3(vUx, vUy, vUz) * vec3(-sin(a), 0., cos(a));
	s.normal = normalize(s.normal + Ta * (n1.y - .5) * .7 + vUy * (n1.x - .5) * .5);
	float nv = clamp(abs(dot(s.normal, view)), .05, 1.);
	float fold = .5 + .5 * sin(a * 9. + 1.6 * sin(a * 2. + vI.x) + 2.5 * t);
	float lip = t + .05 * (crN2(vec2(a * 14., vI.x)) - .5), edge = smoothstep(.90, .985, lip);
	float tau = (.55 * (1. - t) * (1. - t) + .10 + .10 * n1.b) / (.22 + nv) + d1.b * d1.b * .55 + d2.b * d2.b * .25;
	tau += d1.r * .30 * (1. - .6 * t) + fold * .22 * (1. - .5 * t) + edge * .5;
	tau = mix(5., tau, smoothstep(.02, .62, t)) + .25 * (1. - t);
	vec3 col = mix(vec3(.34, .18, .12), vec3(.60, .44, .32), clamp(.15 + .55 * t + .5 * d1.b, 0., 1.));
	s.colour = mix(col, vec3(.72, .56, .42), edge * .5 + d2.g * .4);
	s.cover = (1. - exp(-tau)) * (1. - smoothstep(.985, 1., lip));
	s.thin = .24;
	s.volume = .4;
	s.forward = .08;
	s.wrap = .4;
	s.through = vec3(1., .70, .48);
}
#include "flesh_body.gdshaderinc"
