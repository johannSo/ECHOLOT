#[versions]
sheets = "";
cloud = "#define BILLOW";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// Dust that the lift engines blow over the ground: thin, very fast sheets close to it, and in an atmosphere (BILLOW) a low
// cloud that rolls outwards around the ship. DU_F in src/entities/ship/fx.ts, drawn at half size. Output: light, and how much
// is hidden.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uDepth;
layout(set = 0, binding = 2) uniform sampler2D uGround;    // height of the ground around the impact
layout(set = 0, binding = 3) uniform sampler2D uHistory;   // strength of the source during the last 3.2 s
layout(set = 0, binding = 4) uniform sampler2D uStreaks;
#include "dust.glslinc"
#ifdef BILLOW
layout(set = 0, binding = 6) uniform sampler3D uNoise;
const vec3 WIND = vec3(.7, 0., .35);
float sheetHeight(float r) { return .05 + .021 * r + (uCloud.x > 0. ? .05 + .02 * r : 0.); }
#else
float sheetHeight(float r) { return .05 + .021 * r; }
#endif
// What lies at distance r left the engine r / speed ago; so every change wanders outwards
float history(float age) { return age > 3. ? 0. : textureLod(uHistory, vec2(uHead - age / 3.2, .5), 0.).r; }
float ground(vec2 p) { return textureLod(uGround, (p + uImpact) / HM_SIZE + .5, 0.).r; }
float sheet(vec2 p, float r, float h) {
	float strength = history(r / uSpeed);
	if (strength < .004) return 0.;
	float a = atan(p.y, p.x) * .1591549;
	vec2 n = textureLod(uStreaks, vec2(a * 3., (r - uTime * uSpeed * .55) * .0125), 0.).rg;
	vec2 m = textureLod(uStreaks, vec2(a * 2. + .37 + r * .0015, (r - uTime * uSpeed * .36) * .021), 0.).rg;
	float s = .30 + 1.5 * smoothstep(.38, .78, n.r * .62 + m.r * .38) * (.45 + .9 * m.g), hs = sheetHeight(r);
	return strength * exp(-h / hs) / hs * s * smoothstep(.7, 3.2, r) * (3.2 / (2.6 + r)) * (1. - smoothstep(uReach * .3, uReach, r));
}
// Shadow of the hull (an ellipsoid)
float hull(vec3 w, vec3 L) {
	vec3 size = vec3(3., 1.9, 9.6), q = (w - uShipPos.xyz), l = L;
	q = vec3(dot(q, uShipX.xyz), dot(q, uShipY.xyz), dot(q, uShipZ.xyz)) / size;
	l = vec3(dot(l, uShipX.xyz), dot(l, uShipY.xyz), dot(l, uShipZ.xyz)) / size;
	return smoothstep(.82, 1.25, length(q + l * max(0., -dot(q, l) / dot(l, l))));
}
vec3 lamp(int i, vec3 p) {
	vec3 d = uLampPos[i].xyz - p;
	float r2 = dot(d, d) + .05, s = smoothstep(uLampDir[i].w, uLampPos[i].w, dot(-d / sqrt(r2), uLampDir[i].xyz));
	return uLampCol[i].rgb * (s * s / r2);
}
#ifdef BILLOW
// Rolls that run outwards, come loose and settle; under the ship the blast keeps the ground clear. rough = with fewer samples,
// near the place of the last call
float coarse = 0.;
float cloud(vec3 p, float h, bool rough) {
	vec3 w = p - WIND * uCloud.w;
	float r = length(w.xz), e = r / uCloud.y;
	if (e > 1.25) return 0.;
	vec2 dr = w.xz / max(r, .1);
	if (!rough) coarse = textureLod(uNoise, vec3(w.x, p.y * .6, w.z) * .021 + vec3(-dr.x, 0., -dr.y) * uCloud.w * .012, 0.).r;
	float top = uCloud.z * (.25 + 1.1 * smoothstep(.2, .85, e)) * (.35 + 1.35 * coarse), y = h / max(top, .2);
	if (y > 1.) return 0.;
	vec3 q = vec3(w.x, p.y * 1.25, w.z) * .075;
	q.xz -= dr * uCloud.w * .10 * exp(-uCloud.w * .10);
	q.y -= uTime * .03;
	float n = textureLod(uNoise, q, 0.).r * .58 + (rough ? .5 : textureLod(uNoise, q * 2.9 + .31, 0.).g) * .42;
	float ed = (1. - y * y) * (1. - smoothstep(.75, 1.25, e)) * mix(.35, 1., smoothstep(.12, .45, e));
	return uCloud.x * max(0., smoothstep(.70 - .36 * ed, .92 - .22 * ed, n)) * ed * 1.6;
}
#endif
float ign(vec2 p) { return fract(52.9829189 * fract(dot(p, vec2(.06711056, .00583715)))); }

void main() {
	vec3 ray = rayDir(vUv);
	float depth = textureLod(uDepth, vUv, 0.).r, tS = sceneDist(depth, ray);
	vec3 rd = vec3(dot(ray, uEast.xyz), dot(ray, uUp.xyz), dot(ray, uSouth.xyz));
	vec3 ro = -vec3(dot(uOrigin.xyz, uEast.xyz), dot(uOrigin.xyz, uUp.xyz), dot(uOrigin.xyz, uSouth.xyz));
	float A = dot(rd.xz, rd.xz), B = dot(ro.xz, rd.xz), C = dot(ro.xz, ro.xz) - uReach * uReach, D = B * B - A * C;
	o = vec4(0.);
	if (D < 0.) return;
	D = sqrt(D);
	float t0 = max(0., (-B - D) / A), t1 = min(tS, (-B + D) / A), iy = 1. / (abs(rd.y) < 1e-4 ? 1e-4 : rd.y);
	float a = (-9. - ro.y) * iy, b = (uTop + 5. - ro.y) * iy;
	t0 = max(t0, min(a, b));
	t1 = min(t1, max(a, b));
	if (t1 <= t0) return;
	bool toGround = t1 >= tS - .01;
#ifndef BILLOW
	if (!toGround) return;
#endif
	float j = ign(gl_FragCoord.xy + fract(uTime * 3.) * 47.), c = dot(ray, uToSun.xyz), phase = .55 + 1.9 * pow(max(c, 0.), 6.) + .35 * pow(max(-c, 0.), 4.);
	bool lit = uLampCol[0].r + uLampCol[1].r > 1e-7;
	vec3 around = uAmbSky.rgb * .75 + uAmbGround.rgb * .5, col = vec3(0.);
	float left = 1.;
#ifdef BILLOW
	// The cloud first, for it lies over the sheets; steps only in the layer above the ground
	if (uCloud.x > .003) {
		float ct = max(uCloud.z * 1.9, .6), c0 = t0;
		if (toGround && rd.y < -.01) c0 = max(t0, (ground((ro + rd * t1).xz) + ct + 2. - ro.y) * iy);
		float dt = (t1 - c0) / uCloudSteps;
		vec3 Ls = vec3(dot(uToSun.xyz, uEast.xyz), dot(uToSun.xyz, uUp.xyz), dot(uToSun.xyz, uSouth.xyz));
		for (int i = 0; i < int(uCloudSteps); i++) {
			float t = c0 + dt * (float(i) + j);
			vec3 p = ro + rd * t;
			float h = p.y - ground(p.xz);
			if (h < -.5 || h > ct) continue;
			h = max(h, 0.);
			float d = cloud(p, h, false) * uAmount;
			if (d < .002) continue;
			float dl = cloud(p + Ls * 1.6, h + Ls.y * 1.6, true) * uAmount;
			vec3 w = ray * t;
			float sh = hull(w, uToSun.xyz) * (.22 + .78 * exp(-dl * 3.4 - d * .8 * max(0., ct * .5 - h) * .4));
			vec3 E = uSunColor.rgb * (phase * .62 * sh) + around * (.55 + .45 * min(1., h / ct * 2.));
			if (lit) E += (lamp(0, w) + lamp(1, w)) * .4;
			float hidden = 1. - exp(-d * dt);
			col += left * hidden * uColour.rgb * E * .3183;
			left *= 1. - hidden;
			if (left < .03) break;
		}
	}
#endif
	if (toGround) {
#ifdef BILLOW
		float SHEETS = uCloud.x > .003 ? .12 : .34;
#else
		const float SHEETS = .34;
#endif
		// Steps get denser towards the ground
		float top = sheetHeight(min(length((ro + rd * t1).xz), uReach)) * 5. + .25, s0 = max(t0, t1 - (top + 1.2) / max(-rd.y, .035)), way = t1 - s0;
		for (int i = 0; i < int(uSteps); i++) {
			float x = 1. - (float(i) + j) / uSteps, t = t1 - way * x * x, dt = 2. * x * way / uSteps;
			vec3 p = ro + rd * t;
			float h = max(p.y - ground(p.xz), 0.), r = length(p.xz), d = sheet(p.xz, r, h) * uAmount * SHEETS;
			if (d < .0004) continue;
			vec3 w = ray * t, E = uSunColor.rgb * (phase * .80 * mix(.06, 1., hull(w, uToSun.xyz))) + around;
			if (lit) E += (lamp(0, w) + lamp(1, w)) * .42;
			E += vec3(1., .82, .74) * uGlow * 2.6 / (r * r + h * h + 4.);
			float hidden = 1. - exp(-d * dt);
			col += left * hidden * uColour.rgb * E * .3183;
			left *= 1. - hidden;
		}
	}
	if (left <= .9985) o = vec4(col, 1. - left);
}
