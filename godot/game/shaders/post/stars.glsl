#[vertex]
#version 450
// STAR_V of src/render/sky.ts: stars and planets as points at infinite distance (depth 0).
#include "common.glslinc"
struct Star { vec4 dir; vec4 colour; };   // colour.a = magnitude
layout(set = 0, binding = 1, std430) readonly buffer Stars { Star stars[]; };
layout(push_constant, std430) uniform Params { vec4 uTurn; float uLight, uPx, uTwinkle, pad; };
layout(location = 0) out vec3 vC;
void main() {
	Star s = stars[gl_VertexIndex];
	vec3 p = s.dir.xyz, d = p + 2. * cross(uTurn.xyz, cross(uTurn.xyz, p) + uTurn.w * p);
	gl_Position = vec4(dot(d, uRayX.xyz) / dot(uRayX.xyz, uRayX.xyz), dot(d, uRayY.xyz) / dot(uRayY.xyz, uRayY.xyz), 0., dot(d, uRayZ.xyz));
	// A row without a direction (a planet that is not drawn) would be the point 0 / 0, which some drivers draw in the corner
	if (dot(p, p) < .5) gl_Position = vec4(2., 2., 2., 1.);
	float bright = pow(10., -.4 * s.colour.a);
	// Bright stars grow a little, their energy stays the same
	gl_PointSize = max(clamp(1.15 + 1.1 * pow(bright, .32), 1.2, 4.6) * uPx, 1.6);
	float twinkle = 1. + uTwinkle * sin(uTime * (7. + fract(p.x * 91.) * 9.) + p.y * 400.) * .5;
	vC = s.colour.rgb * pow(bright, .72) * uLight * twinkle;
}

#[fragment]
#version 450
layout(location = 0) in vec3 vC;
layout(location = 0) out vec4 o;
void main() {
	vec2 d = gl_PointCoord * 2. - 1.;
	float r = dot(d, d);
	if (r > 1.) discard;
	o = vec4(vC * exp(-r * 3.6) * (1. - r), 0.);
}
