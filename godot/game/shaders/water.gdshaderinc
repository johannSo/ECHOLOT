// The water of the lake below the ice (PARS of src/entities/dive/water.ts): what it takes away, pressure waves, glowing
// microbes and the four small lights of the dive. Numbers of the frame stand in the rows of a small picture that
// core/World/Lake/LakeRows.cs fills; all materials share it. Positions are relative to the camera, in scene axes; wL = place
// in the axes of the dive. Needs globals and noise.
#define CR_VOICES 1
#include "pulse.gdshaderinc"
#include "sstep.gdshaderinc"
#define wPulse crPulse

uniform sampler2D uWater : filter_nearest, repeat_disable;

const vec3 W_EXT = vec3(.17, .045, .034);   // uWExt, loss per metre

vec4 wRow(int i) { return texelFetch(uWater, ivec2(i, 0), 0); }
vec3 wCamera() { return wRow(0).xyz; }   // uCamL
float wBeat() { return wRow(0).w; }      // uWBeat
vec4 wNereus() { return wRow(1); }       // uNer, w = uAwake
float wTrail() { return wRow(5).w; }     // uTrail

// A pressure wave on surfaces: microbes light up where it passes
vec3 wShell(vec3 p) {
	vec3 s = vec3(0.);
	for (int i = 0; i < 3; i++) {
		vec3 colour = wRow(5 + i).xyz;
		if (colour.g + colour.b <= 0.) continue;
		vec4 shell = wRow(2 + i);
		float d = length(p - shell.xyz) - shell.w;
		s += colour * (d > 0. ? exp(-d * d * 1.4) : exp(d * .28));
	}
	return s;
}

// Glowing turf in the cracks: bright veins, branches, single colonies
float wFilm(vec2 q) {
	vec2 w = q + vec2(vn2(q * .11), vn2(q * .11 + 9.)) * 7.;
	float a = 1. - abs(vn2(w * .16) * 2. - 1.), b = 1. - abs(vn2(w * .47 + 4.) * 2. - 1.), c = vn2(q * 3.1), e = vn2(q * 11.);
	float v = smoothstep(.962, 1., a) + .6 * smoothstep(.96, 1., b) * smoothstep(.55, .9, a);
	float g = smoothstep(.36, .74, e * .55 + vn2(q * 29.) * .45);
	return v * (.4 + 1.3 * c * c) * (.12 + 1.75 * g) + smoothstep(.80, .97, vn2(q * 5.3 + 17.)) * smoothstep(.7, .95, a) * .7;
}

// How far the ice has woken up at a distance from the wreck
float wAwake(float distance_, float awake) { return sstep(awake, awake - 9., distance_); }

// Irradiance of small light i at p: three's PointLight. 0 glow of the nearest animal, 1 stern, 2 wreck, 3 cabin
vec3 wPoint(int i, vec3 p, out vec3 L, out float far) {
	vec4 colour = wRow(12 + i);
	L = vec3(0., 1., 0.);
	far = 0.;
	if (colour.r + colour.g + colour.b <= 0.) return vec3(0.);
	vec4 at = wRow(8 + i);
	vec3 d = at.xyz - p;
	far = length(d);
	if (far >= at.w) return vec3(0.);
	L = d / max(far, 1e-4);
	float k = far / at.w, edge = clamp(1. - k * k * k * k, 0., 1.);
	return colour.rgb * (edge * edge / max(pow(far, colour.w), .01));
}

// Light i at p: 0 and 1 the lamps on the booms, 2 … 5 the small ones; dimmed by the water on its way
const int W_LIGHTS = 6;
vec3 wLight(int i, vec3 p, out vec3 L) {
	float far;
	vec3 light;
	if (i < 2) {
		light = stdLamp(i, p, L);
		far = length((i == 0 ? uLampPos0 : uLampPos1) - p);
	} else light = wPoint(i - 2, p, L, far);
#ifndef W_DRY
	light *= exp(-W_EXT * far);
#endif
	return light;
}
