shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, cull_back, blend_premul_alpha, depth_draw_always;
// The sea of Ligeia Mare (src/entities/sites/ligeia.ts): methane as smooth as a mirror, rough behind the gust front.
#include "globals.gdshaderinc"
#include "sstep.gdshaderinc"
#include "noise.gdshaderinc"
#include "squall.gdshaderinc"
#include "sky_map.gdshaderinc"

uniform vec4 uSw[3];         // swell: direction, length, height
uniform float uSp[3];        // its speed
uniform vec4 uSt[3];         // waves in the storm: angle to the wind, length, height, speed
uniform float uT = 0.;       // seconds
uniform float uBeat = 0.;    // beats
uniform vec3 uF;             // middle of the film x, z; strength of the ripples around it
uniform vec2 uWd = vec2(1., 0.);   // direction of the wind, axes of the place

varying float vD;    // depth in m
varying vec3 vRel;
varying vec2 vP;     // x, z from the middle of the film
varying float vW;    // share of the storm

vec2 stormDir(int i) {
	float c = cos(uSt[i].x), s = sin(uSt[i].x);
	return mat2(vec2(c, s), vec2(-s, c)) * uWd;
}

void vertex() {
	vec3 p = VERTEX;
	vP = p.xz - uF.xy;
	vRel = (MODEL_MATRIX * vec4(p, 1.)).xyz - uScene;
	float d = length(vRel);
	if (d < 160.) {
		for (int i = 0; i < 3; i++) {
			float k = 6.28318 / uSw[i].z;
			p.y += uSw[i].w * sin(dot(uSw[i].xy, vP) * k - uT * uSp[i] * k) * sstep(160., 60., d);
		}
	}
	float q = sqSide(vRel);
	vW = uSqA.z > .002 ? uSqA.z * sstep(18., -70., q) * smoothstep(-uSqA.w - 130., -uSqA.w + 20., q) : 0.;
	vD = UV.x;
	if (vW > .003 && d < 220.) {
		for (int i = 0; i < 3; i++) {
			float k = 6.28318 / uSt[i].y;
			p.y += vW * uSt[i].z * smoothstep(.02, .8, vD) * sin(dot(stormDir(i), vP) * k - uT * uSt[i].w * k) * sstep(220., 80., d);
		}
	}
	vRel = (MODEL_MATRIX * vec4(p, 1.)).xyz - uScene;
	VERTEX = p;
}

// Slope of small ripples, none where they are smaller than a pixel
vec2 rip(vec2 p, float px) {
	float w = sstep(.25, .05, px);
	if (w <= 0.) return vec2(0.);
	float a = vn2(p);
	return vec2(vn2(p + vec2(.35, 0.)) - a, vn2(p + vec2(0., .35)) - a) * w / .35;
}

void fragment() {
	if (vD < -.05) discard;
	float dist = length(vRel), px = fwidth(vP.x) + fwidth(vP.y);
	vec3 V = -vRel / dist;
	// Swell as in the mesh, above it capillary waves; gusts make parts of the mirror dull
	vec2 s = vec2(0.);
	for (int i = 0; i < 3; i++) {
		float k = 6.28318 / uSw[i].z;
		s += uSw[i].xy * uSw[i].w * k * cos(dot(uSw[i].xy, vP) * k - uT * uSp[i] * k) * sstep(uSw[i].z * .5, uSw[i].z * .12, px);
	}
	float gust = smoothstep(.42, .78, vn2(vP * .017 + uT * .006) * .65 + vn2(vP * vec2(.06, .021) - uT * .011) * .35), sig = mix(.0022, .022, gust);
	// Behind the gust front a rough sea with short waves; crests hardly break (methane is thin, gravity low)
	if (vW > .003) {
		sig = mix(sig, .085, vW);
		for (int i = 0; i < 3; i++) {
			float k = 6.28318 / uSt[i].y;
			vec2 w = stormDir(i);
			s += w * vW * uSt[i].z * k * cos(dot(w, vP) * k - uT * uSt[i].w * k + .8 * vn2(vP * .13)) * sstep(uSt[i].y * .5, uSt[i].y * .12, px) * smoothstep(.02, .8, vD);
		}
	}
	s += sig * (rip(vP * 3.1 + vec2(uT * .7, uT * .3), px * 3.1) + rip(vP * 7.3 - vec2(uT * .5, uT * 1.1), px * 7.3) * .8);
	if (uF.z > .001) {
		float r = length(vP), q = r * 5.2 - uBeat * 6.28318 * 2.;
		s += normalize(vP + 1e-4) * uF.z * .05 * cos(q) * exp(-r / 16.) * (.4 + .6 * pow(.5 + .5 * cos(r * .65 - uBeat * 6.28318), 3.)) * sstep(.6, .15, px);
	}
	vec3 N = normalize(uSkY - uSkX * s.x - uSkZ * s.y);
	float nv = max(max(dot(N, V), 0.), .012 + sig * .9), F = .0142 + .9858 * pow(1. - nv, 5.);
	vec3 L = reflect(-V, N);
	L = normalize(L + uSkY * (sig * .9));
	vec3 sky = skyMap(L);
	// The dark wall stands in the mirror
	if (uSqA.z > .002 && sqSide(vRel) > -20.) {
		vec4 q = squall(vRel, L, 1e12);
		sky = sky * (1. - q.a) + q.rgb;
	}
	sky = mix(sky, uSqC * (.30 + .35 * clamp(dot(L, uSkY), 0., 1.)), vW);
	// Methane: clear over millimetres, deep brown after a metre
	float path = max(vD, 0.) * (1. + 1. / max(.25, sqrt(1. - (1. - nv * nv) / 1.613)));
	vec3 T = exp(-vec3(.75, 1.15, 1.9) * path);
	vec3 body = (uAmbSky + uSunColor * max(dot(uSunDir, uSkY), 0.)) / 3.14159 * vec3(.030, .017, .008) * (1. - T);
	vec3 col = sky * F + body * (1. - F), sd = L - uSunDir;
	float s2 = dot(sd, sd);
	col += uSunColor * F * (9. * exp(-s2 * 45000.) + .12 * exp(-s2 * 500.));   // disc of the sun, already weakened by the haze
	for (int i = 0; i < 2; i++) {
		vec3 l, light = lampIrradiance(i, vRel, l);
		col += light * (pow(max(dot(L, l), 0.), 700.) * 28. * F + .004 * (1. - T));
	}
	float edge = smoothstep(-.012, .012, vD) * sstep(44000., 26000., length(vP));
	ALBEDO = col * edge;
	ALPHA = (1. - (1. - F) * dot(T, vec3(.4, .4, .2))) * edge;
}
