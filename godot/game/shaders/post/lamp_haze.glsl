#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// Cones of the ship's lamps in haze. BM_F in src/entities/ship/fx.ts, drawn at half size. Output: only light.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uDepth;
// Entities/Ship/LampCones.cs writes these numbers in the same order.
layout(push_constant, std430) uniform Haze {
	vec4 uBall;        // middle relative to the camera, radius
	vec4 uLampPos[2];  // w = cosine of the inner cone
	vec4 uLampDir[2];  // w = cosine of the outer cone
	vec4 uLampCol[2];  // w of the first = share scattered per metre
};
#define uFog uLampCol[0].w

float ign(vec2 p) { return fract(52.9829189 * fract(dot(p, vec2(.06711056, .00583715)))); }
vec3 lamp(int i, vec3 p, out vec3 L) {
	vec3 d = uLampPos[i].xyz - p;
	float r2 = dot(d, d) + .05;
	L = d / sqrt(r2);
	float s = smoothstep(uLampDir[i].w, uLampPos[i].w, dot(-L, uLampDir[i].xyz));
	return uLampCol[i].rgb * (s * s / r2);
}

void main() {
	o = vec4(0.);
	vec3 rd = rayDir(vUv);
	float B = dot(rd, uBall.xyz), C = dot(uBall.xyz, uBall.xyz) - uBall.w * uBall.w, D = B * B - C;
	if (D <= 0.) return;
	D = sqrt(D);
	float a = max(0., B - D), b = min(sceneDist(textureLod(uDepth, vUv, 0.).r, rd), B + D);
	if (b <= a) return;
	float j = ign(gl_FragCoord.xy + fract(uTime * 3.) * 31.);
	vec3 col = vec3(0.);
	for (int k = 0; k < 2; k++) {
		if (uLampCol[k].r <= 0.) continue;
		// Points at equal angles around the lamp
		float tc = dot(uLampPos[k].xyz, rd), h = max(.05, length(uLampPos[k].xyz - rd * tc)), A0 = atan((a - tc) / h), A1 = atan((b - tc) / h);
		for (int i = 0; i < 8; i++) {
			float t = tc + h * tan(mix(A0, A1, (float(i) + j) / 8.)), dt = (A1 - A0) / 8. * (h * h + (t - tc) * (t - tc)) / h;
			vec3 L, E = lamp(k, rd * t, L);
			float back = max(dot(L, rd), 0.);
			col += E * dt * (.05 + .25 * back * back * back * back) * exp(-t * uFog * .6);
		}
	}
	o.rgb = col * uFog;
}
