#[compute]
#version 450
// Stand-in for the cloud stage: a noisy ball of cloud, marched against the scene depth. oL/oT keep its light and transmission.
#include "common.glslinc"
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 1, rgba16f) writeonly uniform image2D oImg;
layout(set = 0, binding = 2) uniform sampler2D uSrc;
layout(set = 0, binding = 3) uniform sampler2D uDepth;
float h13(vec3 p) { p = fract(p * .1031); p += dot(p, p.zyx + 31.32); return fract((p.x + p.y) * p.z); }
float vn3(vec3 p) { vec3 i = floor(p), f = fract(p); f = f * f * (3. - 2. * f); return mix(mix(mix(h13(i), h13(i + vec3(1, 0, 0)), f.x), mix(h13(i + vec3(0, 1, 0)), h13(i + vec3(1, 1, 0)), f.x), f.y), mix(mix(h13(i + vec3(0, 0, 1)), h13(i + vec3(1, 0, 1)), f.x), mix(h13(i + vec3(0, 1, 1)), h13(i + vec3(1, 1, 1)), f.x), f.y), f.z); }
void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy), s = imageSize(oImg); if (any(greaterThanEqual(p, s))) return;
	vec2 uv = (vec2(p) + .5) / vec2(s); vec4 c = textureLod(uSrc, uv, 0.); vec3 rd = rayDir(uv); float d = texelFetch(uDepth, p, 0).r;
	float tS = d <= 0. ? 1e13 : uNear / d / max(.05, dot(rd, viewAxis()));
	const vec3 C = vec3(0., 40., -300.); const float R = 120.; vec2 h = raySph2(-C, rd, R); float t0 = max(h.x, 0.), t1 = min(h.y, tS), T = 1.; vec3 L = vec3(0.);
	if (h.y > 0. && t1 > t0) { const int N = 24; float dt = (t1 - t0) / float(N); for (int i = 0; i < N; i++) { vec3 q = rd * (t0 + (float(i) + .5) * dt); float k = .02 * smoothstep(.35, .7, vn3(q * .03) * .7 + vn3(q * .09) * .3) * smoothstep(R, R * .6, length(q - C)); float a = exp(-k * dt); L += T * (1. - a) * vec3(1.6, 1.4, 1.2); T *= a; } }
	imageStore(oImg, p, vec4(c.rgb * T + L, c.a));
}
