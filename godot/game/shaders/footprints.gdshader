shader_type spatial;
render_mode blend_mul, depth_draw_never, ambient_light_disabled, specular_disabled, fog_disabled, cull_disabled;
// Prints of boots in the ground: PV and PF of src/entities/footprints.ts. One quad per row of the ring:
// position and side (-1 left, 1 right), direction and strength, normal and time, random number.
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "ring.gdshaderinc"
#include "ground_mark.gdshaderinc"

uniform sampler2D uTex : filter_linear_mipmap_anisotropic, repeat_disable;   // normal, height, coverage
uniform float uT = 0.;
uniform vec2 uLook = vec2(1., 0.);   // moon dust, scattering in ice
uniform vec3 uDist = vec3(1.);       // colour factor of the churned ground around a print

varying vec2 vUv;
varying vec3 vRel;
varying vec3 vT;
varying vec3 vB;
varying vec3 vN;
varying vec2 vS;

const vec2 SIZE = vec2(.25, .44);
const float LOW = -.040, HIGH = .014;

void vertex() {
	vec4 a = ringRow(INSTANCE_ID, 0), b = ringRow(INSTANCE_ID, 1), c = ringRow(INSTANCE_ID, 2), d = ringRow(INSTANCE_ID, 3);
	vN = c.xyz;
	vB = normalize(b.xyz - vN * dot(b.xyz, vN));
	vT = cross(vB, vN);
	vec2 q = VERTEX.xy * 2.1;
	vUv = vec2(a.w > 0. ? q.x : -q.x, q.y) + .5;
	vS = vec2(b.w * smoothstep(0., .12, uT - c.w), d.x);
	vRel = (MODEL_MATRIX * vec4(a.xyz, 1.)).xyz - uScene + vT * q.x * SIZE.x + vB * q.y * SIZE.y + vN * .004;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(vRel + uScene, 1.)).xyz;
	NORMAL = inverse(mat3(MODEL_MATRIX)) * vN;
	POSITION = markPosition(PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * vRel, 1.), length(vRel), .03, .006);
}

float height(vec2 u, float lod) { return mix(LOW, HIGH, textureLod(uTex, u, lod).b); }

void fragment() {
	vLit = vLitSun = vFlat = vFlatSun = vec3(0.);
	vMark = vec3(1., 1., 0.);
	float dist = length(vRel);
	vec3 V = -vRel / dist;
	// Churned ground around the step is darker than the untouched crust: this is how tracks look from afar.
	vec2 hq = (vUv - .5) * vec2(.95, 1.);
	float hn = vn2(vUv * 7. + vS.y * 37.) * .6 + vn2(vUv * 19. + vS.y * 11.) * .4;
	float halo = vS.x * (1. - smoothstep(.42, 1.02, length(hq) * 1.1 + (hn - .5) * .9));
	vHalo = mix(vec3(1.), uDist, halo);

	vec2 dx = dFdx(vUv), dy = dFdy(vUv);
	vec3 T = normalize(vT) * (vS.y < 0. ? -1. : 1.), B = normalize(vB), N0 = normalize(vN);
	vec3 vt = vec3(dot(V, T), dot(V, B), max(dot(V, N0), .2));
	vec2 u = vUv;
	// The sunken part is shifted by up to 8 cm beyond the picture of the relief.
	bool inside = all(lessThanEqual(abs(vUv - .5), .5 + .054 * abs(vt.xy) / vt.z / SIZE));
	float lod = 0.;
	if (inside) {
		vec2 q = dx * vec2(256., 448.), w = dy * vec2(256., 448.);
		lod = max(0., .5 * log2(max(max(dot(q, q), dot(w, w)), 1e-6)) - 1.);
		if (dist < 14.) {
			float z = HIGH;
			vec2 st = -vt.xy / vt.z / SIZE * (.054 / 10.);
			u = vUv - st * 2.6;
			for (int i = 0; i < 10; i++) {
				if (height(u, lod) >= z) break;
				z -= .0054;
				u += st;
			}
		}
		inside = all(lessThanEqual(abs(u - .5), vec2(.496)));
	}
	vec4 t = inside ? textureGrad(uTex, u, dx, dy) : vec4(0.);
	float m = t.a * vS.x;
	if (m < .004) {
		if (!inside && halo < .01) discard;
	} else {
		vec2 nx = t.rg * 2. - 1.;
		vec3 nt = vec3(nx, sqrt(max(.02, 1. - dot(nx, nx)))), N = normalize(T * nt.x + B * nt.y + N0 * nt.z), L = uSunDir;
		float h = mix(LOW, HIGH, t.b), gl = dot(N0, L), self = 1.;
		vec3 lt = vec3(dot(L, T), dot(L, B), gl);
		if (lt.z > .01 && dist < 30.) {   // shadow of the walls inside the print
			vec2 sd = lt.xy / SIZE;
			float tn = min((HIGH - h) / lt.z, .2), j = h12(FRAGCOORD.xy) * .6, pw = .4 * max(length(dy * SIZE), length(dx * SIZE));
			for (int i = 0; i < 12; i++) {
				float s = tn * (float(i) + .25 + j) / 12., over = height(u + sd * s, lod) - (h + lt.z * s + .0004);
				self = min(self, 1. - smoothstep(0., .0016 + s * .012 + pw, over));
			}
		}
		float ao = clamp(1. + h * 16., .45, 1.), up = .5 + .5 * dot(N0, uUp), upN = .5 + .5 * dot(N, uUp);
		vec3 S = uSunColor / ECHO_PI * (gl > -.05 ? 1. : 0.);
		vFlat = uAmbSky * up + uAmbGround * (1. - up);
		vLit = (uAmbSky * upN + uAmbGround * (1. - upN)) * ao;
		vFlatSun = S * markShade(N0, L, V, uLook.x, uLook.y);
		vLitSun = S * (markShade(N, L, V, uLook.x, uLook.y) * self + .05 * max(gl, 0.));   // the last part: light between the walls
		for (int i = 0; i < 2; i++) {
			vec3 l, lamp = lampIrradiance(i, vRel, l) / ECHO_PI;
			vFlat += lamp * markShade(N0, l, V, uLook.x, uLook.y);
			vLit += lamp * markShade(N, l, V, uLook.x, uLook.y);
		}
		vMark = vec3(mix(.93, 1.07, 1. - smoothstep(-.014, -.004, h)), 2.6, m);
	}
	EMISSION = markRatio(0.);
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += markRatio(ATTENUATION) - markRatio(0.);
}
