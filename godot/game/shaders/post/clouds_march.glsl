#[versions]
venus = "#define VENUS";
jupiter = "#define JUPITER";
gas = "";

#[compute]
#version 450
#VERSION_DEFINES
// The ray through the clouds at a third to a fifth of the size (MARCH in src/render/clouds.ts). Gas planets: the surface is a
// deformed field of heights, the ray steps onto the skin of the cloud and goes on in short growing steps behind it. Venus:
// layered density in scattered light. Results: light and the share of the scene left (oL), mean distance (oD).
#include "common.glslinc"
#include "clouds.glslinc"
#ifdef VENUS
#define DL 3.
#else
#define DL 5.2
#endif
#include "cloud_field.glslinc"
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 6, rgba16f) writeonly uniform image2D oL;
layout(set = 0, binding = 7, r32f) writeonly uniform image2D oD;

float hg(float c, float g) { float q = 1. + g * g - 2. * g * c; return (1. - g * g) / (4. * PI * q * sqrt(q)); }
float ign(vec2 p) { return fract(52.9829189 * fract(dot(p, vec2(.06711056, .00583715)))); }
vec2 rdT;       // the ray to the east and north
float hzP = 1.; // phase function of the haze, 1 = even
// Haze between and under the clouds: warm and dark in the depth
float shadeAt(float h) { return exp(-clamp((uH2.x + 3000. - h) / 15000., 0., 2.2)); }
vec3 hazeC(float h, vec3 M, float lmu, float day) {
	float s = shadeAt(h);
	vec3 c = mix(M * uDeep * 1.2, mix(M, dot(M, vec3(.33)) * airC, .62 + .38 * smoothstep(-6e3, 2e4, h)), s);
	return c * (sunC * day * hzP * (.15 + .36 * max(lmu, 0.)) * mix(.10, 1., s) + uSky * .35 * s) / PI * 1.25;
}
vec3 flash(vec3 p) {
	vec3 r = vec3(0.);
	for (int i = 0; i < 2; i++) {
		if (uFl[i].w <= 0.) continue;
		float q = length(p - uFl[i].xyz) / 1000.;
		r += vec3(.78, .86, 1.) * uFl[i].w * exp(-q / 11.) / (1. + q * q * .045);
	}
	return r;
}
ivec2 px;
void put(vec4 light, float metres) {
	imageStore(oL, px, light);
	imageStore(oD, px, vec4(metres));
}

struct Ray {
	vec3 rd;
	float mu, t0, t1, dith, cs, lmu, day, A, KK, ph0, ph1, ph2;
	vec2 lt;
	bool hitFloor, trunc, fl;
};
struct Sum { vec3 L; float T, wS, wD; };

#ifdef VENUS
void march(Ray r, inout Sum s, out float dm) {
	int steps = int(cTN.w);
	float muS = max(r.lmu, .05), t = r.t0 + r.A * r.KK * r.dith, dt;
	bool end = false;
	vec4 B, C, D;
	vec2 cq;
	for (int i = 0; i < steps; i++) {
		if (t >= r.t1) { end = true; break; }
		dt = (t - r.t0 + r.A) * r.KK;
		float h = max(altAt(t, r.mu), uH.x);
		if (t < 7000. && h > 51000. && h < 55400.) dt = min(dt, 500.);
		vec2 off = rdT * t;
		vec3 pn = r.rd * t;
		fields(off, t, B, C, D, cq);
		float lod = log2(max(1e-3, max(t * uLodK.z, dt * .10 * uK3.x * 128.))), lod2 = log2(max(1e-3, max(t * uLodK.w, dt * .10 * uK3.y * 128.)));
		float n1 = n3(pn, uK3.x, uC1, lod), n2 = n3(pn, uK3.y, uC2, lod2);
		n2 += t < 9e3 ? (n3(pn, uK3.y * 4.3, uC2 * 4.3, lod2 + 2.1) - .5) * smoothstep(9e3, 2e3, t) * .35 : 0.;
		float sg = uD.z * venDens(h, n1, n2, C, D);
		float st = t < 6e4 && abs(h - 53200.) < 3200. ? streak(uEN.x + off.x * uEN.z, uEN.y + off.y, h) * (.45 + .95 * n2) : 0.;
		float ab = st * 1.5e-3;
		sg += st * 9e-4;
		float se = (sg + ab * .6) * dt;
		if (se > 1e-5) {
			// Flow of light: two streams under the mean column, varied by two samples towards the sun
			float ta = above(h);
			vec3 q = pn + uSunDir * 700. + uUp * 500., q2 = pn + uSunDir * 2100. + uUp * 1500.;
			float o1 = venDens(h + 500. + 700. * r.lmu, n3(q, uK3.x, uC1, lod + .5), n3(q, uK3.y, uC2, lod2 + 1.), C, D);
			float o2 = venDens(h + 1500. + 2100. * r.lmu, n3(q2, uK3.x, uC1, lod + 1.), .5, C, D);
			float loc = exp(-(o1 * 1100. + o2 * 2400.) * uD.z * .42), flux = 1. / (1. + .75 * .24 * ta);
			vec3 tint = exp(-ta * vec3(.0008, .0095, .029));
			float dir = exp(-ta / muS * .22) * (r.ph0 * 2.2 + r.ph1 * 2.4) * PI * muS;
			float difu = flux * (r.lmu * .5 + .5) * r.day * (.62 + .42 * r.mu * (1. - flux * .5));
			float hi = smoothstep(61000., 69000., h);
			vec3 colour = mix(mix(uLo, uHi, smoothstep(47000., 62000., h)), vec3(1.08, .97, .79), hi);
			vec3 src = sunC * tint * colour * (dir * mix(loc, .35 + .65 * loc, hi) * 1.3 + difu * (.20 + 1.25 * loc)) / PI + uHi * uSky * .03 * flux;
			if (r.fl) src += flash(pn) * .3;
			float tr = exp(-se);
			src *= mix(vec3(1.), vec3(.36, .235, .135), clamp(st * 1.2, 0., 1.));
			s.L += s.T * src * (1. - tr) * exp(-ab * vec3(.45, .95, 1.9) * min(dt, 1800.));
			s.wD += t * s.T * (1. - tr);
			s.wS += s.T * (1. - tr);
			s.T *= tr;
			if (s.T < .012) { s.T = 0.; break; }
		}
		t += dt;
	}
	if (!end && s.T > 0.) {
		r.hitFloor = false;
		r.trunc = true;
		r.t1 = min(t, r.t1);
	}
	dm = s.wS > 1e-4 ? s.wD / s.wS : r.t1;
	if (s.T > 0. && (r.hitFloor || r.trunc)) {
		float fl2 = 1. / (1. + .18 * above(uH0));
		s.L += s.T * uDeep * sunC * fl2 * (.4 + .6 * max(r.lmu, 0.)) * r.day / PI * .8;
		s.T = 0.;
	}
}
#else
// Colour of the map under the point the ray looks at
vec3 mapColour(Ray r, float k) {
	float tc0 = uFar * .6, c = max(uH0 - uH2.y, 100.);
	if (r.mu < 0.) {
		float q = r.mu * r.mu - 4. * k * c;
		if (q > 0.) tc0 = clamp(2. * c / (-r.mu + sqrt(q)), 1e3, uFar * .6);
	}
	tc0 = mix(4e4, tc0, smoothstep(2e3, 2.2e4, c) * smoothstep(.05, 0., r.mu));
	float lod = max(uMapL, log2(max(1., uPix * tc0 * tc0 / (max(uH0 - uH2.x, 6e3) * 5e4))));
	vec3 M = textureLod(uMap, uUv0 + rdT * min(tc0, uFar) * uJ.xy, lod).rgb;
	float lu = dot(M, vec3(.2126, .7152, .0722));
	return max(lu + (M - lu) * uGS, .0) * cGT.rgb;
}

// Thin veil of ice above everything
void cirrus(Ray r, float k, vec3 cHi2, float dm, inout Sum s) {
	float c2 = uCirH - uH0, tc = -1.;
	if (c2 > 0.) {
		if (r.mu > -.0001) tc = 2. * c2 / (r.mu + sqrt(r.mu * r.mu + 4. * k * c2));
	} else if (r.mu < 0.) {
		float q = r.mu * r.mu + 4. * k * c2;
		if (q > 0.) tc = 2. * -c2 / (-r.mu + sqrt(q));
	}
	if (tc <= 0. || tc >= uFar * 1.2) return;
	vec2 o = rdT * tc;
	float l = log2(max(1e-6, tc * uLodK.x));
	vec4 a = textureLod(uTile, uJ.zw * .31 + o * vec2(uK3.z * .34, uK3.z * .9), max(0., l + 1.2));
	vec4 b = textureLod(uTile, uJ.wz * .17 + o * vec2(uK3.z * .07, uK3.z * .19), max(0., l - 1.));
	float w = smoothstep(.35, 1., a.g) * smoothstep(.40, .85, b.r) * uCir * smoothstep(uFar * 1.2, uFar * .4, tc) * smoothstep(1.7e5, 6e4, uH0);
	w = 1. - exp(-w * min(6., .55 / max(abs(r.mu), .05)));
	vec3 cc = cHi2 * sunC * (r.ph1 * 3.4 + .5 * max(r.lmu, 0.) / PI) + cHi2 * uSky * .4 / PI;
	float vis = tc < dm ? 1. : s.T;
	s.L = mix(s.L, cc, w * vis);
	s.T *= 1. - w;
}

// Optical depth towards the sun
float shadow(Ray r, float h, vec2 off, vec3 pn, float cv, vec4 B, vec4 C) {
	float od = 0., ls = 1200., lp = 0.;
	int steps = int(cTA.w);
	for (int j = 0; j < steps; j++) {
		float l = lp + ls * (.35 + .6 * r.dith);
		lp += ls;
		ls *= 2.8;
		float hh = h + l * r.lmu + l * l * (1. - r.lmu * r.lmu) / (2. * uRl);
		if (hh > uH.z) break;
		vec4 D2 = textureLod(uTile, uJ.zw + (off + wob(hh, off) + r.lt * l + (C.rg - .5) * 12000.) * uK3.z, DL);
		float s2 = shapeOf(B, C, D2), c2 = cellOf(s2, B, C, D2);
		float ff = body(hh, topOf(s2, c2), c2, cv, n3(pn + uSunDir * l, uK3.x, uC1, 2.), 0., B, D2);
		od += clamp(ff / uH2.w, 0., 1.) * ls / 2.8 * uD.z;
	}
	return od;
}

void march(Ray r, inout Sum s, out float dm) {
	int steps = int(cTN.w);
	float k = (1. - r.mu * r.mu) / (2. * uRl), top = uH.z, flo = uH.x;
	vec3 M = mapColour(r, k);
	float ml = max(dot(M, vec3(.3, .55, .15)), 1e-3);
#ifdef JUPITER   // keeps the colour of the map
	const float grey = 0.;
	vec3 puff = mix(M, vec3(ml), .15) * vec3(1.30, 1.22, 1.08);
	const float puffK = .6;
#else
	const float grey = .42;
	vec3 puff = ml * vec3(1.30, 1.26, 1.19);
	const float puffK = .75;
#endif
	vec3 high = mix(M, vec3(ml), grey) * uHi * 1.22, low = M * uLo;
	float t = r.t0 + (uH0 > top ? 3000. : 400.) * r.dith, dt = 300., pf = -1., fin = 0., px3 = max(uLodK.w, .007 * uK3.y * 128.);
	bool end = false, refd = false;
	vec4 B, C, D;
	vec2 cq;
	for (int i = 0; i < steps; i++) {
		if (t >= r.t1) { end = true; break; }
		float h = altAt(t, r.mu);
		if (h > top + 300.) {
			if (r.mu > 0.) { end = true; break; }
			dt = max((h - top) * .8, 500.);
			t += dt;
			continue;
		}
		h = max(h, flo);
		vec2 off = rdT * t;
		vec3 pn = r.rd * t;
		float lw = max(1., log2(max(1e-3, t * uLodK.z * 2.)) + .5);
		gW = (vec2(n3(pn, uK3.x * 2., uC1 * 2., lw), n3(pn, uK3.x * 2., uC1 * 2. + vec3(.37, .61, .13), lw)) - .5) * 8600.;
		fields(off + wob(h, off), t, B, C, D, cq);
		float sp = shapeOf(B, C, D), cell = cellOf(sp, B, C, D), cv = clamp(cell * 1.5 + smoothstep(.45, .95, D.r) * sp * .45, 0., 1.), tH = topOf(sp, cell);
		float n1 = .52, e = 0., nC = C.r - .5, g = tH - h;
		if (g > -uD.x * .75 - 9000. || uAnv > 0. && abs(h - ANV) < 9000. && cell > .02) {
			n1 = n3(pn, uK3.x, uC1, max(1.5, log2(max(1e-3, t * px3 * uK3.x / uK3.y)) + .6));
			float fine = smoothstep(3.2e5, 9e4, t);
			vec4 Cf = textureLod(uTurb, cq, max(.6, log2(max(1e-6, t * uLodK.x))));
			nC = Cf.r - .5;
			tH += (Cf.r - C.r) * uK3.w * (1. - .6 * cv) * smoothstep(6e3, 5e4, t);
			nC *= smoothstep(4e3, 5e4, t);
			if (fine > 0.) {
				float l2 = log2(max(1e-3, t * px3));
				e = (n3(pn, uK3.y, uC2, l2) - .60) * uD.y * fine * (.30 + .9 * cv);
				float nr = smoothstep(8e4, 1.5e4, t);
				if (nr > 0.) {   // cauliflower: sharp notches between round domes
					float q = n3(pn, uK3.y * 4.3, uC2 * 4.3, l2 + 2.1);
					e += ((q - .5) * .40 + (.34 - abs(q * 2. - 1.)) * .42) * uD.y * nr * (.45 + .55 * cv);
				}
			}
		}
		float f = body(h, tH, cell, cv, n1, e, B, D);
		float away = length(pn - uClr.xyz) - uClr.w;
		if (away < 6e3) f = min(f, away + (n1 - .52) * 3500. + e * .4);   // clearing around the floaters with a swollen edge
		if (f > 0. && pf < 0. && !refd && i > 0) {   // secant onto the skin of the cloud
			t -= dt * clamp(f / (f - pf), 0., .97);
			refd = true;
			fin = 0.;
			pf = -1e-3;
			dt = 1.;
			continue;
		}
		float soft = uH2.w * mix(1., .26, cv), xt = uD.z * (1. + 1.6 * cv), dn = clamp(f / soft, 0., 1.), s0 = max(180., t * .007);
		dt = f > 0. ? s0 * (1. + fin * .75) * (.8 + .4 * r.dith) : max(-f * .5, (t - r.t0 + r.A) * mix(.036, r.KK * 1.15, smoothstep(.3, 1., float(i) / float(steps))));
		if (f > 0.) fin += 1.;
		else {
			fin = 0.;
			if (f < -600.) refd = false;
		}
		pf = f;
		dt = min(dt, r.t1 - t + 1.);
		float sg = dn * xt, hz = uD.w * exp(clamp((uH2.x + 2000. - h) / 6500., 0., 3.4));
#ifdef JUPITER
		// Veils of ice: they fall from the anvils, drawn aslant by the wind
		if (cell > .05 && h < ANV && h > -6000.) {
			float y = (ANV - h) / 1000.;
			float v = textureLod(uTile, (off + vec2(120., 45.) * y * y * .32 + vec2(700., 200.) * y) * uK3.z * 4.6 + .37, max(1.5, log2(max(1e-6, t * uLodK.y)) + 2.4)).r;
			hz += 1.3e-4 * smoothstep(.52, .95, v) * smoothstep(.05, .40, cell) * smoothstep(0., 3., y) * smoothstep(29.5, 12., y);
		}
#endif
		if (sg + hz > 1e-8) {
			vec3 src = vec3(0.), hc = hazeC(h, M, r.lmu, r.day);
			if (dn > 0.) {
				float od = shadow(r, h, off, pn, cv, B, C);
				float inside = clamp((tH - h) / (uH2.y - uH2.x + uH2.z * .5), 0., 1.), nn = nC * uAmp.z * 3.4 + (B.r - .5) * uAmp.y * 2.6;
				vec3 tw = exp(nn * 1.35) * mix(vec3(1.), nn < 0. ? cGLo.rgb : cGHi.rgb, clamp(abs(nn) * 2.4, 0., 1.) * .75 * (1. - .5 * cv));
				vec3 col = mix(mix(high, puff, cv * puffK), low, clamp(inside * 1.2 + .22 - .55 * cv + .3 * (.5 - B.g), 0., 1.)) * tw;
#ifdef JUPITER   // ochre streaks beside cream heads
				col *= mix(vec3(1.), vec3(1.03, .78, .55), .75 * smoothstep(.32, .58, B.g * .55 + C.r * .45) * (1. - .45 * cv));
#endif
				float powd = 1. - .55 * exp(-f / 700.) * (1. - max(r.cs, 0.));
				vec3 sun = sunC * (r.ph0 * exp(-od) * 1.35 + r.ph1 * 1.35 * exp(-od * .40) + r.ph2 * .95 * exp(-od * .16)) * powd * 2.9;
				vec3 amb = uSky * (.22 + .78 * exp(-inside * 2.2)) / PI * .9 + sunC * r.day * max(r.lmu, .03) * mix(vec3(.10), uDeep * .22, inside) * exp(-inside * 1.6) / PI;
				src = col * (sun + amb);
				if (r.fl) src += col * flash(pn);
			}
			float se = sg + hz;
			src = (src * sg + hc * hz) / se;
			float tr = exp(-se * dt);
			s.L += s.T * src * (1. - tr);
			float w = s.T * (1. - exp(-sg * dt)) + s.T * (1. - tr) * .15;
			s.wD += t * w;
			s.wS += w;
			s.T *= tr;
			if (s.T < .012) { s.T = 0.; break; }
		}
		t += dt;
	}
	if (!end && s.T > 0. && t < r.t1 * .8) {
		r.hitFloor = false;
		r.trunc = true;
		r.t1 = t;
	}
	dm = s.wS > 1e-4 ? s.wD / s.wS : r.t1;
	// The deep deck or the distance closes the picture, the distance in haze
	vec3 farC = M * sunC * (pow(max(r.lmu, 0.) + .02, .9) * .92 * r.day + .01) / PI;
	farC = mix(farC, mix(farC, vec3(dot(farC, vec3(.33))), .5) * .72 + uSky * .12, .65);
	float he = altAt(r.t1, r.mu);
	farC = mix(hazeC(he, M, r.lmu, r.day), farC, smoothstep(uH2.x, uH2.y + 4e3, he));
	if (s.T > 0. && r.hitFloor) {
		fields(rdT * r.t1, r.t1, B, C, D, cq);
		s.L += s.T * hazeC(flo, M, r.lmu, r.day) * (.55 + .9 * C.g);
		s.T = 0.;
	} else if (s.T > 0. && r.trunc) {
		s.L += s.T * farC;
		dm = mix(dm, r.t1, s.T);
		s.T = 0.;
	}
	if (uCir > 0.) cirrus(r, k, high, dm, s);
}

// Air up to the mean distance (Rayleigh and the haze of the atmosphere)
void air(Ray r, float dm, inout Sum s) {
	float he = max(-3e4, altAt(dm, r.mu)), hm = max(-3e4, .5 * (uH0 + he)), dh = uH0 - he;
	vec2 ho = uHaze.xy, da = abs(dh) < 800. ? exp(-hm / ho) : ho * (exp(-he / ho) - exp(-uH0 / ho)) / dh;
	vec3 sr = uRay * da.x, sm = uMie * da.y;
	float q = shadeAt(min(uH0, hm));
	q *= q;
	vec3 dk = mix(uDeep, vec3(1.), q) * q;
	sr *= dk;
	sm *= dk;
	vec3 ex = sr + sm + uMieA * da.y + 1e-12, Ta = exp(-ex * dm);
	vec3 single = sunC * r.day * (sr * 3. / (16. * PI) * (1. + r.cs * r.cs) + sm * (hg(r.cs, uHaze.z) * .7 + .3 / (4. * PI)));
	vec3 La = (single + (uSky + sunC * max(r.lmu, 0.) * uHaze.w * .6) * (sr + sm) / (4. * PI)) / ex * (1. - Ta);
	s.L = s.L * Ta + La * (1. - s.T);
}
#endif

// Where the ray enters the layer of clouds and where it leaves it. False: it misses.
bool span(inout Ray r) {
	float k = (1. - r.mu * r.mu) / (2. * uRl), top = uH.z, mu = r.mu;
	r.t0 = 0.;
	r.hitFloor = r.trunc = false;
	if (uH0 > top) {
		float c = uH0 - top, q = mu * mu - 4. * k * c;
		if (mu >= 0. || q <= 0.) return false;
		r.t0 = 2. * c / (-mu + sqrt(q));
	}
	float c = max(uH0 - uH.x, 1.), q = mu * mu - 4. * k * c;
	if (mu < 0. && q > 0.) {
		r.t1 = 2. * c / (-mu + sqrt(q));
		r.hitFloor = true;
	} else {
		float c2 = top - uH0, root = sqrt(max(0., mu * mu + 4. * k * c2));
		r.t1 = mu > 0. ? 2. * c2 / (mu + root) : (-mu + root) / (2. * k);
	}
	if (r.t1 > uFar) {
		r.t1 = uFar;
		r.hitFloor = false;
		r.trunc = true;
	}
	return r.t1 > r.t0;
}

void main() {
	px = ivec2(gl_GlobalInvocationID.xy);
	if (any(greaterThanEqual(px, ivec2(uRes)))) return;
	Ray r;
	r.rd = rayDir((vec2(px) + .5 + uJit) / uRes);
	r.mu = dot(r.rd, uUp);
	rdT = vec2(dot(r.rd, uE1), dot(r.rd, uN1));
	if (uFade <= 0. || !span(r)) { put(vec4(0., 0., 0., 1.), 1e6); return; }
	r.dith = fract(ign(vec2(px.x, uRes.y - 1. - px.y) + .5) + uFrame * .61803399);
	r.cs = dot(r.rd, uSunDir);
	r.lt = vec2(dot(uSunDir, uE1), dot(uSunDir, uN1));
	r.lmu = dot(uSunDir, uUp);
	r.day = smoothstep(-.10, .06, r.lmu);
	r.A = uH0 > uH.z ? 9000. : 3000.;
	r.KK = exp(log(1. + (r.t1 - r.t0) / r.A) / cTN.w) - 1.;
	r.ph0 = mix(hg(r.cs, .78), hg(r.cs, -.25), .32);
	r.ph1 = mix(hg(r.cs, .42), hg(r.cs, -.12), .35);
	r.ph2 = 1. / (4. * PI);
	hzP = mix(1., r.ph1 * 4. * PI, .55);
	r.fl = uFl[0].w + uFl[1].w > 0.;
	Sum s = Sum(vec3(0.), 1., 0., 0.);
	float dm;
	march(r, s, dm);
#ifndef VENUS
	air(r, dm, s);
#endif
	// Into the view of the globe: with height and in the distance
	float f = uFade;
	if (uH0 > uH.z) f *= 1. - smoothstep(uFar * .45, uFar * .95, dm);
	put(vec4(max(s.L * f, 0.), mix(1., s.T, f)), clamp(dm, 1., 1e6));
}
