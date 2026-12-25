#[versions]
single = "";
multisampled = "#define MULTISAMPLED";

#[vertex]
#version 450
// Drops of methane, up to 1 cm: in Titan's air they fall with 1.6 m/s only, and the wind drives them almost level (DROP_V
// in src/render/squall.ts). A box around the camera that wraps around, six points per drop.
#include "common.glslinc"
#include "squall.glslinc"
#include "../sstep.gdshaderinc"
layout(set = 0, binding = 3, std430) readonly buffer Drops { vec4 aR[]; };
layout(location = 0) out vec2 vQ;
layout(location = 1) out vec2 vK;   // strength, distance
const vec2 corners[6] = vec2[](vec2(-1., -1.), vec2(1., -1.), vec2(1., 1.), vec2(-1., -1.), vec2(1., 1.), vec2(-1., 1.));

void main() {
	vec4 r = aR[gl_VertexIndex / 6];
	vec2 at = corners[gl_VertexIndex % 6];
	float box = uDropBox.x;
	vec3 p = (fract(r.xyz - uDropOff.xyz) - .5) * box;
	float d = length(p), sz = (.0032 + .0040 * r.w * r.w) * 2., on = sstep(0., .12, uDropBox.y - fract(r.w * 7.31 + r.x * 3.7));
	vec3 v = uDropVel.xyz * uDropBox.z;
	float l = length(v);
	vec3 ax = l > 1e-5 ? v / l : vec3(0., 1., 0.), sd = normalize(cross(ax, p) + 1e-6);
	float wd = max(sz, d * uDropBox.w);
	vQ = at;
	vK = vec2(on * sstep(box * .5, box * .36, d) * sstep(.35, .9, d) * min(1., sz / wd) * sqrt(sz / (sz + .5 * l)), d);
	p += sd * at.x * wd * .5 + ax * at.y * (l + wd) * .5;
	// The rays of the corners hold the projection: x and y from -1 to 1, rows downwards. Depth is near / z.
	float z = dot(p, uRayZ.xyz);
	gl_Position = vec4(dot(p, uRayX.xyz) / dot(uRayX.xyz, uRayX.xyz), dot(p, uRayY.xyz) / dot(uRayY.xyz, uRayY.xyz), uNear, z);
}

#[fragment]
#version 450
#VERSION_DEFINES
// DROP_F: tests the depth itself, because it is drawn over the haze.
#include "common.glslinc"
#include "squall.glslinc"
#include "../sstep.gdshaderinc"
#define DEPTH_BINDING 2
#include "depth.glslinc"
layout(location = 0) in vec2 vQ;
layout(location = 1) in vec2 vK;
layout(location = 0, index = 0) out vec4 oL;
layout(location = 0, index = 1) out vec4 oT;

void main() {
	float r = dot(vQ, vQ);
	if (r > 1.) discard;
	if (sceneDist(depthAt(ivec2(gl_FragCoord.xy)), rayDir(gl_FragCoord.xy / uSizes.xy)) < vK.y) discard;
	// A ball acts as a lens: the sky stands at the bottom of the drop, and its rim is dark.
	float k = mix(.35, 1.75, sstep(.8, .0, r)), a = vK.x * sstep(1., .55, r);
	oL = vec4(uSqC * k * a, 0.);
	oT = vec4(vec3(1. - a * .85), 1.);
}
