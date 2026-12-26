shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Tentacles and arms of the floaters of Jupiter (floater-arms in src/entities/creatures/jup_floater.ts). VERTEX = angle,
// place along the strand 0…1, side −1…1. CUSTOM0 = length, radius, random number, 1 = arm.
#define CR_F0 .006
#define CR_ROUGHNESS .8
#define CR_CLOUDS
#define CR_DOUBLE
#include "flesh.gdshaderinc"
#include "floater_shape.gdshaderinc"
#include "hair.gdshaderinc"

varying vec4 vA;
varying vec3 vH;
varying float vCov;

vec3 strand(vec4 inst, vec4 aA, float az, float t) {
	float from = aA.w > .5 ? .985 : (aA.z < .45 ? 1.13 : .985 + .05 * fract(aA.z * 17.));
	vec3 p = crShape(inst, az, from, 0.) * vec3(.98, .995, .98);
	float s = t * aA.x, w = 1. - exp(-s * 1.4), lag = uCrTime * .16 - s * 1.5 + inst.x * 3.;   // slow wave that runs down
	float pull = crPulse(uBeat - inst.z - .16 - s * .22) * uVoice;
	p += vec3(cos(az), 0., sin(az)) * (.10 * w + .10 * s * aA.z);
	p.y -= s * (1. - .018 * pull);
	p.x += w * (.20 * sin(lag) + .07 * sin(lag * 2.3 + aA.z * 20.)) + .030 * s * sin(s * 5. - uCrTime * .23 + aA.z * 50.);
	p.z += w * (.16 * cos(lag * .83 + 1.) + .07 * sin(lag * 1.9 + aA.z * 31.)) + .030 * s * cos(s * 4.3 - uCrTime * .2 + aA.z * 70.);
	return p;
}

void vertex() {
	float t = VERTEX.y, side = VERTEX.z;
	vec4 aA = CUSTOM0;
	vec3 p0 = strand(INSTANCE_CUSTOM, aA, VERTEX.x, t), p1 = strand(INSTANCE_CUSTOM, aA, VERTEX.x, t + .012), n;
	float rad = aA.y * (aA.w > .5 ? (1. - .7 * t) * (.35 + .65 * smoothstep(0., .2, t)) : 1.25 * (1. - .8 * t)), cover;
	VERTEX = crHair(MODELVIEW_MATRIX, abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y, p0, p1 - p0, side, rad, cover, n);
	NORMAL = n;
	vCov = cover;
	vA = aA;
	vH = vec3(side, t * aA.x, t);
}

void crPaint(inout CrSurface s, vec3 view) {
	float x = vH.x, along = vH.y, al;
	vec3 col;
	if (vA.w > .5) {   // arm: a cord of muscle with hundreds of fine threads at its sides
		float ax = abs(x), wx = fwidth(x), cw = .055 + .015 * sin(along * 90.);
		float cordA = (1. - smoothstep(cw, max(cw * 1.4, cw + wx * 1.2), ax)) * min(1., cw * 2.2 / max(wx, .001));
		float k = along * 130. + ax * 5. * (.6 + vA.z) + vA.z * 40., th = abs(fract(k) - .5) * 2.;
		float lenT = .45 + .55 * crH1(floor(k) + step(0., x) * 57.), aa = clamp(fwidth(k) * 1.5, 0., 1.);
		float threads = mix(smoothstep(.62, .95, th), .24, aa) * (1. - smoothstep(lenT * .75, lenT, ax));
		al = max(cordA * .96, threads * .58 * (1. - ax));
		col = mix(vec3(.42, .20, .14), vec3(.24, .060, .045), cordA * (.5 + .5 * sin(along * 46.)));
	} else {
		al = .9 * (1. - .4 * x * x);
		col = mix(vec3(.24, .085, .060), vec3(.42, .26, .18), vH.z);
	}
	s.colour = col;
	s.cover = al * vCov * (1. - smoothstep(.75, 1., vH.z)) * smoothstep(0., .02, vH.z);
	s.thin = .5;
	s.volume = .6;
	s.forward = .15;
	s.through = vec3(1., .80, .62);
}
#include "flesh_body.gdshaderinc"
