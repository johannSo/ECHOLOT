#[versions]
single = "";
multisampled = "#define MULTISAMPLED";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// COMPOSE of src/render/pipeline.ts: brings the half-size picture of the air to full size along the edges of the scene.
// Drawn over the scene with blending: colour = colour * oT + oL. So no copy of the scene is needed, also with multisampling.
// The original read the share of sky at outlines from the colour of the scene; here it comes from the depth samples,
// and for a globe with a soft rim from its shape.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0, index = 0) out vec4 oL;
layout(location = 0, index = 1) out vec4 oT;
layout(set = 0, binding = 1) uniform sampler2D uL;
layout(set = 0, binding = 2) uniform sampler2D uT;
#define DEPTH_BINDING 3
#include "depth.glslinc"
#define uLo uSizes.zw
#define T0(s, q) textureLod(s, q, 0.)
#define SKY_DEPTH(q) depthAt((q) + vec2(.25, -.25) / uSizes.xy)

// Share of light that is left, and light added, on a way r times as long
void stretch(inout vec3 l, inout vec3 t, float r) {
	vec3 a = 1. - t, t2 = pow(max(t, 1e-6), vec3(r));
	l *= mix((1. - t2) / max(a, 1e-5), vec3(r), step(a, vec3(.004)));
	t = t2;
}
// Rim of a globe as in globe.gdshaderinc: share of the pixel inside the outline. Its radius is not the one of the ground
// (Venus is drawn at the height of its clouds), and it is flattened: stretch the way along the axis until it is a ball.
float rim() {
	float R = uAir.z, k = uPoleFlat.w / (1. - uPoleFlat.w);
	vec3 rd = rayDir(vUv), o = uCamRg.xyz + uPoleFlat.xyz * (dot(uCamRg.xyz, uPoleFlat.xyz) * k);
	rd = normalize(rd + uPoleFlat.xyz * (dot(rd, uPoleFlat.xyz) * k));
	float b = dot(o, rd), r = length(o), q = (b * b - (r - R) * (r + R)) / (R * R);
	return clamp(q / max(fwidth(q), 1e-7) + .1, 0., 1.);
}
void main() {
	ivec2 px = ivec2(gl_FragCoord.xy);
	float d0 = depthAt(px), a = d0 > 0. ? 1. : 0.;   // a: share of the pixel that anything covers
#ifdef MULTISAMPLED
	int samples = textureSamples(uDepth);
	for (int k = 1; k < samples; k++) a += texelFetch(uDepth, px, k).r > 0. ? 1. : 0.;
	a /= float(samples);
#endif
	float soft = uAir.z > .5 ? rim() : 1.;   // derivatives: outside of every branch
	vec2 p = vUv * uLo - .5, i = floor(p), f = p - i;
	vec4 around = vec4(SKY_DEPTH((i + .5) / uLo), SKY_DEPTH((i + vec2(1.5, .5)) / uLo), SKY_DEPTH((i + vec2(.5, 1.5)) / uLo), SKY_DEPTH((i + 1.5) / uLo));
	if (a <= 0. && max(max(around.x, around.y), max(around.z, around.w)) <= 0.) {   // nothing but sky
		oL = T0(uL, vUv);
		oT = vec4(T0(uT, vUv).rgb, 0.);
		return;
	}
	vec3 L = vec3(0.), T = vec3(0.);
	float W = 0.;
	for (int y = 0; y < 2; y++) for (int x = 0; x < 2; x++) {
		vec2 q = (i + vec2(x, y) + .5) / uLo;
		float d = around[y * 2 + x], w = (x == 0 ? 1. - f.x : f.x) * (y == 0 ? 1. - f.y : f.y);
		// Distance as a logarithm, saturated from 300 km on: distant ridges resemble the sky more than the ground nearby
		float dd = log((d + uNear * 3.3e-6) / (d0 + uNear * 3.3e-6));
		w *= 1. / (1e-3 + dd * dd * 40.) + 1e-4;
		vec3 l = T0(uL, q).rgb, t = T0(uT, q).rgb;
		if (d0 > 0.) {
			// Haze for the pixel's own distance: half the resolution misses narrow ridges. Where the neighbour sees only sky
			// (ropes and struts), count the haze of the sky up to 30 km.
			float r = d > 0. ? clamp(d / d0, .05, 20.) : clamp(uNear / d0 / 3e4, 0., 1.);
			stretch(l, t, r);
		}
		L += l * w;
		T += t * w;
		W += w;
	}
	L /= W;
	T /= W;
	// Outline against the sky: the averaged colour of the edge contains black sky whose scattered light is missing (dark seam).
	vec2 e = 1. / uSizes.xy;
	float near = uNear / 2e3;
	if (d0 > near || d0 <= 0.) {
#ifdef MULTISAMPLED
		if (d0 > 0. ? a < .996 : a > .004) {
			float m = 0., hi = 1.;
			for (int k = 0; k < 9; k++) {
				float z = depthAt(px + ivec2(k % 3, k / 3) - 1);
				m = max(m, z);
				hi = min(hi, z);
			}
			if (m > near && hi <= 0.) {
				// Only samples that really see the sky; in a lattice further out if need be
				vec3 S = vec3(0.);
				float n = 0.;
				for (int s = 1; s < 9 && n == 0.; s += 2) for (int k = 0; k < 16; k++) {
					vec2 q = (i + .5 + (vec2(k % 4, k / 4) - 1.5) * float(s) + .5) / uLo;
					if (SKY_DEPTH(q) <= 0.) { S += T0(uL, q).rgb; n++; }
				}
				if (n > 0.) {
					if (d0 > 0.) L += S / n * (1. - a);
					else { T = mix(T, vec3(1.), smoothstep(0., .25, a)); L = S / n * (1. - a); }
				}
			}
		}
#endif
	} else {
		vec2 g = vec2(0.);
		for (int k = 0; k < 4; k++) {
			ivec2 q = k < 2 ? ivec2(k * 2 - 1, 0) : ivec2(0, k * 2 - 5);
			if (depthAt(px + q) <= 0.) g += vec2(q);
		}
		if (dot(g, g) > 0.) {
			g = normalize(g) * e;
			L = mix(T0(uL, vUv + g * 3.).rgb, L, a * soft * max(step(2e5, uNear / d0), smoothstep(0., .2, max(T.r, max(T.g, T.b)))));
		}
	}
	oL = vec4(L, 1.);
	oT = vec4(T, 0.);
}
