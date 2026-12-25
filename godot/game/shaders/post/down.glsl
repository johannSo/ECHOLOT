#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// DOWN of src/render/pipeline.ts: half the size with 13 samples. The first step weighs down single bright pixels.
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uSrc;
layout(push_constant, std430) uniform Params { vec2 uPx; float uFirst; float pad; };
vec3 s(float x, float y) {
	vec3 c = max(textureLod(uSrc, vUv + vec2(x, y) * uPx, 0.).rgb, 0.);
	if (uFirst > 0.) {
		c = min(c, vec3(6e4));
		c /= 1. + max(c.r, max(c.g, c.b)) * uFirst;
	}
	return c;
}
void main() {
	vec3 c = s(0., 0.) * .125;
	c += (s(-2., -2.) + s(2., -2.) + s(-2., 2.) + s(2., 2.)) * .03125;
	c += (s(0., -2.) + s(0., 2.) + s(-2., 0.) + s(2., 0.)) * .0625;
	c += (s(-1., -1.) + s(1., -1.) + s(-1., 1.) + s(1., 1.)) * .125;
	if (uFirst > 0.) c /= max(1e-4, 1. - min(.9999, max(c.r, max(c.g, c.b)) * uFirst));
	o = vec4(c, 1.);
}
