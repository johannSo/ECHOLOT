// Body of the floaters of Jupiter (SHAPE_GLSL in src/entities/creatures/jup_floater.ts). In front of flesh_body.gdshaderinc.
#define CR_VOICES 1
#include "pulse.gdshaderinc"
#include "sstep.gdshaderinc"
uniform float uCrTime;
uniform float uBeat;
uniform float uVoice = 1.;

// a: angle, v: 0 top … 1 mouth, 1 … 1.16 siphon. Radius 1. b: breathing. inst: random number, ribs, delay in beats, age 0…1
vec3 crShape(vec4 inst, float a, float v, float b) {
	float seed = inst.x, nr = inst.y, ph = min(v, 1.) * 3.14159 * .865, x = sin(ph), y = cos(ph);
	y = y < 0. ? y * (.62 + .10 * inst.w) : y * .70;
	// Long folded siphon that hangs from the tucked underside, frayed at the lip
	float t = max(v - 1., 0.) / .16, neck = 1. - pow(max(1. - t, 0.), 2.2);
	float lob = .5 + .5 * sin(a * 5. + 1.2 * sin(a * 2. + seed * 4.));
	y -= t * (.42 + .14 * sin(seed * 3.)) + t * t * (.62 * lob * lob + .10 * sin(a * 3. + seed));
	x -= .30 * neck;
	x += t * t * (.10 - .10 * lob);
	float folds = sin(a * 9. + 1.6 * sin(a * 2. + seed) + 2.5 * t) + .55 * sin(a * 16. - 3. * t + seed);
	x += (.020 * smoothstep(.80, 1.05, v) + .030 * t) * folds + .022 * t * t * (sin(a * 27. + 9. * t - uCrTime * .25) + .6 * sin(a * 41. - 14. * t + uCrTime * .18));
	x *= mix(1., 1. - .14 * b, smoothstep(.85, 1.06, v));   // the siphon closes while breathing out
	// Panels bulge between the ribs; some are slack
	float rp = a * nr / 6.28318 + .55 * sin(a * 2. + seed * 5.) + .26 * sin(a * 5. + seed) + .16 * sin(y * 4. + a * 3. + seed) * smoothstep(.05, .4, v);
	float slack = .6 + .8 * fract(sin((mod(floor(rp), nr) + seed * 13.) * 12.9898) * 43758.5);
	float lobe = pow(max(sin(fract(rp) * 3.14159), 0.), .7);
	float amp = (.024 + .012 * b) * slack * smoothstep(0., .25, v) * (1. - smoothstep(.75, 1., v));
	x += amp * (lobe - .7) * (.35 + x);
	// Growth is never perfectly round: three to five large chambers of gas instead of a ball
	float lb = .5 + .5 * sin(a * (3. + floor(fract(seed * 1.7) * 3.)) + seed * 2. + y * 1.1);
	x *= .95 + .13 * lb * smoothstep(.03, .45, v) * (1. - .6 * smoothstep(.7, 1., v));
	x *= 1. + .035 * sin(a * 2. + seed * 7.) + .02 * sin(a * 3. - seed * 3. + y * 2.5) + .012 * sin(y * 9. + seed);
	x *= 1. - .034 * b * sin(min(v, 1.) * 3.14159);
	y *= 1. + .016 * b;
	vec3 p = vec3(cos(a) * x, y, sin(a) * x);
	float dr = y < -.55 ? y + .55 : 0.;
	p.x += .16 * dr * sin(uCrTime * .11 + seed);
	p.z += .14 * dr * cos(uCrTime * .09 + seed * 2.);
	// Longer than wide, slightly lopsided
	p.x *= 1. + .30 * fract(seed * 3.7);
	p.y += .10 * p.x * sin(seed * 11.) * smoothstep(-.9, .2, y);
	p.x += .07 * (y * y) * sin(seed * 5.) + .02 * sin(uCrTime * .05 + seed);
	p.z += .06 * (y * y) * cos(seed * 9.);
	return p;
}
float crBreath(vec4 inst, float v) { return crPulse(uBeat - inst.z - v * .10) * uVoice; }
