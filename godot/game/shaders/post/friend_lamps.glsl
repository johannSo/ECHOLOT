#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// Light of the lamps of the others (FRAG in src/crew/lamps.ts), without a third spotlight in the game. The place of every pixel
// follows from its depth and the surface from the depth beside it, so the cone falls on ground, rock, ship and people like the own
// one. Fine detail of the ground comes from the picture itself: its ratio to the neighbourhood. Drawn with additive blending.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uSrc;
layout(set = 0, binding = 2) uniform sampler2D uDepth;
const int CONES = 3, GLOWS = 6;
// Render/Post/FriendLampStage.cs writes these numbers in the same order.
layout(set = 0, binding = 3, std140) uniform Lamps {
	vec4 uP[CONES];    // place, strength
	vec4 uD[CONES];
	vec4 uG[GLOWS];
	vec4 uGd[GLOWS];
	vec4 uGround;      // colour of the ground, haze
	vec4 uTintSkip;    // colour of the light, nearer than this nothing is lit
	vec4 uAbsT;        // weakening per m, number that changes with every picture
	vec4 uSpread;      // cosines: edge of the cone, full light
};
#define uAlb uGround.rgb
#define uAirK uGround.w
#define uTint uTintSkip.rgb
#define uSkip uTintSkip.w
#define uAbs uAbsT.rgb
#define uT uAbsT.w
#define uCone uSpread.xy

vec3 at(vec2 u, out float s) {
	vec3 r = rayDir(u);
	s = sceneDist(textureLod(uDepth, u, 0.).r, r);
	return r * s;
}
float cone(float c) {
	float s = smoothstep(uCone.x, uCone.y, c);
	return s * s;
}

void main() {
	vec2 px = 1. / uSizes.xy;
	float s;
	vec3 rd = rayDir(vUv), P = at(vUv, s), add = vec3(0.);
	bool solid = s < 220. && s > uSkip;
	vec3 n = vec3(0.), alb = uAlb;
	if (solid) {
		float a, b, e, f;
		vec3 X = at(vUv + vec2(px.x, 0.), a), x = at(vUv - vec2(px.x, 0.), b), Y = at(vUv + vec2(0., px.y), e), y = at(vUv - vec2(0., px.y), f);
		vec3 dx = abs(a - s) < abs(b - s) ? X - P : P - x, dy = abs(e - s) < abs(f - s) ? Y - P : P - y;
		n = normalize(cross(dx, dy));
		if (dot(n, rd) > 0.) n = -n;
		vec3 c = textureLod(uSrc, vUv, 0.).rgb, m = vec3(0.);
		for (int k = 0; k < 8; k++) {
			float q = float(k) * 2.4;
			m += textureLod(uSrc, vUv + vec2(cos(q), sin(q)) * px * (3. + float(k) * 1.7), 0.).rgb;
		}
		float l0 = dot(c, vec3(.3, .6, .1)), l1 = dot(m, vec3(.0375, .075, .0125));
		alb *= clamp((l0 + 1e-7) / (l1 + 1e-7), .45, 1.9);
	}
	for (int i = 0; i < CONES; i++) {
		float I = uP[i].w;
		if (I <= 0.) continue;
		vec3 L = uP[i].xyz, D = uD[i].xyz;
		if (solid) {
			vec3 d = P - L;
			float r2 = dot(d, d);
			vec3 l = d / sqrt(r2 + 1e-5), T = exp(-uAbs * (sqrt(r2) + s));
			add += alb * T * (I * cone(dot(l, D)) * max(0., dot(n, -l)) * smoothstep(.02, .25, r2) / (r2 + .05) / 3.14159);
		}
		if (uAirK > 0.) {
			// Haze, dust or water in the cone, at equal angles around the lamp: 1/r² lies in the step, no grain
			float tc = dot(L, rd), t0 = max(0., tc - 9.), t1 = min(s, tc + 9.);
			if (t1 > t0) {
				float j = .5 + .3 * (fract(52.98 * fract(dot(gl_FragCoord.xy, vec2(.0671, .00584)) + uT)) - .5);
				float h = sqrt(max(dot(L, L) - tc * tc, 0.) + .03), a0 = atan((t0 - tc) / h), a1 = atan((t1 - tc) / h);
				vec3 a = vec3(0.);
				for (int k = 0; k < 14; k++) {
					float t = tc + h * tan(mix(a0, a1, (float(k) + j) / 14.));
					vec3 d = rd * t - L;
					float r = length(d) + 1e-4;
					a += exp(-uAbs * (r + t)) * cone(dot(d, D) / r);
				}
				add += uTint * a * (I * uAirK * (a1 - a0) / (14. * h) * (.35 + .9 * pow(.5 + .5 * dot(rd, -D), 6.)));
			}
		}
	}
	for (int i = 0; i < GLOWS; i++) {
		// View into the lamp: a small halo around the glass, hidden when something stands in front of it
		vec3 L = uG[i].xyz;
		float k = uG[i].w, z0 = dot(L, uRayZ.xyz);
		if (k <= 0. || z0 <= .05) continue;
		vec2 u = vec2(dot(L, uRayX.xyz) / dot(uRayX.xyz, uRayX.xyz), dot(L, uRayY.xyz) / dot(uRayY.xyz, uRayY.xyz)) / z0 * .5 + .5;
		if (any(greaterThanEqual(abs(u - .5), vec2(.52)))) continue;
		float D0 = length(L), v = 0.;
		for (int q = 0; q < 5; q++) {
			vec2 w = u + vec2(q == 1 ? 2. : q == 2 ? -2. : 0., q == 3 ? 2. : q == 4 ? -2. : 0.) * px;
			v += sceneDist(textureLod(uDepth, w, 0.).r, rayDir(w)) > D0 - .35 ? .2 : 0.;
		}
		float f = max(0., dot(normalize(-L), uGd[i].xyz));
		vec2 p = (vUv - u) * vec2(px.y / px.x, 1.);
		float r = length(p), z = max(.0013, .034 / D0);
		add += uTint * exp(-uAbs * D0) * k * v * (pow(f, 3.) * .9 + .05) * (.5 * smoothstep(3., 14., D0) * exp(-r * r / (z * z)) + (.004 + min(uAirK * 4., .05)) * z / (r + z * .6) * exp(-r * 11.));
	}
	o = vec4(add, 0.);
}
