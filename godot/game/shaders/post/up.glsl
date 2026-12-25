#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// UP of src/render/pipeline.ts: tent of 3 x 3, added to the next larger step.
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uSrc;
layout(push_constant, std430) uniform Params { vec2 uPx; vec2 pad; };
vec3 s(float x, float y) { return textureLod(uSrc, vUv + vec2(x, y) * uPx, 0.).rgb; }
void main() {
	vec3 c = s(0., 0.) * .25;
	c += (s(-1., -1.) + s(1., -1.) + s(-1., 1.) + s(1., 1.)) * .0625;
	c += (s(1., 0.) + s(-1., 0.) + s(0., 1.) + s(0., -1.)) * .125;
	o = vec4(c, 1.);
}
