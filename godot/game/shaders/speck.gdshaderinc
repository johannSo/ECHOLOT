// Light on something small that floats in the water at p (SPECK_GLSL of src/entities/dive/water.ts). Includes what it needs.
#define STD_LIGHT_ONLY
#include "standard.gdshaderinc"
#include "noise.gdshaderinc"
#include "water.gdshaderinc"

float speckHg(float c, float g) {
	float k = 1. + g * g - 2. * g * c;
	return (1. - g * g) / (k * sqrt(k));
}

vec3 speck(vec3 p) {
	float t = length(p);
	vec3 vd = p / max(t, .01), s = vec3(0.);
	for (int i = 0; i < 2; i++) {
		vec3 v = p - (i == 0 ? uLampPos0 : uLampPos1);
		vec2 cone = i == 0 ? uLampCos0 : uLampCos1;
		float r = length(v);
		v /= max(r, .01);
		float k = smoothstep(cone.y, cone.x, dot(v, i == 0 ? uLampDir0 : uLampDir1));
		s += (i == 0 ? uLampCol0 : uLampCol1) * (k * k / (r * r + .2)) * exp(-W_EXT * r) * (.55 + .45 * speckHg(-dot(v, vd), .5));
	}
	for (int i = 0; i < 8; i++) {
		vec4 at = wRow(16 + i);
		vec3 v = p - at.xyz;
		float r2 = dot(v, v);
		s += wRow(24 + i).xyz * (1.4 / (r2 + at.w)) * exp(-W_EXT * sqrt(r2));
	}
	for (int i = 0; i < 3; i++) {
		vec4 shell = wRow(2 + i);
		float d = length(p - shell.xyz) - shell.w;
		s += wRow(5 + i).xyz * 9. * (d > 0. ? exp(-d * d * 2.) : exp(d * .7));
	}
	return s * exp(-W_EXT * t);
}
