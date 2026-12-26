shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Threads adrift in the haze of Venus (src/entities/creatures/venus_filament.ts): hollow, filled with hydrogen, a swarm in a
// box around the player that wraps around. VERTEX = side -1…1, place along the thread 0…1. Rows of the ring: place in the box
// and random number | direction and length | radius, curl, width of the tangle, random number (core/Creatures/Filaments.cs).
#define CR_F0 .035
#define CR_ROUGHNESS .28
#define CR_DOUBLE
#include "flesh.gdshaderinc"
#include "hair.gdshaderinc"
#include "sstep.gdshaderinc"
#include "ring.gdshaderinc"

uniform sampler2D tNormal : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float uCrTime;
uniform float uBox = 18.;
uniform float uAmount;       // share of the threads that are there
uniform float uFree = .35;   // free space around the eye (cabin)
uniform vec3 uP;             // player
uniform vec3 uDrift;

varying vec4 vT;
varying vec2 vShown;         // cover, share that has faded in
varying vec3 vNrm;
varying vec3 vSide;

vec3 crRot(vec3 v, vec3 k, float a) { return v * cos(a) + cross(k, v) * sin(a) + k * dot(k, v) * (1. - cos(a)); }

// Middle line: slow travelling bends on top of a loose helix; almost keeps its length
vec3 crThread(float s, vec4 aA, vec4 aB, vec4 aC) {
	float L = aB.w, curl = aC.y, sd = aA.w * 40. + aC.w * 90., x = s - .5, t = uCrTime;
	vec3 d = aB.xyz, e = normalize(cross(d, vec3(.21, .93, .31))), f = cross(d, e);
	float w1 = 2.6 * curl, w2 = 5.7 * curl, w3 = 11. + 6. * curl;
	vec3 p = d * x * L * (1. - .16 * min(curl, 2.5));
	p += e * L * (.17 * sin(x * w1 + sd + t * .21) + .055 * sin(x * w2 - t * .37 + sd * 1.7) + .013 * sin(x * w3 + t * .6 + sd * 2.3));
	p += f * L * (.15 * cos(x * w1 * 1.13 + sd * .7 - t * .17) + .050 * cos(x * w2 * .91 + t * .31 + sd) + .012 * sin(x * w3 * 1.1 - t * .5 + sd * 3.1));
	if (aC.z > 0.) {   // tangle: smooth loops with loose ends
		float h = aC.w * 60., k = L * 1.9, wide = 1. + 1.6 * pow(abs(x) * 2., 4.) * fract(h);
		p = aC.z * wide * vec3(sin(x * k * 1.00 + h + t * .05), .75 * sin(x * k * 1.31 + h * 1.7), sin(x * k * .83 + h * 2.9 - t * .04));
		p += .12 * aC.z * vec3(sin(x * k * 3.1 + h), cos(x * k * 2.7 + h), sin(x * k * 3.7));
	}
	// Eddies turn every thread as a whole
	return crRot(p, normalize(vec3(sin(sd), 1.3, cos(sd))), t * .05 * (aC.z > 0. ? 1. : 1. + aC.w));
}

void vertex() {
	vec4 aA = ringRow(INSTANCE_ID, 0), aB = ringRow(INSTANCE_ID, 1), aC = ringRow(INSTANCE_ID, 2);
	float sd = aA.w * 40., s = VERTEX.y, side = VERTEX.x;
	vec3 o = aA.xyz + uDrift * (.75 + .5 * aA.w) + vec3(sin(uCrTime * .23 + sd), .6 * sin(uCrTime * .31 + sd * 2.), cos(uCrTime * .19 + sd * 3.)) * .35;
	vec3 c0 = mod(o - uP + uBox * .5, uBox) - uBox * .5, p = crThread(s, aA, aB, aC), d = normalize(crThread(s + .01, aA, aB, aC) - crThread(s - .01, aA, aB, aC));
	float far = length(c0);
	float shown = sstep(uBox * .5, uBox * .36, far) * smoothstep(uFree, uFree + .55 + .25 * uFree, far) * smoothstep(0., .12, uAmount * 1.12 - fract(aA.w * 7.31 + aC.w * 3.7));
	float taper = smoothstep(0., .04, s) * sstep(1., .94, s), rad = aC.x * (.35 + .65 * taper) * step(.001, shown), cover;
	vec3 nn;
	VERTEX = crHair(MODELVIEW_MATRIX, abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y, uP + c0 + p, d, side, rad, cover, nn);
	NORMAL = nn;
	vShown = vec2(cover, shown);
	vNrm = normalize(mat3(MODELVIEW_MATRIX) * nn);
	vSide = normalize(cross(normalize(mat3(MODELVIEW_MATRIX) * d), vNrm));
	vT = vec4(side, s * aB.w, aA.w * 13. + aC.w * 7., aC.x);
}

void crPaint(inout CrSurface s, vec3 view) {
	float x = clamp(vT.x, -1., 1.), z = sqrt(max(0., 1. - x * x));
	s.normal = normalize(normalize(vNrm) * z + normalize(vSide) * x);
	float cells = vT.y / (vT.w * 4.6) + vT.z;
	cells += .55 * sin(cells * .73 + vT.z) + .3 * sin(cells * .31);
	float ce = fract(cells), h = crH1(floor(cells) + floor(vT.z)), fw = clamp(fwidth(cells) * 1.4, 0., 1.);
	float wallNear = min(ce, 1. - ce) / .07;
	float sept = mix(exp(-wallNear * wallNear), .16, fw);                    // cross walls carry the pigment
	float grain = texture(tNormal, vec2(vT.y * 9., x * .10 + vT.z)).b;
	float gas = mix(1., .72, step(.45, h) * (1. - fw));                      // chambers filled with gas are clear
	float wall = .16 / (z + .10) * .9, pig = (.55 + .9 * grain) * gas * mix(1., 1.3, smoothstep(.3, .8, crN2(vec2(vT.y * 2., vT.z))));
	float tau = wall * 1.1 + sept * .75 * (.4 + .6 * z) + pig * z * 1.15;
	vec3 col = mix(vec3(.060, .030, .010), vec3(.014, .008, .005), clamp(sept * .6 + pig * .55, 0., 1.));
	// Beads of sulphuric acid
	float bc = vT.y * 38. + vT.z * 5., bh = crH1(floor(bc) + 3.), across = x - (bh - .5) * .7;
	float bead = sstep(.42, .30, length(vec2((fract(bc) - .5) / 38. / vT.w, across))) * step(.82, bh) * (1. - smoothstep(.12, .45, fwidth(bc)));
	s.normal = normalize(mix(s.normal, normalize(vNrm + vSide * across * 2.), bead * .8));
	s.roughness = mix(.34, .06, bead);
	s.colour = mix(col, vec3(.30, .22, .1), bead * .4);
	s.cover = (1. - exp(-tau)) * vShown.x * vShown.y;
	s.spec = vShown.x * vShown.y * (.35 + .65 * bead);
	s.ambSpec = .25;
	s.thin = .6;
	s.volume = .3;
	s.through = vec3(1., .55, .2);
	s.forward = .7;
}
#include "flesh_body.gdshaderinc"
