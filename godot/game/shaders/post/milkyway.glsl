#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// Milky Way of src/render/sky.ts (Gaia, NASA SVS): a map behind everything. Alpha 0: the sky covers nothing.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uMap;
layout(push_constant, std430) uniform Params { vec4 uTurn; float uLight, pad0, pad1, pad2; };   // uTurn: scene axes to axes of the sky
void main() {
	vec3 p = rayDir(vUv), d = p + 2. * cross(uTurn.xyz, cross(uTurn.xyz, p) + uTurn.w * p);
	vec2 uv = vec2(atan(-d.z, d.x) / 6.2831853 + .5, .5 - asin(clamp(d.y, -1., 1.)) / 3.14159265), dx = dFdx(uv), dy = dFdy(uv);
	dx.x -= floor(dx.x + .5);
	dy.x -= floor(dy.x + .5);
	o = vec4(textureGrad(uMap, uv, dx, dy).rgb * uLight, 0.);
}
