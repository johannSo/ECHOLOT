#[versions]
single = "";
multisampled = "#define MULTISAMPLED";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// Light scattered by the water of the lake below the ice (MARCH in src/entities/dive/water.ts), drawn at half size: cones of
// the two lamps, halos around everything that glows, pressure waves, a trace of shimmer. Output: only light.
#include "common.glslinc"
#include "../noise.gdshaderinc"
#define DEPTH_BINDING 1
#include "depth.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
// Render/Post/WaterStage.cs writes this; the first rows are those of core/World/Lake/LakeRows.cs.
layout(set = 0, binding = 2, std140) uniform Water {
	vec4 uRow[32];
	vec4 uLampPos[2];   // w = cosine of the inner cone
	vec4 uLampDir[2];   // w = cosine of the outer cone
	vec4 uLampCol[2];
	vec4 uWAmb;         // shimmer of the water; w = steps per lamp
	vec4 uWater;        // loss per metre; w = scattering per metre
	vec4 uRun;          // distance at which the ray begins (outside the capsule), murkiness (above 1 = melt water in the shaft)
};
#define uCamL uRow[0].xyz
#define uShell(i) uRow[2 + (i)]
#define uShellC(i) uRow[5 + (i)].rgb
#define uBio(i) uRow[16 + (i)]
#define uBioC(i) uRow[24 + (i)].rgb
#define uWExt uWater.xyz
#define uWSca uWater.w
#define uT0 uRun.x
#define uMilk uRun.y

float hg(float c, float g) {
	float k = 1. + g * g - 2. * g * c;
	return (1. - g * g) / (k * sqrt(k));
}

void main() {
	vec3 rd = rayDir(vUv);
	// The middle of a small pixel lies between four large ones: the same one of them is meant everywhere.
	float t1 = min(sceneDist(depthAt(vUv + .25 / uSizes.xy), rd), 160.), t0 = uT0;
	o = vec4(0.);
	if (t1 <= t0) return;
	vec3 L = vec3(0.);
	float jit = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(.06711056, .00583715))) + uTime * 7.3);
	int steps = int(uWAmb.w);
	// Cones of the lamps: samples evenly spread over the angle at the lamp (which cancels 1/r²), so few are enough
	for (int i = 0; i < 2; i++) {
		if (uLampCol[i].r + uLampCol[i].g + uLampCol[i].b <= 0.) continue;
		vec3 lp = uLampPos[i].xyz;
		float tc = dot(lp, rd), D = max(.12, length(lp - rd * tc)), a = atan((t0 - tc) / D), b = atan((min(t1, 60.) - tc) / D);
		if (b <= a) continue;
		vec3 s = vec3(0.);
		for (int k = 0; k < steps; k++) {
			float t = tc + D * tan(mix(a, b, (float(k) + jit) / float(steps)));
			vec3 p = rd * t, v = p - lp;
			float r = length(v);
			v /= r;
			float c = smoothstep(uLampDir[i].w, uLampPos[i].w, dot(v, uLampDir[i].xyz));
			if (c <= 0.) continue;
			vec3 q = p + uCamL;
			float n = .45 + .75 * vn3(q * .42 + vec3(0., uTime * .03, 0.)) + .35 * vn3(q * 1.7);
			s += c * c * n * n * (r * r / (r * r + 3.)) * exp(-uWExt * (t + r)) * hg(-dot(v, rd), .35);
		}
		L += uLampCol[i].rgb * s * (b - a) / (D * float(steps));
	}
	L *= vec3(.62, .96, 1.) * uWSca * uMilk * (1. + uMilk * .15);
	// Halos around what glows: the integral of a point source in closed form
	for (int i = 0; i < 8; i++) {
		vec3 light = uBioC(i);
		if (light.r + light.g + light.b <= 0.) continue;
		vec3 lp = uBio(i).xyz;
		float tc = dot(lp, rd), D = length(lp - rd * tc) + sqrt(uBio(i).w), g = (atan((t1 - tc) / D) - atan((t0 - tc) / D)) / D;
		L += light * max(g, 0.) * exp(-uWExt * max(0., min(tc, t1))) * uWSca * 32.;
	}
	// A pressure wave in the water: where the ray meets a thin shell
	for (int i = 0; i < 3; i++) {
		vec3 k = uShellC(i);
		if (k.g + k.b <= 0.) continue;
		vec3 c = uShell(i).xyz;
		float R = uShell(i).w, b = dot(c, rd), q = R * R - dot(c, c) + b * b;
		if (q <= 0.) continue;
		float s = sqrt(q), w = .034 * min(R / max(s, .5), 4.) * (.35 + .65 * smoothstep(0., 14., abs(length(c) - R)));
		if (b - s > t0 && b - s < t1) L += k * w * exp(-uWExt * .6 * (b - s));
		if (b + s > t0 && b + s < t1) L += k * w * exp(-uWExt * .6 * (b + s));
	}
	// Shimmer everywhere: a trace brighter below the ice
	float up = rd.y * .5 + .5;
	L += uWAmb.rgb * (1. - exp(-(t1 - t0) * .022)) * (.25 + 1.1 * up * up * up) * exp(uCamL.y * .012) * (.8 + .4 * vn3(rd * 2.6 + uCamL * .02));
	o = vec4(L, 1.);
}
