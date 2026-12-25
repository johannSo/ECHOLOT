shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Rosettes of the choir of Triton close to the player as true threads (choir-near in src/entities/creatures/tri_choir.ts).
// CUSTOM0: direction; CUSTOM1: side −1 or 1, radius, way from the middle, way along the thread. Rows as in choir_far.
#include "globals.gdshaderinc"
#include "sstep.gdshaderinc"
#include "choir.gdshaderinc"
#include "ring.gdshaderinc"
#include "hair.gdshaderinc"

uniform float uChoirTime;

varying vec4 vT;
varying vec2 vS;
varying vec2 vC;
varying vec3 vW;
varying vec3 vI;
varying float vCover;

void vertex() {
	vec4 aA = ringRow(INSTANCE_ID, 0), aB = ringRow(INSTANCE_ID, 1), aT = CUSTOM1;
	float ca = cos(aB.x), sa = sin(aB.x), cover;
	mat3 M = mat3(vec3(ca, 0., sa), vec3(0., 1., 0.), vec3(-sa, 0., ca));
	vec3 l = VERTEX, unused;
	l.y += .010 * sin(uChoirTime * .11 + aB.z * 30. + l.x * 9.) * aT.z;
	vec3 p = aA.xyz + M * l * aA.w;
	vec3 h = crHair(MODELVIEW_MATRIX, abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y, p, M * CUSTOM0.xyz, aT.x, aT.y * (.24 * aA.w + .6), cover, unused);
	vI = vec3(1. - smoothstep(6., 9., length(aA.xz - uP.xz)), aB.z, aA.w);
	vC = aA.xz;
	vT = vec4(aT.x, aT.z, aT.w, aT.y);
	vCover = cover;
	vW = p;
	vec3 s = crOnIce(h);
	vS = s.xz;
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * ((MODEL_MATRIX * vec4(s, 1.)).xyz - uScene), 1.);
}

void fragment() {
	float ice = crIce(vW, vS), z = sqrt(max(0., 1. - vT.x * vT.x)), w = crWave(vC, .10 * vI.y + vT.y * vI.z * .10);
	float bead = pow(.5 + .5 * sin(vT.z * 38. + vI.y * 9.), 6.);
	vec2 off = vW.xz - vC;
	float hub = exp(-dot(off, off) / (vI.z * vI.z * .006));
	float g = (.50 + .65 * vT.y + 1.6 * hub) * (1. - .75 * smoothstep(.55, 1., vT.z)) * (.55 + .45 * z + .6 * bead) * (.012 + w) * uGlow * (.7 + .6 * vI.y);
	float body = .5 + .5 * (1. - z);
	vec3 col = crTone(vT.y) * g * uInt * .62 + vec3(.0016, .0020, .0022) * uBody * body, lv = vW - uLampP;
	float ld = dot(lv, lv) + .3;
	col += vec3(.50, .42, .36) * body * uLampOn * uLampK * smoothstep(.80, .95, dot(lv, uLampD) / sqrt(ld)) / ld;
	float k = vCover * ice * vI.x;
	ALBEDO = col * k;
	ALPHA = (.22 + .25 * body) * k;
}
