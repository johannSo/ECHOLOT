// HGT and LIGHT of src/render/ring.ts: ground below the dust ring of a prospector, and light in its dust.
// core/Game/DustRing.cs samples the heights: 48 directions, 14 radii up to 11.5 m.
#include "globals.gdshaderinc"
#include "sstep.gdshaderinc"
uniform sampler2D uH : hint_default_black, filter_nearest, repeat_disable;
uniform vec3 uCol;        // colour of the dust
uniform float uLit = 1.;  // share of the sun behind the mountains

float ground(float a01, float r) {
	float x = fract(a01) * 48., y = clamp(r / 11.5 * 13., 0., 12.999);
	ivec2 i = ivec2(int(floor(x)), int(floor(y)));
	vec2 f = vec2(fract(x), fract(y));
	ivec2 j = ivec2((i.x + 1) % 48, min(i.y + 1, 13));
	i.x = i.x % 48;
	return mix(mix(texelFetch(uH, i, 0).r, texelFetch(uH, ivec2(j.x, i.y), 0).r, f.x), mix(texelFetch(uH, ivec2(i.x, j.y), 0).r, texelFetch(uH, j, 0).r, f.x), f.y);
}
vec3 dustLight(vec3 rel) {
	vec3 V = normalize(-rel);
	float c = dot(-V, uSunDir), ph = .6 + .9 * pow(.5 + .5 * c, 5.) + .25 * pow(.5 - .5 * c, 3.);
	vec3 E0 = uSunColor * (ph * uLit * .55) + uAmbSky + uAmbGround * .5;
	for (int i = 0; i < 2; i++) {
		vec3 l;
		E0 += lampIrradiance(i, rel, l) * .6;
	}
	return uCol * E0 / 3.14159;
}
