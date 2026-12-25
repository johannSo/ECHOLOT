#[versions]
single = "";
multisampled = "#define MULTISAMPLED";

#[compute]
#version 450
#VERSION_DEFINES
// SKY_FRAG of src/render/atmosphere.ts: light scattered into each ray (oL) and what is left of the light behind it (oT), at reduced size.
#include "common.glslinc"
#include "air.glslinc"
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 1, rgba16f) writeonly uniform image2D oL;
layout(set = 0, binding = 2, rgba16f) writeonly uniform image2D oT;
#define DEPTH_BINDING 3
#include "depth.glslinc"
layout(set = 0, binding = 4) uniform sampler2D uTlut;
layout(set = 0, binding = 5) uniform sampler2D uMlut;
#include "air_lut.glslinc"
vec3 msLut(float r, float mu) { return textureLod(uMlut, vec2(mu * .5 + .5, clamp((r - uRg) / (uRt - uRg), 0., 1.)), 0.).rgb; }
float ign(vec2 p) { return fract(52.9829189 * fract(dot(p, vec2(.06711056, .00583715)))); }
ivec2 px;
void put(vec3 L, vec3 T) { imageStore(oL, px, vec4(L, 1.)); imageStore(oT, px, vec4(T, 1.)); }
void main() {
	px = ivec2(gl_GlobalInvocationID.xy) + ivec2(uRegion.xy);   // only the part of the picture that holds the body
	ivec2 lo = imageSize(oL);
	if (any(greaterThanEqual(px, lo))) return;
	vec2 uv = (vec2(px) + .5) / vec2(lo);
	vec3 rd = rayDir(uv), ro = uCamRg.xyz;
	// The centre lies exactly between four texels; the offset picks the same one as compose.glsl does.
	float d = depthAt(uv + vec2(.25, -.25) / uSizes.xy);
	float tScene = d <= 0. ? 1e12 : sceneDist(d, rd);
	// Flattened body: stretch space along the axis of the poles
	vec3 pole = uPoleFlat.xyz;
	if (uPoleFlat.w > 0.) {
		float s = 1. / (1. - uPoleFlat.w);
		ro += pole * dot(ro, pole) * (s - 1.);
		rd += pole * dot(rd, pole) * (s - 1.);
	}
	float rl = length(rd), high = length(ro);
	rd /= rl;
	tScene *= rl;
	vec2 sp = raySph2(ro, rd, uRt);
	if (sp.y <= 0.) { put(vec3(0.), vec3(1.)); return; }
	float t0 = max(0., sp.x), t1 = min(sp.y, tScene), tg = high < uRg ? -1. : raySph(ro, rd, uRg - uRg * 2e-4);
	if (tg > 0.) {
		if (tScene > 1e11) t1 = min(t1, tg);
		else if (tScene > tg * .965) t1 = mix(t1, min(sp.y, tg), smoothstep(5e4, 3e5, tg));
	}
	bool titan = uAir.y > .5;
	float kv = 0.;
	if (titan && high - uRg < 2e4 && tScene < 1e11) {   // on Titan's ground distant land passes into the sky without a line
		kv = smoothstep(3e3, 2e4, tScene);
		t1 = mix(t1, sp.y, kv);
	}
	if (t1 <= t0) { put(vec3(0.), vec3(1.)); return; }
	float c = dot(rd, uSunDir), pr = phR(c), pm = phM(c, uMieAbsG.w), len = t1 - t0, prev = 0.;
	float j = sp.x > 0. ? .5 : ign(vec2(px.x, lo.y - 1 - px.y) + .5);
	bool inside = sp.x < 0., down = sp.x > 0. && t1 < sp.y * .999;
	vec3 T = vec3(1.), L = vec3(0.);
	int N = int(uAir.x);
	for (int i = 0; i < N; i++) {
		// Finer steps near the camera inside the air, near the ground from outside
		float a = (float(i) + 1.) / float(N), s1 = inside ? a * a : down ? 1. - (1. - a) * (1. - a) : a;
		float mid = mix(prev, s1, .3 + .4 * j), dt = (s1 - prev) * len;
		prev = s1;
		vec3 p = ro + rd * (t0 + mid * len), sr, sm, ex;
		float r = length(p), mu = dot(p, uSunDir) / r;
		medium(max(0., r - uRg), sr, sm, ex);
		vec3 st = exp(-ex * dt), S = sunT(r, mu) * (sr * pr + sm * pm) + msLut(r, mu) * (sr + sm);
		L += T * (S - S * st) / max(ex, vec3(1e-12));
		T *= st;
	}
	T *= 1. - kv;
	if (titan) {
		// Thick haze: from above only the mean light of the ground comes through
		if (tScene < 1e11) {
			vec3 p = ro + rd * t1;
			float r = length(p), k = smoothstep(6e4, 1.6e5, high - uRg) * (1. - smoothstep(1.5e4, 3e4, r - uRg));
			if (k > 0.) {
				float mu = dot(p, uSunDir) / r;
				vec3 E = sunT(uRg, mu) * max(0., mu) + msLut(uRg, mu) * PI;
				L += T * k * E * uGroundW.rgb / PI;
				T *= 1. - k;
			}
		}
		if (high > uRt - 1.) {
			L *= 1. - .10 * smoothstep(.05, .75, dot(normalize(ro + rd * t1), pole));   // the north is a little darker
			if (tg < 0.) {   // detached layer of haze at the limb
				vec3 q = ro - rd * dot(ro, rd);
				float h = (length(q) - uRg - 5.0e5) / 1.1e4;
				L += vec3(.42, .54, .88) * .008 * exp(-h * h) * smoothstep(-.25, .35, dot(normalize(q), uSunDir));
			}
		}
	}
	put(L * uSunE.rgb * uSunE.w, mix(vec3(1.), T, uSunE.w));
}
