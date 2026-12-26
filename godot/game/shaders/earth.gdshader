shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, cull_disabled;
// FRAG of src/render/earth.ts: day map, glint of the sea (Cox-Munk, GGX), clouds in 6.5 km height with parallax and shadows on
// themselves and the ground, lights of the cities, moonlight. One draw call.
#include "globe.gdshaderinc"
#include "world_map.gdshaderinc"
uniform sampler2D uDay : source_color, hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uNight : source_color, hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uWater : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uCloud : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uTile : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 uMoonB;
uniform vec3 uMoonE;
uniform float uDrift;

const float HC = 6500.;
const float PI_ = 3.14159265;
// What every read of a map needs: derivatives of the map, metres per pixel, metres per unit of the map (east, north), row of the map
struct Px { vec2 dx; vec2 dy; float m; vec2 k; float row; };

void vertex() {
	vec3 dir, rel;
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * globeVertex(VERTEX, dir, rel), 1.);
	vD = dir;
	vPb = rel;
}

vec4 tile(Px p, vec2 uv, vec2 n, vec2 o) { return textureGrad(uTile, uv * n + o, p.dx * n, p.dy * n); }
// Turned, against visible repetition
vec4 tileR(Px p, vec2 uv, vec2 n) {
	mat2 R = mat2(vec2(.7986, .6018), vec2(-.6018, .7986));
	return textureGrad(uTile, R * (uv * n), R * (p.dx * n), R * (p.dy * n));
}
float h2(vec2 p) { vec3 q = fract(vec3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }

// Cumulus: one dome per cell that grows with the cover; neighbours merge like cauliflower. px = pixel in cells
float puff(vec2 p, float cov, float px) {
	if (cov < .02) return 0.;
	if (px > .42) return cov * .62;
	vec2 i = floor(p), f = p - i;
	float m = 0.;
	for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
		vec2 g = vec2(float(x), float(y)), c = i + g;
		float h = h2(c + 3.1), r = (.22 + .62 * h) * smoothstep(h * .42, h * .42 + .34, cov);
		if (r < .03) continue;
		vec2 q = g + .5 + (vec2(h2(c + 11.7), h2(c + 29.3)) - .5) * .9 - f;
		float d = 1. - dot(q, q) / (r * r);
		if (d > 0.) m = max(m, smoothstep(.8 * px, 2.2 * px, r) * smoothstep(0., .95, d) * (.24 + .95 * r));   // domes below two pixels fade instead of flashing
	}
	return mix(m, cov * .62, smoothstep(.16, .42, px));
}

// Thickness 0…1 of the low clouds: satellite map for the large systems, in it fields of cumulus, closed decks or clear air.
// cir = veil of high clouds 0…1, a half transparent layer of its own
float cloud(Px p, vec2 uv, float fine, out float cir) {
	vec4 w4 = tile(p, uv, vec2(31., 17.), vec2(0.));
	vec2 w = w4.bg - .5;
	float m = worldMap(uCloud, uv + w * vec2(.00045, .0005), p.dx, p.dy, p.row).r;
	vec2 n1 = vec2(64., 37.), n2 = vec2(290., 163.);
	vec4 a = textureGrad(uTile, uv * n1 + vec2(.3, .1), max(abs(p.dx * n1), .006), max(abs(p.dy * n1), .006));   // blurred: the dark veins of the tile would look like worms
	float edge = m * (1. - m) * 4., broken = smoothstep(.02, .13, m), e = (a.r - .5) * .62;
	cir = a.g;
	float v = m * 1.12 + e * (.46 * edge + .16) * broken;
	v = mix(v, m * (.55 + .9 * cir), smoothstep(.45, .12, m) * .45);
	if (fine > 0.) {
		vec4 b = textureGrad(uTile, (uv + w * .00006) * n2 + vec2(.7, .2), max(abs(p.dx * n2), .008), max(abs(p.dy * n2), .008)), h = tile(p, uv, vec2(13., 8.), vec2(.37, .61));
		float conv = smoothstep(.34, .70, h.r * .7 + w4.r * .3);   // region: 1 = cumulus, 0 = layers or clear
		float big = a.r * .6 + w4.r * .4, mid = b.r * .6 + a.r * .4;
		float cov = clamp(m * 1.05 + (big - .52) * (.55 * edge + .12) * broken + conv * (1. - smoothstep(.05, .35, m)) * max(0., big - .52) * 1.5, 0., 1.);
		// Cumulus in three sizes, arranged in heaps and streets; the small ones are thin
		float cl = smoothstep(.30, .74, mid);
		vec2 P = uv * p.k + w * 1400. + (b.bg - .5) * vec2(5200., 3800.);
		float c1 = cov * (.20 + 1.25 * cl), p1 = puff(P / 4300., c1, p.m / 4300.), p2 = puff(P / 1500. + p1 * .3 + 7.3, clamp(c1 * (.55 + .8 * p1), 0., 1.), p.m / 1500.);
		float cu = p1 * (.30 + .50 * cl) + p2 * .30 * (.30 + p1);
		// From orbit the small domes are single pixels: large towers take over
		float w0 = smoothstep(250., 800., p.m);
		if (w0 > 0.) {
			float p0 = puff(P / 11500. + 3.7, c1, p.m / 11500.);
			cu = mix(cu, p0 * (.36 + .55 * cl) + p1 * .24 * (.25 + p0), w0);
		}
		cu *= smoothstep(0., .10, cov);
		// Deck: smoother, with cracks and waves
		float deck = .30 + .52 * cov + (b.r - .5) * .20 + (a.g - .5) * .12 * (1. - conv) + cu * .20;
		float solid = smoothstep(mix(.40, .62, conv), mix(.66, .92, conv), cov + (b.r - .5) * .24);
		v = mix(v, mix(cu, deck, solid), fine);
		// Cirrus: long fibres with soft edges, mostly at the edge of large systems
		vec2 f1 = vec2(33., 19.), f2 = vec2(118., 66.), u = uv + w * .0006;
		vec2 fw = vec2(u.x * .94 + u.y * .34, u.y * .94 - u.x * .34);   // vector times matrix, as in the original
		float fa = textureGrad(uTile, fw * f1 + .21, p.dx * f1 * 1.5, p.dy * f1 * 1.5).g, fb = textureGrad(uTile, fw * f2 + .63, p.dx * f2 * 1.5, p.dy * f2 * 1.5).g;
		float cm = smoothstep(.44, .72, h.g * .45 + w4.r * .35 + h.b * .20) * (.30 + .7 * (1. - conv * .6)) + .55 * edge * smoothstep(.35, .7, w4.g);
		cir = mix(cir, clamp(cm, 0., 1.) * smoothstep(.10, .95, fa * .62 + fb * .38) * (.45 + .55 * fb), fine);
	}
	return clamp((v - .07) / .93, 0., 1.);
}

// Lights: one per cell, share of cells in use = density; the mean below the size of a pixel
float dots(vec2 p, vec2 asp, float dn, float px) {
	vec2 i = floor(p);
	float s = 0.;
	for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
		vec2 c = i + vec2(float(x), float(y));
		float h = h2(c);
		if (h > dn * .85 + .02) continue;
		vec2 q = (c + .5 + (vec2(h2(c + 7.1), h2(c + 3.7)) - .5) * .8 - p) * asp;
		float r = max(.13, px * .8);
		s += exp(-dot(q, q) / (r * r)) * .0169 / (r * r) * (.25 + 2.4 * pow(h2(c + 19.3), 3.));
	}
	return mix(s * 12., .22, smoothstep(.55, 1.3, px));
}
float ggx(float nh, float a2) { float d = nh * nh * (a2 - 1.) + 1.; return a2 / (PI_ * d * d); }

void fragment() {
	vec3 d = normalize(vD), N = normalize(vec3(d.x, d.y / uFl, d.z)), V = -normalize(vPb), L = uSunB;
	vec2 uv = eqUv(d);
	Px p;
	p.dx = eqD(dFdx(uv));
	p.dy = eqD(dFdy(uv));
	p.row = mapRow(textureQueryLod(uDay, uv).x, p.dx, p.dy, textureSize(uDay, 0));
	float nvRaw = dot(N, V), rq = nvRaw * abs(nvRaw), rim = rimOf(rq, fwidth(rq));
	float cosLat = sqrt(max(1. - d.y * d.y, .004));
	p.k = vec2(4.0e7 * exp2(floor(log2(cosLat) * 2. + .5) * .5), 2.0e7);   // bands of latitude keep the cells from being squeezed
	vec2 metres = vec2(4.0e7 * cosLat, 2.0e7);
	p.m = max(length(p.dx * metres), length(p.dy * metres));
	vec2 cs = vec2(1. / max(.12, sqrt(1. - d.y * d.y)) / 6.2831853, -1. / PI_);
	vec3 East = normalize(vec3(d.z, 0., -d.x) + vec3(1e-7, 0., 0.)), North = cross(N, East);   // east, north
	float mu = max(nvRaw, .02), m0 = dot(N, L), near = smoothstep(4.5e6, 1.2e6, uH);

	// Clouds: the ray meets their layer above another point of the ground
	float s = (2. * uRad * HC + HC * HC) / (uRad * mu + sqrt(uRad * uRad * mu * mu + 2. * uRad * HC + HC * HC));
	vec2 drift = vec2(uDrift, 0.), cuv = uv + vec2(dot(V, East), dot(V, North)) * s / uRad * cs - drift;
	float cir, c2, c = cloud(p, cuv, near, cir), tau = c * c * mix(34., 15., near) + c * mix(2.2, 1.0, near), cirA = cir * near;
	// Shadow on themselves: thickness towards the sun (height grows with thickness)
	vec2 lt = vec2(dot(L, East), dot(L, North));
	float lh = max(length(lt), 1e-4), el = max(m0 + .06, .035), hz = c * 7000., sh = 0.;
	vec2 ld = lt / lh * cs / uRad;
	for (int i = 0; i < 2; i++) {
		float r = i == 0 ? 4500. : 15000., cc = cloud(p, cuv + ld * r, 0., c2);
		sh += max(0., cc * 7000. - hz - r * el / lh * .8) * (i == 0 ? .00032 : .00024);
	}
	float r0 = mix(1600., 700., near), rs = max(r0, 1.6 * p.m);   // never below one and a half pixels, or relief turns into grain
	float relief = clamp((c - cloud(p, cuv + ld * rs, near, c2)) * lh * mix(2.5, 4.2, near) * sqrt(r0 / rs), -.75, .9);
	float self = exp(-sh) * (1. + relief * (.35 + .65 * (1. - clamp(m0, 0., 1.))));
	// Shadow of the clouds on the ground
	float sm = max(m0, .05), sL = (2. * uRad * HC + HC * HC) / (uRad * sm + sqrt(uRad * uRad * sm * sm + 2. * uRad * HC + HC * HC));
	float g = cloud(p, uv + lt * sL / uRad * cs - drift, near, c2), gsh = mix(exp(-g * g * 16. - g * 1.4), 1., .10);

	// Ground
	vec2 wv = (tile(p, uv, vec2(420., 240.), vec2(.2)).rb - .5) * .55 + (tileR(p, uv, vec2(1373., 811.)).rb - .5) * .3, px = wv / vec2(8192., 4096.) * 2.2 * near;
	vec3 day = worldMap(uDay, uv + px, p.dx, p.dy, p.row).rgb, soft = worldMapLod(uDay, uv, 3.).rgb;
	float wat = smoothstep(.36, .64, worldMap(uWater, uv + px * 1.4, p.dx, p.dy, p.row).r);
	day = max(day + (day - soft) * .55 * (1. - wat), day * .35);
	float ly = dot(day, vec3(.2126, .7152, .0722));
	day = mix(max(ly + (day - ly) * 1.1, 0.) * .95, day, wat);
	vec4 l1 = tile(p, uv, vec2(170., 96.), vec2(.4, .8)), l2 = tileR(p, uv, vec2(1420., 805.));
	float ln = (l1.b - .5) * .55 + (l2.b - .5) * .55;
	day *= mix(1. + ln * near, 1., wat);
	float nl = max(m0, 0.), twi = smoothstep(-.10, .12, m0);
	// Sea: wind of 2 to 12 m/s, spread of the slopes after Cox and Munk
	vec4 wi = tile(p, uv, vec2(24., 13.), vec2(.15, .55));
	float wind = mix(2., 12., clamp(wi.g * .6 + l1.b * .4, 0., 1.)), a2 = .004 + .0052 * wind;
	vec3 H = normalize(L + V);
	float nh = max(dot(N, H), 0.), vh = max(dot(V, H), 0.), F = .02 + .98 * pow(1. - vh, 5.), F0 = .02 + .98 * pow(1. - mu, 5.) * .55;
	float G = 1. / (1. + .5 * sqrt(a2) * (sqrt(max(0., 1. - mu * mu)) / mu + sqrt(max(0., 1. - m0 * m0)) / max(m0, .03)));
	float spec = ggx(nh, a2) * F * G / (4. * max(mu, .06)) * smoothstep(-.02, .05, m0);
	vec3 gr = day / PI_ * nl * gsh;
	vec3 sea = (day * .72 * (1. - F0) / PI_ * nl + vec3(.020, .045, .085) * F0 * nl) * mix(gsh, 1., .35)
		+ spec * gsh * vec3(1., .93, .82) * (.72 + .35 * l2.b + .21 * tileR(p, uv, vec2(610., 347.)).b);
	gr = mix(gr, sea, wat);
	vec3 amb = day / PI_ * twi * vec3(.018, .03, .055) * (1. + gsh), col = uE * (gr + amb);

	// Night: cities and moonlight
	float nf = smoothstep(.03, -.12, m0);
	if (nf > 0.) {
		vec4 t2 = tile(p, uv, vec2(610., 347.), vec2(.3));
		vec2 wn = (t2.rb - .5) * vec2(1., .5) / 4096. * 2.2, tn = vec2(.5, .25) / 4096.;
		vec3 ci = .5 * (worldMap(uNight, uv + wn + tn, p.dx, p.dy, p.row).rgb + worldMap(uNight, uv + wn.yx * vec2(1., -.5) - tn, p.dx, p.dy, p.row).rgb);
		float li = dot(ci, vec3(.4, .4, .2));
		ci *= smoothstep(0., .35, li) * .75 + .25 * li;
		float dens = clamp(li * 1.4, 0., 1.);
		vec2 K = vec2(4.0e7, 2.0e7) * vec2(max(.2, sqrt(1. - d.y * d.y)), 1.), asp = vec2(K.x / 4.0e7, 1.);
		float fm = length(vec2(length(p.dx * K), length(p.dy * K))) * .7;   // metres per pixel
		float pA = dots(uv * vec2(4.0e7, 2.0e7) / 1700., asp, dens, fm / 1700.), pB = dots(uv * vec2(4.0e7, 2.0e7) / 7100. + .37, asp, dens * .75, fm / 7100.);
		ci *= (pA + pB * 1.1 + .04 * dens) * mix(.45, 1., dens) * vec3(1.05, .92, .80);
		vec3 halo = worldMapLod(uNight, uv, 3.5).rgb, H2 = normalize(uMoonB + V);
		float ml = max(dot(N, uMoonB), 0.), ms = ggx(max(dot(N, H2), 0.), a2) * (.02 + .98 * pow(1. - max(dot(V, H2), 0.), 5.)) / (4. * max(mu, .06)) * wat;
		col += nf * (ci * exp(-tau * .35) * .13 + halo * (1. - exp(-tau * .4)) * .018 * (.6 + c)) * uE.r * .1 + uMoonE * (day / PI_ * ml + ms);
		col += nf * uE * day * 2e-6;
	}

	// Clouds above it
	float T = exp(-tau * (.55 + .35 / max(mu, .25))), alb = tau / (tau + 5.2), mc = max(m0, 0.), wrap = smoothstep(-.075, .05, m0 + c * .018);
	vec3 sunc = mix(vec3(1., .55, .28), vec3(1.), smoothstep(-.02, .24, m0));
	float back = pow(max(dot(V, L), 0.), 8.) * .12, fwd = pow(max(-dot(V, L), 0.), 6.) * .5 * (1. - c);
	vec3 cl = uE * sunc * (alb * (.98 + back) + fwd * alb) / PI_ * (mc * .94 + .05 * wrap) * self * 1.12 + uE * vec3(.028, .045, .075) * alb * twi * .8;
	cl *= (.84 + .2 * (cir - .5) * (1. - c) * (1. - near) + .16 * c) * mix(1., .80 + .28 * smoothstep(.45, .95, c), near);
	float mlc = max(dot(N, uMoonB), 0.);
	cl += uMoonE * alb * .8 / PI_ * mlc;
	col = col * T + cl;
	float ac = 1. - exp(-cirA * .62 / max(mu, .22));
	vec3 cc = uE * sunc / PI_ * (.62 + .5 * back + fwd * 1.6) * (mc + .045 * wrap) + uE * vec3(.02, .034, .058) * twi * .5 + uMoonE * .4 / PI_ * mlc;
	col = mix(col, cc, ac * .85);
	ALBEDO = col * rim;
}
