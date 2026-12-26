// CHOIR_GLSL of src/entities/creatures/tri_choir.ts: the wave of light in the choir of Triton, the frost on the ice above it
// and its colours. All places in the axes of the choir; Render/Creatures/TriChoirView sets the uniforms.
// Include after globals.gdshaderinc and sstep.gdshaderinc (surf.gdshaderinc brings both).
#define CR_VOICES 5
#include "flesh_noise.gdshaderinc"
#include "pulse.gdshaderinc"

uniform float uFrostT = .56;
uniform float uBeat;
uniform float uSpeed = 45.;
uniform float uGlow = .5;
uniform float uSurface = .012;
uniform float uAnswer;
uniform float uInt = 1.;
uniform float uLampOn;
uniform float uBody = 1.;
uniform float uLampK = 1.;
uniform vec3 uFront = vec3(-1e4, 10., 0.);   // single front: radius, width, strength
uniform vec3 uP;        // the player; the light runs outwards from there
uniform vec3 uClear;    // no frost in this circle: x, z, radius
uniform vec3 uLampP;
uniform vec3 uLampD = vec3(0., -1., 0.);
uniform vec2 uRad = vec2(110., 1600.);       // radius of the field, and of the glow beyond
uniform vec3 uCam = vec3(0., 1.7, 0.);

float crWave(vec2 xz, float extra) {
	float d = length(xz - uP.xz) / uSpeed + extra, w = crPulse(uBeat - d / 2.400 + 40.), q = (d - extra) * uSpeed - uFront.x;
	float f = q > 0. ? exp(-q * q / (uFront.y * uFront.y)) : .72 * exp(q / (uFront.y * 1.6)) + .28 * exp(q / (uFront.y * 9.));
	return w * w * mix(1., exp(-d * .12), .6 - .25 * uAnswer) + uFront.z * f;
}

float crFrost(vec2 p) {
	float n = crFbm(p * .045 + 3.) + .35 * (crFbm(p * .55) - .5);
	n -= .5 * (1. - smoothstep(uClear.z * .7, uClear.z * 1.6 + .01, length(p - uClear.xy))) * step(.01, uClear.z);
	return smoothstep(uFrostT, uFrostT + .13, n);
}

// Projected onto the ice and 1.6 % closer to the eye: so the ice, which is not transparent, does not hide it
vec3 crOnIce(vec3 p) {
	if (uCam.y > uSurface + .05 && p.y < uSurface) return uCam + (p - uCam) * (uCam.y - uSurface) / (uCam.y - p.y) * .984;
	return p;
}

vec3 crTone(float t) { return mix(vec3(1., .74, .46), vec3(.26, .70, .80), smoothstep(0., .62, t)); }

// Clouded by the way through the ice, hidden by frost
float crIce(vec3 p, vec2 at) { return exp(-max(0., -p.y) * .32) * (1. - .93 * crFrost(at)); }
