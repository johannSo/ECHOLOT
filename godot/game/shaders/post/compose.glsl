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
// The original read the share of sky at outlines from the colour of the scene; here it comes from the depth samples (uDepth.g),
// and for a globe with a soft rim from its shape.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0, index = 0) out vec4 oL;
layout(location = 0, index = 1) out vec4 oT;
layout(set = 0, binding = 1) uniform sampler2D uL;
layout(set = 0, binding = 2) uniform sampler2D uT;
layout(set = 0, binding = 3) uniform sampler2D uDepth;
#define uLo uSizes.zw
#define T0(s, q) textureLod(s, q, 0.)
#define SKY_DEPTH(q) T0(uDepth, (q) + vec2(.25, -.25) / uSizes.xy).r

// Share of light that is left, and light added, on a way r times as long
void stretch(inout vec3 l, inout vec3 t, float r) {
	vec3 a = 1. - t, t2 = pow(max(t, 1e-6), vec3(r));
	l *= mix((1. - t2) / max(a, 1e-5), vec3(r), step(a, vec3(.004)));
	t = t2;
}
// Rim of a globe as in globe.gdshaderinc: share of the pixel inside the outline
float rim() {
	vec3 rd = rayDir(vUv);
	float b = dot(uCamRg.xyz, rd), r = length(uCamRg.xyz), q = (b * b - (r - uRg) * (r + uRg)) / (uRg * uRg);
	return clamp(q / max(fwidth(q), 1e-7) + .1, 0., 1.);
}
void main() {
	ivec2 px = ivec2(gl_FragCoord.xy);
	vec2 here = texelFetch(uDepth, px, 0).rg;
	float d0 = here.r;
#ifdef MULTISAMPLED
	float a = here.g;
#else
	float a = d0 > 0. ? 1. : 0.;
#endif
	float soft = uAir.z > .5 ? rim() : 1.;   // derivatives: outside of every branch
	vec2 p = vUv * uLo - .5, i = floor(p), f = p - i;
	vec3 L = vec3(0.), T = vec3(0.);
	float W = 0.;
	for (int y = 0; y < 2; y++) for (int x = 0; x < 2; x++) {
		vec2 q = (i + vec2(x, y) + .5) / uLo;
		float d = SKY_DEPTH(q), w = (x == 0 ? 1. - f.x : f.x) * (y == 0 ? 1. - f.y : f.y);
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
				float z = T0(uDepth, vUv + (vec2(k % 3, k / 3) - 1.) * e).r;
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
			vec2 q = k < 2 ? vec2(float(k) * 2. - 1., 0.) : vec2(0., float(k) * 2. - 5.);
			if (T0(uDepth, vUv + q * e).r <= 0.) g += q;
		}
		if (dot(g, g) > 0.) {
			g = normalize(g) * e;
			L = mix(T0(uL, vUv + g * 3.).rgb, L, a * soft * max(step(2e5, uNear / d0), smoothstep(0., .2, max(T.r, max(T.g, T.b)))));
		}
	}
	oL = vec4(L, 1.);
	oT = vec4(T, 0.);
}
