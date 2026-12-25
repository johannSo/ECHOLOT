#[compute]
#version 450
// T_FRAG of src/render/atmosphere.ts: transmission from a height towards the edge of the atmosphere.
#include "common.glslinc"
#include "air.glslinc"
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 1, rgba16f) writeonly uniform image2D oImg;
void main() {
	vec2 uv = (vec2(gl_GlobalInvocationID.xy) + .5) / vec2(imageSize(oImg));
	float H = sqrt(uRt * uRt - uRg * uRg), rho = H * uv.y, r = sqrt(rho * rho + uRg * uRg);
	float dmin = uRt - r, dmax = rho + H, d = dmin + uv.x * (dmax - dmin);
	float mu = d <= 0. ? 1. : clamp((H * H - rho * rho - d * d) / (2. * r * d), -1., 1.);
	vec3 ro = vec3(0., r, 0.), rd = vec3(sqrt(1. - mu * mu), mu, 0.), od = vec3(0.);
	const int N = 64;
	float dt = d / float(N);
	for (int i = 0; i < N; i++) {
		float h = length(ro + rd * (float(i) + .5) * dt) - uRg;
		vec3 a, b, e;
		medium(max(0., h), a, b, e);
		od += e * dt;
	}
	imageStore(oImg, ivec2(gl_GlobalInvocationID.xy), vec4(exp(-od), 1.));
}
