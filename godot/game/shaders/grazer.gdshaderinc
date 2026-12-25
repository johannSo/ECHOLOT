// The ice grazers of Europa (src/entities/creatures/eur_grazer.ts): soft animals that hang from the ceiling (y = 0) by their
// feet. CUSTOM0 = _ARIG of the model: limb, place along it, kind, thickness; INSTANCE_CUSTOM: steps, random number, activity, curl.
#define CR_WATER
#define CR_GLOW
#include "flesh.gdshaderinc"

uniform sampler2D tDetail : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tNormal : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 uPlace = vec4(0., 0., 0., 1.);   // of the node in the model, and its scale

varying vec4 vRig;   // limb, place along it, kind, thickness in m
varying vec3 vP;
varying flat float vSeed;

vec3 crWalk(vec3 p, float id, float w, float kind, vec4 g) {
	float seed = g.y;
	if (kind == 1. && id >= 0.) {
		// The wave runs from the last pair of legs forward
		float seg = floor(id * .5), side = mod(id, 2.), ph = fract(g.x - seg * .145 + side * .5);
		float swing = smoothstep(0., .10, ph) * (1. - smoothstep(.24, .34, ph));
		float x = ph < .30 ? mix(-.5, .5, smoothstep(.02, .30, ph)) : mix(.5, -.5, (ph - .30) / .70), k = w * w;
		p.z += x * .085 * k * g.z;
		p.y -= swing * .045 * k * g.z;
	} else if (kind == 2.) {
		float k = w * w;
		p.x += k * .05 * sin(uTime * .5 + seed * 20. + p.z * 9.);
		p.z += k * .05 * sin(uTime * .37 + seed * 31. + p.x * 20.) - k * .05 * g.z;
	} else if (kind == 3.) {
		p.y -= w * w * .016 * (.5 + .5 * sin(uTime * 2.1 + id * 2.4));
		p.z += w * .012 * sin(uTime * 2.1 + id * 2.4 + 1.2);
	}
	// Peristalsis, and a lazy curl of the whole body
	float body = 1. - w * step(.5, kind);
	vec2 q = vec2(p.x, p.y + .215) * (1. + .030 * body * sin(p.z * 13. - uTime * .9 + seed * 9.));
	p.x = q.x;
	p.y = q.y - .215;
	float c = g.w * .9;
	p.x += c * p.z * p.z;
	p.z -= c * p.z * p.x * .8;
	return p;
}

// Both skin and gut; gut has no limbs. rest and limb are for vP and vRig: only vertex() may write varyings
void crStand(inout vec3 at, inout vec3 n, vec4 rig, vec4 g, bool gut, out vec3 rest, out vec4 limb) {
	float id = floor(rig.x * 16. + .5) - 1., kind = floor(rig.z * 8. + .5);
	rest = at * uPlace.w + uPlace.xyz;
	vec3 p = gut ? crWalk(rest, -1., 0., 0., g) : crWalk(rest, id, rig.y, kind, g);
	p.x *= 1. - .014 * crPulse(wBeat() - .04);
	limb = vec4(id, rig.y, kind, rig.w * .2);
	n.x -= g.w * 1.8 * p.z * n.z;
	n = normalize(n);
	at = p;
}
