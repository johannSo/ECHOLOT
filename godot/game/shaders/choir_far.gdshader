shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_front, fog_disabled, shadows_disabled;
// Rosettes of the choir of Triton as flat pictures (choir-far in src/entities/creatures/tri_choir.ts).
// A row per rosette: place, size · turn, kind, brightness.
#include "globals.gdshaderinc"
#include "sstep.gdshaderinc"
#include "choir.gdshaderinc"
#include "ring.gdshaderinc"

uniform sampler2D tRos : filter_linear_mipmap_anisotropic, repeat_disable;   // core, way from the middle, soft tissue (core/Creatures/ChoirAtlas)

varying vec2 vU;
varying vec2 vS;
varying vec2 vC;
varying vec3 vW;
varying vec3 vI;

void vertex() {
	vec4 aA = ringRow(INSTANCE_ID, 0), aB = ringRow(INSTANCE_ID, 1);
	float ca = cos(aB.x), sa = sin(aB.x);
	vec3 p = aA.xyz + aA.w * vec3(ca * VERTEX.x - sa * VERTEX.z, 0., sa * VERTEX.x + ca * VERTEX.z);
	vI = vec3(smoothstep(6., 9., length(aA.xz - uP.xz)) * sstep(uRad.x, uRad.x * .72, length(aA.xz)), aB.z, aA.w);
	vC = aA.xz;
	vU = vec2((VERTEX.x + .5 + aB.y) / 4., VERTEX.z + .5);
	vW = p;
	vec3 s = crOnIce(p);
	vS = s.xz;
	POSITION = vI.x <= 0. ? vec4(2., 2., -1., 1.) : PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * ((MODEL_MATRIX * vec4(s, 1.)).xyz - uScene), 1.);
}

void fragment() {
	vec3 t = texture(tRos, vU).rgb;
	float ice = crIce(vW, vS), w = crWave(vC, .10 * vI.y + t.g * vI.z * .10);
	vec2 off = vW.xz - vC, rq = off / vI.z;
	float fall = exp(-dot(rq, rq) * 14.), px = fwidth(rq.x) + fwidth(rq.y);
	float core = t.r * mix(1., fall * .8, smoothstep(.02, .10, px)), soft = t.b * fall * sstep(.30, .04, px), hub = exp(-dot(off, off) / (vI.z * vI.z * .004));
	float g = (core * (.55 + .55 * t.g) + soft * .75 + hub * .9) * (.012 + w) * uGlow * (.7 + .6 * vI.y);
	vec3 col = crTone(t.g) * g * uInt * .95 + vec3(.0016, .0020, .0022) * uBody * core;
	ALBEDO = col * ice * vI.x;
	ALPHA = core * .25 * ice * vI.x;
}
