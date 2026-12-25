#[versions]
enceladus_single = "#define ENCELADUS";
enceladus_multisampled = "#define ENCELADUS_MULTISAMPLED";
io_single = "#define IO";
io_multisampled = "#define IO_MULTISAMPLED";
triton_single = "#define TRITON";
triton_multisampled = "#define TRITON_MULTISAMPLED";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// Plumes at reduced size (ENC, IO and TRI in src/render/plumes.ts): the ray is integrated in the axes of the body with the
// same densities as core/Game/PlumeSources.cs. Result: light, and how much of the scene behind is left.
#ifdef ENCELADUS_MULTISAMPLED
#define ENCELADUS
#define MULTISAMPLED
#endif
#ifdef IO_MULTISAMPLED
#define IO
#define MULTISAMPLED
#endif
#ifdef TRITON_MULTISAMPLED
#define TRITON
#define MULTISAMPLED
#endif
#include "common.glslinc"
#define DEPTH_BINDING 1
#include "depth.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
#define NJ 56
// Written by Render/Post/PlumeStage.cs
layout(set = 0, binding = 2, std140) uniform Plumes {
	vec4 uCam;        // camera on the axes of the body in m; w = radius
	vec4 uSun;        // direction to the sun; w = frame 0…63
	vec4 uLight;      // sunlight; w = 1 with the camera inside of the plume
	vec4 uTurn[3];    // columns: from reference axes to those of the body; w of the first = steps, of the second = density
	vec4 uSrcK;       // strength of the four sources
	vec4 uSrcP[4];    // stripes (across, from, to) or direction and height in m
	vec4 uWind[4];
	vec4 uJP[NJ];     // single jets: foot relative to the camera in km, strength
	vec4 uJA[NJ];     // axis, scale height in km
};
#define uCamB uCam.xyz
#define uR uCam.w
#define uSunB uSun.xyz
#define uE uLight.xyz
#define uH0 uLight.w

float hg(float c, float g) { float q = 1. + g * g - 2. * g * c; return (1. - g * g) / (4. * PI * q * sqrt(q)); }
float ign(vec2 p) { return fract(52.9829189 * fract(dot(p, vec2(.06711056, .00583715)))); }
vec2 sph(vec3 ro, vec3 rd, float R) {
	float b = dot(ro, rd), r = length(ro), c = (r - R) * (r + R), d = b * b - c;
	if (d < 0.) return vec2(-1.);
	d = sqrt(d);
	return vec2(-b - d, -b + d);
}
float sunVis(vec3 p) {
	float b = dot(p, uSunB);
	if (b > 0.) return 1.;
	float q = length(p - uSunB * b);
	return smoothstep(uR * .9985, uR * 1.0025, q);
}

#ifdef ENCELADUS
// Edge of the shadow: soft, and at the foot some light from Saturn is left
float lit(vec3 p) {
	float b = dot(p, uSunB);
	if (b > 0.) return 1.;
	float q = length(p - uSunB * b) / uR;
	return mix(.10, 1., smoothstep(.982, 1.006, q));
}

// Veil between the jets, curtain i at point p: distance across (km), width w (km), density d
float curt(vec3 p, int i, out float w, out float d) {
	float r = length(p), h = max((r - uR) * 1e-3, 0.);
	vec2 xy = vec2(p.x, -p.z) / r * uR * 1e-3;
	float s = dot(xy, vec2(-.79, .613)), c = dot(xy, vec2(.613, .79));
	vec4 q = uSrcP[i];
	float fi = float(i);
	float cc = c - q.x - h * .10 * sin(s * .11 + fi * 1.9);
	w = .35 + h * .115 + h * h * .0003;
	float ss = s - h * .09 * sin(s * .075 + fi * 2.7);
	float win = smoothstep(q.y - 4., q.y + 6., ss) * (1. - smoothstep(q.z - 6., q.z + 4., ss));
	float j = mix(.17 + .09 * sin(ss * .31 + fi * 2.1), .42, smoothstep(4., 95., h));
	float v = (exp(-h / 42.) + .16 * exp(-h / 110.)) * (1. - smoothstep(250., 330., h)) * (.45 + 1.1 * exp(-h / 7.));
	d = win * j * v * (.42 / (w + .08)) * (1. - smoothstep(-3e4, 0., p.y));
	return cc;
}

void main() {
	vec3 rds = rayDir(vUv), rd = mat3(uTurn[0].xyz, uTurn[1].xyz, uTurn[2].xyz) * rds;
	float zs = sceneDist(depthAt(vUv), rds);
	int steps = int(uTurn[0].w + .5);
	o = vec4(0., 0., 0., 1.);
	vec2 a = sph(uCamB, rd, uR + 320e3);
	if (a.y <= 0.) return;
	float t0 = max(0., a.x), t1 = min(a.y, zs);
	vec2 g = sph(uCamB, rd, uR - 2e3);
	if (g.x > 0.) t1 = min(t1, g.x);
	// A cylinder around the south pole (radius 190 km) bounds the way
	vec2 cx = uCamB.xz, dx = rd.xz;
	float A = dot(dx, dx), B = dot(cx, dx), C = dot(cx, cx) - 190e3 * 190e3;
	float D = B * B - A * C;
	if (D < 0.) return;
	D = sqrt(D);
	t0 = max(t0, (-B - D) / max(A, 1e-9));
	t1 = min(t1, (-B + D) / max(A, 1e-9));
	if ((uCamB + rd * t0).y > 0. && (uCamB + rd * t1).y > 0.) return;
	if (t1 <= t0) return;
	float j = fract(ign(gl_FragCoord.xy) + uSun.w * .618034), sum = 0., w, d;
	// For each curtain: divide the way into parts, and sample finely only where the ray touches the curtain
	for (int i = 0; i < 4; i++) {
		float ta = t0, wa, fa = curt(uCamB + rd * t0, i, wa, d);
		for (int n = 0; n < 6; n++) {
			float u = (float(n) + 1.) / 6., tb = t0 + (t1 - t0) * (a.x > 0. ? u : u * u), da = tb - ta, wb, fb = curt(uCamB + rd * tb, i, wb, d);
			bool cr = fa * fb < 0.;
			if (cr || abs(fa) < 2.3 * wa || abs(fb) < 2.3 * wb) {
				float tm = abs(fa) < abs(fb) ? ta : tb;
				if (cr) {
					float u0 = ta, u1 = tb, f0 = fa, f1 = fb;
					for (int k = 0; k < 4; k++) {
						tm = mix(u0, u1, clamp(f0 / (f0 - f1), .05, .95));
						float fm = curt(uCamB + rd * tm, i, w, d);
						if (fm * f0 > 0.) {
							u0 = tm;
							f0 = fm;
						} else {
							u1 = tm;
							f1 = fm;
						}
					}
				} else {
					curt(uCamB + rd * tm, i, w, d);
				}
				float e = da * .02, f1 = curt(uCamB + rd * (tm - e), i, wb, d), f2 = curt(uCamB + rd * (tm + e), i, wb, d);
				float hw = 2.2 * w / max(abs(f2 - f1) / (2. * e), 1e-7);
				float q0 = max(ta, tm - hw), q1 = min(tb, tm + hw), dt = (q1 - q0) / float(steps);
				if (dt > 0.) for (int k = 0; k < steps; k++) {
					vec3 p = uCamB + rd * (q0 + (float(k) + j) * dt);
					float cc = curt(p, i, w, d);
					sum += d * exp(-cc * cc / (w * w)) * dt * lit(p);
				}
			}
			ta = tb;
			fa = fb;
			wa = wb;
		}
	}
	// Single jets: slender core and halo, each integrated in closed form (closest approach of view and axis). Without samples
	// there is no comb pattern.
	float te = t1 * 1e-3;
	for (int i = 0; i < NJ; i++) {
		vec4 J = uJP[i], X = uJA[i];
		float b = dot(rd, X.xyz), pr = dot(J.xyz, rd), s2 = max(1. - b * b, 1e-4), v = clamp((pr * b - dot(J.xyz, X.xyz)) / s2, 0., 280.), tm = pr + v * b;
		vec3 q = rd * tm - J.xyz - X.xyz * v;
		float w2 = .30 + .12 * v, d2 = dot(q, q);
		if (d2 > w2 * w2 * 6.) continue;
		float w1 = .07 + .034 * v, wl = w2 / sqrt(s2), fr = smoothstep(-wl, wl, tm) * smoothstep(-wl, wl, te - tm);
		if (fr <= 0.) continue;
		sum += 1e3 * J.w * fr * (exp(-v / X.w) + .10 * exp(-v / 95.)) * (.42 * exp(-d2 / (w1 * w1)) / w1 + .45 * exp(-d2 / (w2 * w2)) / w2) / sqrt(s2 + .02) * lit(uCamB + rd * tm * 1e3);
	}
	float tau = sum * uTurn[1].w;
	float c = dot(rd, uSunB);
	float ph = hg(c, .90) * .30 + hg(c, .62) * .45 + hg(c, -.1) * .25;
	ph = mix(ph, .16 + ph / (1. + ph * 3.), uH0);
	float ms = (1. - exp(-tau)) * mix(1., .42, uH0);
	o = vec4(uE * ms * ph * 3.2 * vec3(.94, .975, 1.), exp(-tau * .55));
}
#endif

#ifdef IO
#define STEPS 16
float dens(vec3 p, vec3 n, float H) {
	float r = length(p), h = r - uR;
	if (h < 0.) return 0.;
	vec3 q = p / r;
	float rho = length(q - n * dot(q, n)) * uR;
	if (dot(q, n) < 0.) return 0.;
	float x = rho / (2.05 * H);
	float he = H * (1. - x * x);
	float w = H * (.035 + .05 * x);
	float az = atan(dot(q, normalize(cross(n, vec3(.1, 1., .2)))), dot(q, normalize(cross(n, cross(n, vec3(.1, 1., .2))))));
	float fil = .72 + .28 * sin(az * 19. + sin(az * 7.) * 2.);
	float e = (h - he) / w;
	float shell = exp(-e * e) * (.55 + .9 * x) * fil * (1. - smoothstep(.9, 1.02, x));
	float inn = h < he ? .13 * fil : 0.;
	float jw = H * (.03 + .10 * h / H);
	float jet = 1.8 * exp(-rho * rho / (jw * jw)) * (1. - smoothstep(H * .5, H * 1.05, h));
	return shell + inn + jet;
}

void main() {
	vec3 rds = rayDir(vUv), rd = mat3(uTurn[0].xyz, uTurn[1].xyz, uTurn[2].xyz) * rds;
	float zs = sceneDist(depthAt(vUv), rds);
	o = vec4(0., 0., 0., 1.);
	vec2 g = sph(uCamB, rd, uR);
	if (g.x > 0.) zs = min(zs, g.x);
	float j = fract(ign(gl_FragCoord.xy) + uSun.w * .618034);
	float c = dot(rd, uSunB);
	float ph = hg(c, .72) * .5 + .5 * (3. / (16. * PI)) * (1. + c * c);
	vec3 L = vec3(0.);
	float T = 1.;
	for (int i = 0; i < 4; i++) {
		vec4 P = uSrcP[i];
		float k = uSrcK[i];
		if (k <= 0.) continue;
		vec3 cn = P.xyz * (uR + P.w * .2);
		vec2 a = sph(uCamB - cn, rd, P.w * 2.25);
		if (a.y <= 0.) continue;
		float t0 = max(0., a.x), t1 = min(a.y, zs);
		if (t1 <= t0) continue;
		float dt = (t1 - t0) / float(STEPS), s = 0.;
		for (int q = 0; q < STEPS; q++) {
			vec3 p = uCamB + rd * (t0 + (float(q) + j) * dt);
			float d = dens(p, P.xyz, P.w);
			if (d > 0.) s += d * sunVis(p);
		}
		float tau = s * dt / P.w * k * .085;
		L += uE * (1. - exp(-tau)) * ph * vec3(.70, .86, 1.12) * 15.;
		T *= exp(-tau * .5);
	}
	o = vec4(L, T);
}
#endif

#ifdef TRITON
float n1(float x) { return .5 + .28 * sin(x) + .22 * sin(x * 2.37 + 1.3); }

void main() {
	vec3 rds = rayDir(vUv), rd = mat3(uTurn[0].xyz, uTurn[1].xyz, uTurn[2].xyz) * rds;
	float zs = sceneDist(depthAt(vUv), rds);
	o = vec4(0., 0., 0., 1.);
	vec2 a = sph(uCamB, rd, uR + 11e3);
	if (a.y <= 0.) return;
	float T0 = max(0., a.x), T1 = min(a.y, zs);
	vec2 g = sph(uCamB, rd, uR - 3e3);
	if (g.x > 0.) T1 = min(T1, g.x);
	if (T1 <= T0) return;
	float j = fract(ign(gl_FragCoord.xy) + uSun.w * .618034);
	float tau = 0.;
	float c = dot(rd, uSunB);
	for (int i = 0; i < 4; i++) {
		vec4 P = uSrcP[i];
		float k = uSrcK[i];
		if (k <= 0.) continue;
		vec3 n = P.xyz, wd = uWind[i].xyz, sd = cross(n, wd);
		vec3 ro = uCamB - n * uR;
		// Two parts: the column (closest approach to its axis), and the flag
		{
			vec3 rp = rd - n * dot(rd, n), op = ro - n * dot(ro, n);
			float tm = clamp(-dot(op, rp) / max(dot(rp, rp), 1e-6), T0, T1);
			float w = 1500.;
			float t0 = max(T0, tm - w / max(length(rp), .05)), t1 = min(T1, tm + w / max(length(rp), .05));
			if (t1 > t0) {
				float dt = (t1 - t0) / 12.;
				for (int q = 0; q < 12; q++) {
					vec3 p = ro + rd * (t0 + (float(q) + j) * dt);
					float h = length(uCamB + rd * (t0 + (float(q) + j) * dt)) - uR;
					float bk = smoothstep(6700., 8300., h);
					float x = dot(p, wd) - h * .035 - 1500. * bk * bk, y = dot(p, sd) - h * .012 * sin(h * 7e-4 + float(i) * 2.);
					float s = 120. + h * .046 + h * h * 2.4e-6 + 1500. * bk * bk;
					float bl = n1(h * .0031 - uTime * .05 + float(i) + 1.2 * sin((x + y) * .004));
					s *= .86 + .28 * bl;
					float d = exp(-(x * x + y * y) / (s * s)) * (250. / s) * (.70 + .5 * bl) * mix(1.5, .75, smoothstep(0., 5000., h)) * (1. - smoothstep(7300., 8900., h)) * smoothstep(-200., 60., h);
					tau += d * dt * k * 2.5e-3;
				}
			}
		}
		{
			vec2 b = sph(uCamB - n * (uR + 8e3) - wd * 60e3, rd, 75e3);
			if (b.y > 0.) {
				float t0 = max(T0, b.x), t1 = min(T1, b.y);
				if (t1 > t0) {
					float dt = (t1 - t0) / 16.;
					for (int q = 0; q < 16; q++) {
						vec3 p = uCamB + rd * (t0 + (float(q) + j) * dt);
						float h = length(p) - uR;
						vec3 v = p - n * uR;
						float x = dot(v, wd), y = dot(v, sd);
						if (x < -1600. || x > 130e3) continue;
						float sy = 1100. + x * .10, sz = 430. + x * .020;
						float pf = n1(x * 3.1e-4 + y * 2.3e-4 + float(i) * 3. - uTime * .004) * n1(x * 7.3e-4 - y * 8.1e-4 + h * .0011 + float(i));
						float my = 2200. * sin(x * 4.2e-5 + float(i) * 2.) * smoothstep(0., 3e4, x);
						float zc = 7900. + 250. * sin(x * 9e-5) + 120. * sin(x * 7e-4 + float(i));
						float e = (y - my) / sy, z = (h - zc) / sz;
						float d = exp(-e * e - z * z) * (1100. / sy) * exp(-x / 60e3) * (.25 + 2.4 * pf) * smoothstep(-1600., 1500., x);
						tau += d * dt * k * 1.9e-4;
					}
				}
			}
		}
	}
	float ph = hg(c, .7) * .6 + hg(c, -.2) * .4;
	float op = 1. - exp(-tau);
	vec3 L = uE * op * (ph * .17 + .018) * vec3(1., .90, .80);
	o = vec4(L * sunVis(uCamB + rd * T0 + uSunB * 1.), 1. - op * .92);
}
#endif
