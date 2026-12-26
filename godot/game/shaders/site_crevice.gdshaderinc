// wallMat of src/entities/sites/damascus.ts: ice inside of the crevice of Damascus Sulcus. High, smooth breaks with a tilt of
// their own, healed cracks and veils at a seeming depth; light falls in above, turns blue in the ice and gets lost, below only
// the colony shines. FROST = snow and frost on the floor. No shadow maps here, so everything is calculated in fragment().
// UV: share of the light 0…1, frost 0…1 (core/World/Sites/DamascusPlan.Ice).
#include "surf.gdshaderinc"
#include "noise.gdshaderinc"

uniform sampler2DArray uDetA : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray uDetN : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 uSizes = vec3(2.);
uniform vec3 uMeans = vec3(.2122);
uniform float uPix = .001;
uniform float uBase;   // height of the edge
uniform float uLum;    // light that seeps in
uniform float uPu;     // glow of the colony
uniform vec3 uCol0;    // its middle
uniform vec3 uAx;      // direction along the crevice

varying vec3 vRel;
varying vec3 vN;
varying vec3 vL;    // axes of the place
varying vec3 vNl;

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vN = mat3(MODEL_MATRIX) * NORMAL;
	vNl = NORMAL;
	vL = VERTEX;
}

float fb(vec3 p) { return vn3(p) * .55 + vn3(p * 2.3 + 7.) * .3 + vn3(p * 5.1 + 3.) * .15; }

// Flat bowls that streaming vapour eats into the ice: xy = tilt, z = 0 middle … 1 ridge, w = random
vec4 bowls(vec2 p) {
	vec2 n = floor(p), f = p - n, g = vec2(0.);
	float s = 0., m = 9., hh = 0.;
	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			vec2 q = vec2(float(i), float(j)), r = f - q - vec2(h12(n + q), h12(n + q + 41.7));
			float d = dot(r, r), w = exp(-11. * d);
			g += r * w;
			s += w;
			hh += w * h12(n + q + 17.7);
			m = min(m, d);
		}
	}
	s += 1e-5;
	return vec4(g / s, smoothstep(.12, .55, m), hh / s);
}

// A family of straight, healed cracks
float healed(vec2 p, vec2 d, float L, float w, float sd) {
	vec2 g = vec2(-d.y, d.x);
	float al = dot(p, g), t = dot(p, d) / L + .06 * sin(al * 1.7 / L + sd), i = floor(t), h = h12(vec2(i, sd));
	float x = abs(t - i - .2 - .6 * h) * L, on = smoothstep(.45, .55, vn2(vec2(al / (L * 1.6) + h * 31., i + sd))), f = fwidth(t) * L + 1e-5;
	return on * sstep(w + f, w * .2, x) * min(1., w * 2. / f);
}

vec3 vn33(vec3 p) { return vec3(vn3(p), vn3(p + 9.), vn3(p + 17.)) - .5; }

void fragment() {
	vec3 V = normalize(-vRel), up = normalize(vRel - uPlanet.xyz), N0 = normalize(vN), nl = normalize(vNl);
	if (dot(N0, V) < 0. && !FRONT_FACING) {
		N0 = -N0;
		nl = -nl;
	}
	float dist = length(vRel), px = dist * uPix, d = max(0., uBase - vL.y);
	vec2 uv = vec2(dot(vL, uAx), vL.y);
	vec3 T = normalize(cross(up, N0) + vec3(1e-4, 0., 2e-4)), B = cross(N0, T);
	float side = sign(dot(nl, vec3(uAx.z, 0., -uAx.x))), n1 = fb(vL * .45), n2 = fb(vL * 2.2);
	vec3 blue = mix(vec3(.62, .82, .95), vec3(.10, .30, .56), smoothstep(0., 13., d + 4. * (n1 - .5)));
	float open = exp(-d * .115), lum = uLum;
	// Grain: turned, so that the grid of the noise does not run along the walls; each step fades before it gets smaller than two pixels
	vec3 kp = mat3(vec3(.80, .36, -.48), vec3(-.60, .48, -.64), vec3(0., .80, .60)) * vL;
	float s2 = sstep(.022, .007, px), s3 = sstep(.0085, .0028, px);
	float grain = .5 + (vn3(kp * 3.7) - .5) * .5 + (vn3(kp * 9.3) - .5) * .6 * s2 + (vn3(kp * 27.) - .5) * .7 * s3;
	vec3 kn = vn33(kp * 9.) * s2, kf = vn33(kp * 28.) * s3, alb, N;
	float gloss = 0., thin = 0.;
#ifdef FROST
	vec3 g3 = vn33(vL * 3.1), g4 = vn33(vL * 17.);
	float rf = sin(dot(vL.xz, uAx.xz) * 5.5 + 6. * vn3(vL * .8) + 3. * vn3(vL * 2.3));
	N = normalize(N0 + g3 * .42 + g4 * .55 * sstep(22., 3., dist) + uAx * rf * .10 * sstep(30., 6., dist));
	N = normalize(N + kf * .6 + kn * .35);
	alb = mix(vec3(.70, .82, .91), vec3(.90, .95, .98), smoothstep(.45, .95, nl.y + (n2 - .5) * .7 + (n1 - .5) * .3));
	{   // the picture of snow of the terrain, in two scales and turned
		vec2 p1 = vL.xz / uSizes.x, p2 = mat2(vec2(.8, .6), vec2(-.6, .8)) * vL.xz / (uSizes.x * .37) + .31;
		vec3 t1 = texture(uDetA, vec3(p1, 0.)).rgb / uMeans.x, t2 = texture(uDetA, vec3(p2, 0.)).rgb / uMeans.x;
		vec2 m1 = texture(uDetN, vec3(p1, 0.)).xy * 2. - 1., m2 = texture(uDetN, vec3(p2, 0.)).xy * 2. - 1.;
		alb *= pow(max(t1 * .6 + t2 * .4, .05), vec3(1.5)) * (.86 + .28 * grain);
		N = normalize(N + vec3(m1.x + m2.x * .8, 0., m1.y + m2.y * .8) * .9);
	}
	float crumbs = smoothstep(.70, .80, vn3(kp * 5.3)) * smoothstep(.45, .7, vn3(vL * .9 + 4.)) * s2;
	alb = mix(alb, vec3(.93, .96, .98), crumbs * .5);
	thin = .25;
	float fro = 1.;
#else
	vec2 q = uv + vec2(side * 37., 0.) + .30 * vec2(vn2(uv * .5), vn2(uv * .5 + 7.));
	float s1 = sstep(.16, .04, px);
	vec4 c1 = bowls(q * vec2(1.15, .62)), c2 = bowls(q * vec2(3.3, 2.1) + 9.);
	float mk = smoothstep(.35, .65, n1 + .35 * (vn3(vL * .8 + 5.) - .5));
	N = normalize(N0 + (T * c1.x * .55 + B * c1.y * .40) * s1 * (.35 + .65 * mk) + (T * c2.x + B * c2.y) * .34 * s2 * (1. - .6 * mk) + vn33(vL * 1.6) * .2 + kn * .26 + kf * .16);
	// Seeming depth: veils, trains of bubbles and cracks lie behind the face and move with the view
	vec3 Vt = vec3(dot(V, T), dot(V, B), max(dot(V, N), .28));
	vec2 pr = vec2(Vt.x * side, -Vt.y) / Vt.z, u1 = q - pr * .25, u2 = q - pr * .8;
	float cl = smoothstep(.35, .78, fb(vec3(u2 * vec2(.55, .32), side * 7.)));
	float ve = .55 * healed(u1 + .35 * vec2(vn2(q * .9), vn2(q * .9 + 5.)), normalize(vec2(.94, .34)), 2.7, .014, 1.)
		+ .5 * healed(u2 + .5 * vec2(vn2(q * .7 + 3.), vn2(q * .7 + 8.)), normalize(vec2(.35, .94)), 3.6, .022, 4.);
	ve *= smoothstep(.4, .7, vn3(vL * .55 + 30.));
	float bl = smoothstep(.62, .80, vn2(u1 * vec2(7., 2.2))) * smoothstep(.5, .8, vn3(vL * .7 + 11.)) * s2;   // strings of bubbles
	// Layers of ice with more or less air, very soft and warped
	float la = vn2(vec2(uv.x * .05 + side * 3., uv.y * .85 + 1.6 * vn2(uv * .16) + .35 * vn2(uv * .9)));
	// Clear ice: dark and deep; with much air: bright
	float milk = clamp(.10 + .42 * cl + .34 * smoothstep(.35, .8, la) + .18 * c1.z * s1 + .25 * bl, 0., 1.);
	alb = mix(blue * .30, mix(blue, vec3(.86, .93, .98), .5), milk) + ve * .30;
	alb *= .86 + .28 * grain;
	gloss = 1. - .75 * milk;
	thin = .35 + .65 * (1. - milk);
	// Frost: grows on ridges, ledges and around the vents; ends in patches
	vec2 w1 = uv / uSizes.x + .17 * N0.xz, w2 = mat2(vec2(.8, .6), vec2(-.6, .8)) * uv / (uSizes.x * .37) + .31;
	float tk = dot(texture(uDetA, vec3(w1, 0.)).rgb * .55 + texture(uDetA, vec3(w2, 0.)).rgb * .45, vec3(.3333)) / uMeans.x;
	vec2 mt = texture(uDetN, vec3(w1, 0.)).xy + texture(uDetN, vec3(w2, 0.)).xy - 1.;
	float rk = clamp(grain * .45 + .55 * (.5 + (tk - 1.) * 1.3), 0., 1.), rm = smoothstep(.38, .52, UV.y * 1.05 + .75 * (rk - .5) + .20 * (c1.z - .4) * s1);
	N = normalize(mix(N, normalize(N0 + kn * .55 + kf * .5 + (T * mt.x + B * mt.y) * 1.1), rm * .9));
	alb = mix(alb, mix(vec3(.50, .71, .87), vec3(.84, .92, .97), .25 + .75 * rk) * (.55 + .45 * tk), rm * .92);
	N = normalize(N + (T * mt.x + B * mt.y) * .16 * (1. - rm));
	alb *= 1. + (tk - 1.) * .22 * (1. - rm);
	gloss *= 1. - rm;
	thin = mix(thin, .30, rm);
	thin *= .75 + .6 * c1.z * s1;
	// Frost: at the upper edge and on everything that faces upwards
	float fro = max(sstep(3.6, .4, d + 2.2 * (n2 - .5)), smoothstep(.40, .75, nl.y + (n2 - .5) * .6) * .9);
	alb = mix(alb, vec3(.88, .93, .97) * (.72 + .5 * grain), fro);
	gloss *= 1. - fro;
#endif

	float outside = sstep(5.5, 1.6, d);
	{   // the same snow as on the terrain around (grain, floes, blue scattering)
		float k = .5 * vn3(vL * 1.7) + .3 * vn3(vL * 6.3) * sstep(60., 15., dist) + .2 * vn3(vL * 23.) * sstep(16., 4., dist);
		alb *= mix(vec3(1.), vec3(.91, .965, 1.04) * (.74 + .62 * k), outside * fro);
		N = normalize(N + outside * fro * .4 * vn33(vL * 2.6));
	}
	float ao = UV.x;
	if (dot(N, V) < .03) N = normalize(N + V * (.03 - dot(N, V)));
	// Sky and the shine of the fountain through the gap; far down in the ice it stays dark
	float hu = .5 + .5 * dot(N, up);
	vec3 sky = (uAmbSky + lum * vec3(.046, .066, .088) * smoothstep(0., 3., d)) * open * open * 1.25;
	float inn = smoothstep(.5, 4., d);
	vec3 col = alb / ECHO_PI * sky * mix(.20 + 1.55 * pow(hu, 1.7), skyVis(N, up), outside) * ao * GROUND_GAIN * mix(1., .55, smoothstep(.5, 3., d));
	col += surfBRDF(alb, N, V, uSunDir, vec4(0., .6, .3, .5)) * uSunColor * sstep(1.5, 0., d) * smoothstep(-.02, .012, dot(up, uSunDir));
	// Light that seeps through the ice itself: almost white above, deep blue below
	vec3 tr = mix(vec3(.60, .84, 1.), vec3(.035, .17, .42), 1. - exp(-d * .17));
	col += lum * tr * (.008 + .040 * thin) * exp(-d * .15) * smoothstep(.4, 3.5, d) * (.35 + .9 * n1) * (1. - .8 * fro) * ao;
	{   // gloss: the bright gap above is mirrored in the smooth faces
		vec3 R = reflect(-V, N);
		float F = .03 + .97 * pow(1. - max(dot(N, V), 0.), 5.), sl = smoothstep(.35, .95, dot(R, up));
		col += gloss * F * lum * vec3(.70, .86, 1.) * (.55 * sl * exp(-d * .045) + .02);
	}
	{   // reflection of the colony
		vec3 q3 = vL - uCol0;
		float r2 = dot(q3 * vec3(1., 1.3, 1.), q3), k = 1. / (1. + r2 * .045);
		col += lum * uPu * vec3(.46, .80, .78) * k * inn * (alb * (.11 - .05 * fro) * (.25 + .75 * max(0., dot(N, normalize(uCol0 - vL)))) + .009 * thin) * ao;
	}
	for (int i = 0; i < 2; i++) {
		vec3 L, light = lampIrradiance(i, vRel, L);
		if (light.r + light.g + light.b > 0.) col += (surfBRDF(alb, N, V, L, vec4(0., mix(.22, .8, max(fro, 1. - gloss)), .9 * gloss + .1, .45)) + blue * .030 * thin) * light * ao;
	}
	ALBEDO = col;
}
