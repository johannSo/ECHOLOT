#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// Entry into an atmosphere: the bow shock that stands off belly and nose, and a long flickering wake. HT_F in
// src/entities/ship/fx.ts, drawn at half size. Everything is worked out in the axes of the ship. Output: only light.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uDepth;
layout(set = 0, binding = 2) uniform sampler3D uNoise;
// Entities/Ship/EntryGas.cs writes these numbers in the same order.
layout(push_constant, std430) uniform Heat {
	vec4 uShipPos;   // relative to the camera; w = strength times light
	vec4 uShipX;     // w = distance of the shock wave at the stagnation point
	vec4 uShipY;     // w = length of the wake
	vec4 uShipZ;     // w = half its width
	vec4 uFlowSteps; // direction of flight in ship axes; w = steps in the shock layer
	vec4 uHot;       // w = steps in the wake
	vec4 uMid;
	vec4 uCool;
};
#define uFlow uFlowSteps.xyz
const vec3 BC = vec3(0., .1, -.2);   // middle of the hull
const vec3 HULL = vec3(6.6, 5.6, 12.6);

float ign(vec2 p) { return fract(52.9829189 * fract(dot(p, vec2(.06711056, .00583715)))); }

// Distance to the shape of the hull: a rounded rectangle that gets narrower towards the nose like the model (z -9.9 to 9)
float hull(vec3 p, out vec3 n) {
	float z = clamp(p.z, -9.8, 9.), u = clamp((-3. - z) / 6.9, 0., 1.), k = sqrt(1. - u * u), hw = 2.95 * k;
	float yT = mix(1.9, -.55, u * u), yB = mix(-1.4, -.7, u * u * u * u * u * u);
	vec2 c = vec2(0., (yT + yB) * .5), h = vec2(hw, (yT - yB) * .5), l = p.xy - c;
	float r = min(h.x, h.y) * .85;
	vec2 q = abs(l) - h + r, m = max(q, 0.);
	float ln = length(m), a = (ln + min(max(q.x, q.y), 0.) - r) * sqrt(1. - .7 * u * u), dz = p.z - z;
	vec2 la = ln > 1e-4 ? m / ln * sign(l) : (q.x > q.y ? vec2(sign(l.x), 0.) : vec2(0., sign(l.y)));
	bool beyond = abs(dz) > .001;
	n = beyond ? normalize(vec3(la * max(a, 0.), dz + sign(dz) * .3)) : normalize(vec3(la * max(k, .25), -u));
	return beyond ? length(vec2(max(a, 0.), dz)) : a;
}

// Where the ray is inside a box
vec2 inBox(vec3 ro, vec3 rd, vec3 lo, vec3 hi) {
	vec3 iv = 1. / (rd + vec3(1e-5)), a = (lo - ro) * iv, b = (hi - ro) * iv, mn = min(a, b), mx = max(a, b);
	return vec2(max(mn.x, max(mn.y, mn.z)), min(mx.x, min(mx.y, mx.z)));
}

vec3 shock(vec3 ro, vec3 rd, float tS, float j) {
	vec2 way = inBox(ro, rd, -HULL, HULL);
	float t = max(0., way.x) + j * .25, te = min(tS, way.y);
	vec3 col = vec3(0.);
	for (int i = 0; i < int(uFlowSteps.w); i++) {
		if (t >= te) break;
		vec3 p = ro + rd * t, n;
		float d = hull(p, n), w = dot(n, uFlow), s = dot(p - BC, -uFlow) + 9.;
		// The wave stands further off downstream and at the flanks
		float st = uShipX.w * (1. + .13 * max(s, 0.) + 1.5 * (1. - smoothstep(-.1, .8, w)));
		float x = d / st, dt = clamp(abs(d - st * .8) * .55, .10 + .04 * st, 1.6);
		dt = min(dt, te - t + .01);
		if (d > -.05 && x < 1.35 && w > -.25) {
			float f2 = textureLod(uNoise, vec3(p.xy * .42, dot(p, uFlow) * .10 + uTime * 3.1), 0.).g;
			float edge = 1. - smoothstep(.86, 1.16, x + (f2 - .5) * .16 * smoothstep(0., 6., s)), lay = edge * (.42 + .58 * smoothstep(.15, .95, x));
			float ws = smoothstep(-.02, 1., w), I = ws * ws * (.10 + .90 * ws) * exp(-max(s, 0.) * .075) * (.72 + .56 * f2);
			float hot = smoothstep(.45, .98, w) * exp(-max(s, 0.) * .16);
			vec3 c = mix(mix(uCool.rgb, uMid.rgb, smoothstep(.12, .55, ws)), uHot.rgb, hot);
			col += c * lay * I * dt * 1.15 / sqrt(st / uShipX.w);
		}
		t += dt;
	}
	return col;
}

// Shear layers come loose behind the edge, run towards the axis and tear into threads
vec3 wake(vec3 ro, vec3 rd, float tS, float j) {
	vec3 A = BC + vec3(0., .5, 6.5 * clamp(-uFlow.z * 1.3, 0., 1.)), at = ro - A;
	float od = dot(at, -uFlow), dd = dot(rd, -uFlow), L = uShipY.w, RW = uShipZ.w * 1.9 + .6;
	vec3 op = at + uFlow * od, dp = rd + uFlow * dd, col = vec3(0.);
	float a = dot(dp, dp), b = dot(op, dp), c = dot(op, op) - RW * RW, D = b * b - a * c;
	if (D <= 0. || a <= 1e-6) return col;
	D = sqrt(D);
	float along = abs(dd) < 1e-4 ? 1e-4 : dd, i0 = -od / along, i1 = (L - od) / along;
	float t0 = max(max(0., (-b - D) / a), min(i0, i1)), t1 = min(min(tS, (-b + D) / a), max(i0, i1));
	if (t1 <= t0) return col;
	vec3 sx = normalize(abs(uFlow.y) < .9 ? cross(uFlow, vec3(0., 1., 0.)) : cross(uFlow, vec3(1., 0., 0.))), sy = cross(uFlow, sx);
	float dt = (t1 - t0) / uHot.w;
	for (int i = 0; i < int(uHot.w); i++) {
		vec3 p = at + rd * (t0 + dt * (float(i) + j));
		float s = dot(p, -uFlow);
		vec2 q = vec2(dot(p, sx), dot(p, sy));
		q += (vec2(textureLod(uNoise, vec3(.13, .7, s * .012 - uTime * .9), 0.).r, textureLod(uNoise, vec3(.63, .2, s * .012 - uTime * .9), 0.).r) - .5) * min(s * .09, 2.6);
		float r = length(q), Rs = uShipZ.w * mix(.92, .30, smoothstep(0., L * .30, s)) + .012 * s;
		float n = textureLod(uNoise, vec3(q * .21, s * .021 - uTime * 3.4), 0.).r, m = textureLod(uNoise, vec3(q * .75, s * .06 - uTime * 7.), 0.).g;
		float threads = smoothstep(.40, .80, n * .55 + m * .52), off = (r - Rs) / (.30 * Rs + .12);
		float ring = exp(-off * off), core = exp(-r * r / (Rs * Rs * .5 + .05)) * smoothstep(L * .12, L * .34, s);
		float fall = exp(-s / (L * .26)) * smoothstep(-.5, 9., s) * (1. - smoothstep(L * .7, L, s));
		col += mix(uMid.rgb, uCool.rgb, smoothstep(0., L * .22, s)) * (ring * .55 + core * .75) * (.08 + 1.25 * threads) * fall * dt * .17;
	}
	return col * (.86 + .14 * sin(uTime * 23.) * sin(uTime * 37. + 1.));
}

void main() {
	o = vec4(0.);
	vec3 ray = rayDir(vUv);
	mat3 T = transpose(mat3(uShipX.xyz, uShipY.xyz, uShipZ.xyz));
	vec3 rd = T * ray, ro = -(T * uShipPos.xyz), tail = -uFlow * (uShipY.w + 9.);
	// The browser version draws a box around hull and wake
	vec2 box = inBox(ro, rd, min(-HULL, -HULL + tail), max(HULL, HULL + tail));
	if (box.y <= max(box.x, 0.)) return;
	float tS = sceneDist(textureLod(uDepth, vUv, 0.).r, ray), j = ign(gl_FragCoord.xy + fract(uTime * 5.) * 53.);
	o.rgb = (shock(ro, rd, tS, j) + wake(ro, rd, tS, j)) * uShipPos.w;
}
