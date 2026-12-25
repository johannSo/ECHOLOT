#[compute]
#version 450
// For the check AgxMatchesWeb only: sends colours through the same function as the final stage.
#include "agx.glslinc"
layout(local_size_x = 1) in;
layout(set = 0, binding = 0, std430) buffer Values { vec4 v[]; };   // first the look: contrast, saturation
void main() {
	uint i = gl_GlobalInvocationID.x + 1u;
	v[i].rgb = look(v[i].rgb, vec3(0.), vec3(1.), v[0].x, v[0].y);
}
