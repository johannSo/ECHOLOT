#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// Dust that the lift engines blow over the ground: thin, very fast sheets close to it. DU_F in src/entities/ship/fx.ts, drawn
// at half size. Output: light, and how much is hidden.
// Phase D8: the rolling cloud in an atmosphere (BILLOW).
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uDepth;
layout(set = 0, binding = 2) uniform sampler2D uGround;    // height of the ground around the impact
layout(set = 0, binding = 3) uniform sampler2D uHistory;   // strength of the source during the last 3.2 s
layout(set = 0, binding = 4) uniform sampler2D uStreaks;
#include "dust.glslinc"

float sheetHeight(float r) { return .05 + .021 * r; }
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
	if (t1 <= t0 || t1 < tS - .01) return;   // only where the ray ends on the ground
	float j = ign(gl_FragCoord.xy + fract(uTime * 3.) * 47.), c = dot(ray, uToSun.xyz), phase = .55 + 1.9 * pow(max(c, 0.), 6.) + .35 * pow(max(-c, 0.), 4.);
	bool lit = uLampCol[0].r + uLampCol[1].r > 1e-7;
	vec3 around = uAmbSky.rgb * .75 + uAmbGround.rgb * .5, col = vec3(0.);
	float left = 1.;
	// Steps get denser towards the ground
	float top = sheetHeight(min(length((ro + rd * t1).xz), uReach)) * 5. + .25, s0 = max(t0, t1 - (top + 1.2) / max(-rd.y, .035)), way = t1 - s0;
	for (int i = 0; i < int(uSteps); i++) {
		float x = 1. - (float(i) + j) / uSteps, t = t1 - way * x * x, dt = 2. * x * way / uSteps;
		vec3 p = ro + rd * t;
		float h = max(p.y - ground(p.xz), 0.), r = length(p.xz), d = sheet(p.xz, r, h) * uAmount * .34;
		if (d < .0004) continue;
		vec3 w = ray * t, E = uSunColor.rgb * (phase * .80 * mix(.06, 1., hull(w, uToSun.xyz))) + around;
		if (lit) E += (lamp(0, w) + lamp(1, w)) * .42;
		E += vec3(1., .82, .74) * uGlow * 2.6 / (r * r + h * h + 4.);
		float hidden = 1. - exp(-d * dt);
		col += left * hidden * uColour.rgb * E * .3183;
		left *= 1. - hidden;
	}
	if (left <= .9985) o = vec4(col, 1. - left);
}
