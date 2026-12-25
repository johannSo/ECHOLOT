#[versions]
single = "";
multisampled = "#define MULTISAMPLED";

#[vertex]
#version 450
#VERSION_DEFINES
// The same for all pixels, so computed at the three corners only: exposure and how much of the sun is hidden.
#include "common.glslinc"
#include "meter.glslinc"
layout(location = 0) out vec2 vUv;
layout(location = 1) flat out float vExposure;
layout(location = 2) flat out float vFlare;
layout(set = 0, binding = 1, std430) readonly buffer Meter { MeterData m; };
#define DEPTH_BINDING 2
#include "depth.glslinc"
void main() {
	vec2 p = vec2(gl_VertexIndex == 1 ? 3. : -1., gl_VertexIndex == 2 ? 3. : -1.);
	vUv = p * .5 + .5;
	gl_Position = vec4(p, 0., 1.);
	vExposure = m.exposure * uTone.x;
	vFlare = uSunS.z * uSunS.w;
	if (vFlare > 0.) {
		// Ship, figure and terrain hide the flare
		if (all(lessThan(abs(uSunS.xy - .5), vec2(.5)))) {
			float open = 0.;
			for (int i = 0; i < 9; i++) {
				float k = float(i) * 2.4;
				vec2 q = uSunS.xy + vec2(cos(k) * uSizes.y / uSizes.x, -sin(k)) * .0021 * sqrt(float(i));
				if (depthAt(q) <= 1e-9) open++;
			}
			vFlare *= open / 9.;
		}
		vFlare *= pow(max(1., vExposure * uSunC.g * .3), -.8);   // do not outshine pictures with a long exposure (night side of Saturn)
	}
}

#[fragment]
#version 450
// FINAL of src/render/pipeline.ts. Writes encoded values; alpha = luma for the edge smoothing.
#include "common.glslinc"
#include "agx.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 1) flat in float vExposure;
layout(location = 2) flat in float vFlare;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 3) uniform sampler2D uSrc;
layout(set = 0, binding = 4) uniform sampler2D uBloom;
float h12(vec2 p) { vec3 q = fract(vec3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
vec3 hdr(vec2 u) { return textureLod(uSrc, u, 0.).rgb; }
// Star of diffraction, halo and four reflections
float flare() {
	vec2 wide = vec2(uSizes.x / uSizes.y, 1.), q = (vUv - uSunS.xy) * wide;
	float d = length(q), a = atan(-q.y, q.x), ln = .62 + .38 * sin(a * 2.3 + 1.1) * sin(a * 5. + .6);   // rays of different length
	float st = pow(abs(cos(a * 3. + .4)), 220.) * .5 + pow(abs(cos(a * 3. + 1.45)), 500.) * .5;
	float g = .00055 / (d * d + .0006) * exp(-d * 9.) + st * .009 * ln / (d + .02) * exp(-d * 6.5 / ln) + .003 * exp(-d * 9.);
	for (int i = 0; i < 4; i++) {
		float r = .018 + .022 * float(i);
		g += smoothstep(r, r * .86, length((vUv - mix(uSunS.xy, vec2(.5), 1.25 + float(i) * .42)) * wide)) * .0009;
	}
	return g;
}
void main() {
	vec2 c = vUv - .5;
	float r2 = dot(c, c);
	vec3 col = hdr(vUv);
	if (uLook.w > 0.) {
		vec2 d = c * r2 * uLook.w;
		col.r = hdr(vUv + d).r;
		col.b = hdr(vUv - d).b;
	}
	col = mix(col, textureLod(uBloom, vUv, 0.).rgb / 6., uLook.x);
	if (vFlare > 0.) col += uSunC.rgb * flare() * vFlare;
	col *= vExposure * (1. - uLook.z * smoothstep(.12, .72, r2 * 1.6));
	vec3 x = look(col, uLift.rgb, uGain.rgb, uTone.y, uGain.w);
	if (uLook.y > 0.) {
		float grain = h12(gl_FragCoord.xy + fract(uTime * 7.31) * vec2(311., 173.)) + h12(gl_FragCoord.xy * 1.37 + fract(uTime * 3.77) * vec2(97., 411.)) - 1.;
		x += grain * uLook.y * (1. - luma(x) * .6);
	}
	if (uLift.w > 0.) x = mix(x, vec3(dot(x, vec3(.33))) * vec3(.6, .1, .05), uLift.w * smoothstep(.05, .6, r2));
	x = mix(uFadeCol.rgb, x, uFadeCol.w);
	o = vec4(x, dot(x, vec3(.299, .587, .114)));
}
