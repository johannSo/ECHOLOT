#[compute]
#version 450
// SKY_FRAG of src/render/atmosphere.ts without flattening and the Titan special cases.
#include "common.glslinc"
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 1, rgba16f) writeonly uniform image2D oL;
layout(set = 0, binding = 2, rgba16f) writeonly uniform image2D oT;
layout(set = 0, binding = 3) uniform sampler2D uDepth;
layout(set = 0, binding = 4) uniform sampler2D uTlut;
layout(set = 0, binding = 5) uniform sampler2D uMlut;
vec3 sunT(float r, float mu) { float s = sqrt(max(0., 1. - (uRg / r) * (uRg / r))); return textureLod(uTlut, tUv(r, mu), 0.).rgb * smoothstep(-.012, .012, mu + s); }
vec3 msLut(float r, float mu) { return textureLod(uMlut, vec2(mu * .5 + .5, clamp((r - uRg) / (uRt - uRg), 0., 1.)), 0.).rgb; }
float ign(vec2 p) { return fract(52.9829189 * fract(dot(p, vec2(.06711056, .00583715)))); }
void main() {
	ivec2 px = ivec2(gl_GlobalInvocationID.xy), lo = imageSize(oL); if (any(greaterThanEqual(px, lo))) return;
	vec2 uv = (vec2(px) + .5) / vec2(lo); vec3 rd = rayDir(uv), ro = uCamNear.xyz;
	float d = textureLod(uDepth, uv + .25 / vec2(textureSize(uDepth, 0)), 0.).r;
	float tScene = d <= 0. ? 1e12 : uNear / d / max(.05, dot(rd, viewAxis()));
	vec4 none = vec4(0., 0., 0., 1.);
	vec2 sp = raySph2(ro, rd, uRt); if (sp.y <= 0.) { imageStore(oL, px, vec4(0.)); imageStore(oT, px, vec4(1.)); return; }
	float t0 = max(0., sp.x), t1 = min(sp.y, tScene), tg = length(ro) < uRg ? -1. : raySph(ro, rd, uRg - uRg * 2e-4);
	if (tg > 0.) { if (tScene > 1e11) t1 = min(t1, tg); else if (tScene > tg * .965) t1 = mix(t1, min(sp.y, tg), smoothstep(5e4, 3e5, tg)); }
	if (t1 <= t0) { imageStore(oL, px, vec4(0.)); imageStore(oT, px, vec4(1.)); return; }
	float c = dot(rd, uSunDir), pr = phR(c), pm = phM(c, uMieAbsG.w); vec3 T = vec3(1.), L = vec3(0.);
	float j = sp.x > 0. ? .5 : ign(vec2(px) + .5); bool dn = sp.x > 0. && t1 < sp.y * .999; int N = int(uMisc.x); float len = t1 - t0, prev = 0.;
	for (int i = 0; i < N; i++) {
		float a = (float(i) + 1.) / float(N), s1 = sp.x < 0. ? a * a : dn ? 1. - (1. - a) * (1. - a) : a, mid = mix(prev, s1, .3 + .4 * j), dt = (s1 - prev) * len;
		vec3 p = ro + rd * (t0 + mid * len); prev = s1; float r = length(p); vec3 sr, sm, ex; medium(max(0., r - uRg), sr, sm, ex); float mu = dot(p, uSunDir) / r;
		vec3 st = exp(-ex * dt), S = sunT(r, mu) * (sr * pr + sm * pm) + msLut(r, mu) * (sr + sm); L += T * (S - S * st) / max(ex, vec3(1e-12)); T *= st;
	}
	imageStore(oL, px, vec4(L * uSunERt.rgb, 1.)); imageStore(oT, px, vec4(T, 1.));
}
